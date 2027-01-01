"""平台指标渲染边界；真实运行方法复用这里生成的原始配置。"""
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import unittest

ROOT = Path(__file__).resolve().parents[2]
HELM = os.environ.get('FULLNET_TEST_REAL_HELM', 'helm')
CHART = ROOT / 'deploy/helm/fullnet-observability'
PROMETHEUS = 'prom/prometheus:v3.15.0@sha256:efd719c99d83b060d9daefdcf00360461adf279f45ef5391f8d111892118753e'
ALERTMANAGER = 'quay.io/prometheus/alertmanager:v0.34.0@sha256:690c7b525f4367aa91f73e2f91c632206d32e97c6384bdbf2fb7a861b420340d'
JOBS_SOURCE = ROOT / 'deploy/observability/jobs-failure-receiver.mjs'
JOBS_RECEIVER = ('--set', 'jobsReceiver.enabled=true,jobsReceiver.claim=jobs-data,'
    'jobsReceiver.clientSecretName=jobs-client,jobsReceiver.serverSecretName=jobs-server',
    '--set-string', 'jobsReceiver.image=node:24.20.0-alpine@sha256:' + 'a' * 64,
    '--set-file', 'jobsReceiver.source=' + str(JOBS_SOURCE))


def render(*arguments, configured=True):
    command = [HELM, 'template', 'fullnet-observability', str(CHART), '--namespace', 'observability',
        '--set-file', 'rulesSource=' + str(ROOT / 'deploy/observability/prometheus-rules.yaml'),
        '--set-file', 'collectorSource=' + str(ROOT / 'deploy/observability/otel-collector-values.yaml')]
    if configured:
        command += ['--set', 'cluster=test-cluster,prometheusClaim=prometheus-data,alertmanagerClaim=alertmanager-data']
    return subprocess.run([*command, *arguments], capture_output=True, text=True, timeout=30)


def bundle(*arguments):
    result = render(*arguments)
    if result.returncode:
        raise RuntimeError('platform_render_failed: ' + result.stderr[-1500:])
    return json.loads('\n'.join(line for line in result.stdout.splitlines() if line and not line.startswith(('#', '---'))))


def configuration(value):
    data = next(item['data'] for item in value['items'] if item['kind'] == 'ConfigMap')
    return {name: json.loads(content) for name, content in data.items()}


def deployments(value):
    return {item['metadata']['name']: item for item in value['items'] if item['kind'] == 'Deployment'}


class MetricsPlatformTests(unittest.TestCase):
    def test_explicit_cluster_and_storage_are_required(self):
        result = render(configured=False)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('explicit DNS names and storage claims are required', result.stderr)

    def test_renders_platform_only_and_never_creates_secret_or_volume_claim(self):
        value = bundle()
        self.assertEqual(value['kind'], 'List')
        self.assertEqual(set(deployments(value)), {'prometheus', 'alertmanager', 'telemetry-collector', 'kube-state-metrics'})
        self.assertFalse(any(item['kind'] in ('Secret', 'PersistentVolumeClaim', 'ClusterRole', 'ClusterRoleBinding') for item in value['items']))
        self.assertTrue(all(item.get('metadata', {}).get('namespace') != 'fullnet-production' or item['kind'] in ('Role', 'RoleBinding') for item in value['items']))

    def test_default_receiver_discards_and_probe_alert_is_disabled(self):
        configs = configuration(bundle())
        self.assertEqual(configs['alertmanager.json']['receivers'], [{'name': 'discard'}])
        names = [rule.get('alert') for group in configs['rules.json']['groups'] for rule in group['rules']]
        self.assertNotIn('FullNetTelemetryPipelineProbe', names)

    def test_all_existing_alerts_are_retained_without_threshold_changes(self):
        configs = configuration(bundle())
        rules = [rule for group in configs['rules.json']['groups'] for rule in group['rules']]
        original = (ROOT / 'deploy/observability/prometheus-rules.yaml').read_text()
        self.assertEqual({rule['alert'] for rule in rules if 'alert' in rule}, set(re.findall(r'^\s+- alert: (\S+)', original, re.M)))
        no_replicas = next(rule for rule in rules if rule.get('alert') == 'FullNetDeploymentNoAvailableReplicas')
        self.assertEqual(no_replicas['for'], '2m')
        for name, window in (('FullNetHpaAtMaxReplicas', '15m'), ('FullNetPdbUnsatisfied', '10m'),
                ('FullNetNodeDiskPressure', '1m'), ('FullNetFluentBitDaemonSetUnavailable', '1m')):
            self.assertEqual(next(rule for rule in rules if rule.get('alert') == name)['for'], window)

    def test_collector_is_metrics_only_with_bounded_existing_wal_and_translation(self):
        config = configuration(bundle())['collector.json']
        self.assertEqual(set(config['service']['pipelines']), {'metrics'})
        self.assertEqual(set(config['exporters']), {'prometheus_remote_write'})
        exporter = config['exporters']['prometheus_remote_write']
        self.assertEqual(exporter['remote_write_queue']['num_consumers'], 1)
        self.assertEqual(exporter['max_batch_request_parallelism'], 1)
        self.assertIn('wal', exporter)
        self.assertEqual(exporter['wal']['truncate_frequency'], '5s')
        self.assertEqual(exporter['translation_strategy'], 'UnderscoreEscapingWithSuffixes')
        self.assertEqual(exporter['http']['endpoint'], 'http://prometheus.observability.svc:9090/api/v1/write')

    def test_identity_attributes_are_removed_from_points_and_resources(self):
        config = configuration(bundle())['collector.json']
        point = config['processors']['attributes/drop_high_cardinality']['actions']
        resource = config['processors']['resource/drop_high_cardinality']['attributes']
        expected = {'DiagnosticGroup', 'tenant_id', 'user_id'}
        for actions in (point, resource):
            self.assertTrue(expected.issubset({value['key'] for value in actions if value['action'] == 'delete'}))
        processors = config['service']['pipelines']['metrics']['processors']
        self.assertIn('resource/drop_high_cardinality', processors)
        self.assertIn('attributes/drop_high_cardinality', processors)

    def test_reader_has_only_workload_read_permissions_in_application_namespace(self):
        value = bundle()
        role = next(item for item in value['items'] if item['kind'] == 'Role')
        self.assertEqual(role['metadata']['namespace'], 'fullnet-production')
        self.assertEqual(role['rules'], [
            {'apiGroups': ['apps'], 'resources': ['deployments'], 'verbs': ['get', 'list', 'watch']},
            {'apiGroups': ['autoscaling'], 'resources': ['horizontalpodautoscalers'], 'verbs': ['get', 'list', 'watch']},
            {'apiGroups': ['policy'], 'resources': ['poddisruptionbudgets'], 'verbs': ['get', 'list', 'watch']}])
        reader = deployments(value)['kube-state-metrics']['spec']['template']['spec']['containers'][0]
        self.assertIn('--resources=deployments,horizontalpodautoscalers,poddisruptionbudgets', reader['args'])
        self.assertIn('--namespaces=fullnet-production', reader['args'])
        for name, deployment in deployments(value).items():
            pod = deployment['spec']['template']['spec']
            self.assertEqual(pod['automountServiceAccountToken'], name == 'kube-state-metrics')

    def test_components_are_pinned_non_root_and_use_explicit_storage(self):
        for name, deployment in deployments(bundle()).items():
            pod = deployment['spec']['template']['spec']
            self.assertTrue(pod['securityContext']['runAsNonRoot'])
            container = pod['containers'][0]
            self.assertRegex(container['image'], r'@sha256:[a-f0-9]{64}$')
            self.assertTrue(container['securityContext']['readOnlyRootFilesystem'])
            self.assertFalse(container['securityContext']['allowPrivilegeEscalation'])
            if name in ('prometheus', 'alertmanager'):
                self.assertTrue(any('persistentVolumeClaim' in volume for volume in pod['volumes']))
                self.assertEqual(deployment['spec']['strategy']['type'], 'Recreate')

    def test_receiver_requires_https_ca_and_rejects_url_credentials(self):
        for url in ('http://receiver/alerts', 'https://user:password@receiver/alerts', 'https://receiver/alerts?token=secret', 'https://receiver/alerts#fragment'):
            with self.subTest(url=url):
                result = render('--set', 'receiver.enabled=true,receiver.caSecretName=receiver-ca', '--set-string', 'receiver.url=' + url)
                self.assertNotEqual(result.returncode, 0)
        result = render('--set', 'receiver.enabled=true', '--set-string', 'receiver.url=https://receiver/alerts')
        self.assertNotEqual(result.returncode, 0)

    def test_receiver_uses_secret_file_references_and_defaults_to_probe_only(self):
        value = bundle('--set', 'receiver.enabled=true,receiver.caSecretName=receiver-ca,receiver.authorizationSecretName=receiver-token', '--set-string', 'receiver.url=https://receiver/alerts')
        config = configuration(value)['alertmanager.json']
        self.assertEqual(config['route']['receiver'], 'discard')
        self.assertEqual(config['route']['routes'][0]['matchers'], ['alertname="FullNetTelemetryPipelineProbe"'])
        http = config['receivers'][1]['webhook_configs'][0]['http_config']
        self.assertFalse(http['follow_redirects'])
        self.assertEqual(http['tls_config'], {'ca_file': '/etc/alert-ca/ca.pem'})
        self.assertEqual(http['authorization']['credentials_file'], '/etc/alert-auth/token')
        self.assertFalse(any(item['kind'] == 'Secret' for item in value['items']))

    def test_receiver_can_route_only_jobs_failures_and_preserves_tls_and_resolved_delivery(self):
        value = bundle('--set', 'receiver.enabled=true,receiver.caSecretName=receiver-ca,receiver.probeOnly=false',
                       '--set', 'receiver.alertNames={FullNetJobsExecutionFailed}',
                       '--set-string', 'receiver.url=https://receiver/alerts')
        config = configuration(value)['alertmanager.json']
        self.assertEqual(config['route']['receiver'], 'discard')
        self.assertEqual(config['route']['routes'], [{
            'receiver': 'verified-webhook', 'matchers': ['alertname="FullNetJobsExecutionFailed"'],
            'group_by': ['alertname', 'namespace', 'job'], 'group_wait': '15s',
            'group_interval': '5m', 'repeat_interval': '4h'}])
        self.assertEqual(config['receivers'][1]['webhook_configs'], [{
            'url': 'https://receiver/alerts', 'send_resolved': True,
            'http_config': {'follow_redirects': False, 'tls_config': {'ca_file': '/etc/alert-ca/ca.pem'}}}])

    def test_receiver_rejects_unknown_and_unloaded_explicit_alert_names(self):
        options = ('--set', 'receiver.enabled=true,receiver.caSecretName=receiver-ca',
                   '--set-string', 'receiver.url=https://receiver/alerts')
        unknown = render(*options, '--set', 'receiver.alertNames={UnreviewedAlert}')
        self.assertNotEqual(unknown.returncode, 0)
        self.assertIn('receiver.alertNames', unknown.stderr.replace('/receiver/', 'receiver.'))
        unloaded = render(*options, '--set', 'receiver.alertNames={FullNetTelemetryPipelineProbe}')
        self.assertNotEqual(unloaded.returncode, 0)
        self.assertIn('receiver alert FullNetTelemetryPipelineProbe is missing from the loaded rules', unloaded.stderr)

    def test_managed_jobs_receiver_routes_only_failures_and_projects_existing_resources(self):
        value = bundle(*JOBS_RECEIVER, '--namespace', 'monitoring-test')
        config = configuration(value)['alertmanager.json']
        self.assertEqual(config['route']['receiver'], 'discard')
        self.assertEqual([route['matchers'] for route in config['route']['routes']],
                         [['alertname="FullNetJobsExecutionFailed"']])
        webhook = config['receivers'][1]['webhook_configs'][0]
        self.assertEqual(webhook['url'], 'https://jobs-alert-receiver.monitoring-test.svc:8443/alerts')
        self.assertTrue(webhook['send_resolved'])
        self.assertFalse(webhook['http_config']['follow_redirects'])
        self.assertEqual(webhook['http_config']['authorization']['type'], 'Bearer')
        deployment = deployments(value)['jobs-alert-receiver']['spec']
        pod = deployment['template']['spec']
        alertmanager = deployments(value)['alertmanager']['spec']['template']['spec']
        client_secrets = [volume['secret'] for volume in alertmanager['volumes'] if 'secret' in volume]
        self.assertEqual(client_secrets, [
            {'secretName': 'jobs-client', 'items': [{'key': key, 'path': key}]} for key in ('ca.pem', 'token')])
        self.assertEqual(next(volume['persistentVolumeClaim'] for volume in pod['volumes']
                              if 'persistentVolumeClaim' in volume), {'claimName': 'jobs-data'})
        server_secret = next(volume['secret'] for volume in pod['volumes'] if 'secret' in volume)
        self.assertEqual(server_secret['secretName'], 'jobs-server')
        self.assertEqual({item['key'] for item in server_secret['items']}, {'tls.crt', 'tls.key', 'token'})
        self.assertFalse(any(item['kind'] in ('Secret', 'PersistentVolumeClaim') for item in value['items']))

        receiver = [item for item in value['items'] if item['metadata']['name'] == 'jobs-alert-receiver']
        resources = {item['kind']: item for item in receiver}
        self.assertEqual(set(resources), {'ConfigMap', 'Deployment', 'Service', 'NetworkPolicy'})
        self.assertEqual({item['metadata']['namespace'] for item in receiver}, {'monitoring-test'})
        source = resources['ConfigMap']['data']['receiver.mjs']
        self.assertEqual(source, JOBS_SOURCE.read_bytes().decode())
        self.assertEqual(deployment['template']['metadata']['annotations']['fullnet.io/config-sha256'],
                         hashlib.sha256(source.encode()).hexdigest())
        policy = resources['NetworkPolicy']['spec']
        self.assertEqual(policy['policyTypes'], ['Ingress', 'Egress'])
        self.assertEqual(policy['egress'], [])
        self.assertEqual(policy['ingress'], [{'from': [
            {'podSelector': deployments(value)['alertmanager']['spec']['selector']}],
            'ports': [{'protocol': 'TCP', 'port': 8443}]}])
        self.assertEqual(deployment['selector'], policy['podSelector'])
        self.assertEqual(deployment['strategy']['type'], 'Recreate')
        self.assertEqual(deployment['replicas'], 1)
        self.assertEqual(resources['Service']['spec']['type'], 'ClusterIP')
        self.assertEqual(resources['Service']['spec']['selector'], deployment['selector']['matchLabels'])
        self.assertNotIn('app.kubernetes.io/part-of', deployment['template']['metadata']['labels'])
        self.assertFalse(pod['automountServiceAccountToken'])
        self.assertTrue(pod['securityContext']['runAsNonRoot'])
        self.assertEqual(pod['securityContext']['runAsUser'], 65534)
        self.assertEqual([value['name'] for value in pod['containers']], ['receiver'])
        container = pod['containers'][0]
        self.assertTrue(container['securityContext']['readOnlyRootFilesystem'])
        self.assertEqual(container['readinessProbe']['tcpSocket'], {'port': 'https'})

    def test_managed_jobs_receiver_rejects_unsafe_or_missing_inputs(self):
        for option, message in (
                ('receiver.enabled=true', 'cannot both be enabled'),
                ('jobsReceiver.claim=prometheus-data', 'requires its own distinct claim'),
                ('jobsReceiver.claim=alertmanager-data', 'requires its own distinct claim'),
                ('jobsReceiver.clientSecretName=jobs-server', 'requires separate server and client Secrets'),
                ('jobsReceiver.image=node:latest', 'jobsReceiver.image'),
                ('jobsReceiver.serverSecretName=', 'jobsReceiver.serverSecretName is required'),
                ('jobsReceiver.clientSecretName=', 'jobsReceiver.clientSecretName is required'),
                ('jobsReceiver.claim=', 'jobsReceiver.claim is required')):
            with self.subTest(option=option):
                result = render(*JOBS_RECEIVER, '--set-string' if option.startswith('jobsReceiver.') else '--set', option)
                self.assertNotEqual(result.returncode, 0)
                self.assertIn(message, result.stderr.replace('/jobsReceiver/', 'jobsReceiver.'))
        missing_source = render(*JOBS_RECEIVER[:-2])
        self.assertNotEqual(missing_source.returncode, 0)
        self.assertIn('jobsReceiver.source is required', missing_source.stderr)

    def test_probe_is_explicit_and_has_its_own_threshold(self):
        config = configuration(bundle('--set', 'probeAlert=true'))['rules.json']
        probe = [rule for group in config['groups'] for rule in group['rules'] if rule.get('alert') == 'FullNetTelemetryPipelineProbe']
        self.assertEqual(len(probe), 1)
        self.assertEqual(probe[0]['for'], '10s')
        self.assertEqual(probe[0]['expr'], 'fullnet_pipeline_probe_state == 1')

    def test_shared_claims_or_application_namespace_or_invalid_interval_are_rejected(self):
        for arguments in (['--set', 'alertmanagerClaim=prometheus-data'], ['--namespace', 'fullnet-production'], ['--namespace', 'kube-system'], ['--set', 'evaluationInterval=0s']):
            with self.subTest(arguments=arguments):
                self.assertNotEqual(render(*arguments).returncode, 0)

    def test_notification_switches_reject_string_booleans(self):
        for key in ('receiver.enabled', 'receiver.probeOnly', 'probeAlert'):
            with self.subTest(key=key):
                result = render('--set-string', key + '=false')
                self.assertNotEqual(result.returncode, 0)
                self.assertIn('Invalid type', result.stderr)


if __name__ == '__main__':
    unittest.main()
