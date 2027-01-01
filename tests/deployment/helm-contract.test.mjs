import assert from 'node:assert/strict';
import { readFile, access } from 'node:fs/promises';
import path from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';

const repositoryRoot = path.resolve(
  path.dirname(fileURLToPath(import.meta.url)),
  '../..'
);
const chartDir = path.join(repositoryRoot, 'deploy/helm/fullnet');

const helm = process.env.FULLNET_HELM_BINARY ?? 'helm';
const renderHelm = args => spawnSync(helm, args, { encoding: 'utf8', cwd: repositoryRoot });

test('chart-owned configuration changes only the affected role Pod template checksum', () => {
  const render = (role, setting, limit) => {
    const result = spawnSync(helm, ['template', 'config-rollout', chartDir,
      '-f', path.join(chartDir, `ci/values-role-${role}.yaml`),
      '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'),
      '--set', `databaseConnectionBudget.${setting}=${limit}`,
      '--show-only', `templates/${role}-deployment.yaml`
    ], { encoding: 'utf8', cwd: repositoryRoot });
    assert.equal(result.status, 0, result.stderr);
    return result.stdout;
  };
  const checksum = /checksum\/config: "[a-f0-9]{64}"/;

  for (const [role, setting, otherSetting] of [
    ['api', 'apiQueueLimit', 'workerQueueLimit'],
    ['worker', 'workerQueueLimit', 'apiQueueLimit']
  ]) {
    const initial = render(role, setting, 31);
    const upgraded = render(role, setting, 33);

    assert.match(initial, checksum);
    assert.match(upgraded, checksum);
    assert.notEqual(initial.match(checksum)[0], upgraded.match(checksum)[0]);
    assert.equal(initial.replace(checksum, ''), upgraded.replace(checksum, ''));
    assert.equal(render(role, otherSetting, 33), render(role, otherSetting, 31));
  }
});

test('reporting export admission can pause API submissions while leaving Worker execution enabled', () => {
  const render = (role, extra = []) => spawnSync(helm, ['template', 'reporting-cutover', chartDir,
    '-f', path.join(chartDir, `ci/values-role-${role}.yaml`), '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'), ...extra],
  { encoding: 'utf8', cwd: repositoryRoot });
  const envKey = 'FullNet__Reporting__Export__AdmissionEnabled';
  const defaultApi = render('api');
  assert.equal(defaultApi.status, 0, defaultApi.stderr);
  assert.match(defaultApi.stdout, new RegExp(`${envKey}\\s+value: "true"`));
  const paused = ['--set', 'api.reportingExportAdmissionEnabled=false'];
  const pausedApi = render('api', paused);
  assert.equal(pausedApi.status, 0, pausedApi.stderr);
  assert.match(pausedApi.stdout, new RegExp(`${envKey}\\s+value: "false"`));
  const worker = render('worker', paused);
  assert.equal(worker.status, 0, worker.stderr);
  assert.doesNotMatch(worker.stdout, /FullNet__Reporting__Export__(Admission|Execution)Enabled/);
  const invalid = render('api', ['--set-string', 'api.reportingExportAdmissionEnabled=false']);
  assert.notEqual(invalid.status, 0);
  assert.match(invalid.stderr, /reportingExportAdmissionEnabled/);
});

test('CDC multi-stream retention mappings render independent IDs and reject ambiguous or unbounded identities', async () => {
  const { mkdtemp, writeFile, rm } = await import('node:fs/promises');
  const { tmpdir } = await import('node:os');
  const directory = await mkdtemp(path.join(tmpdir(), 'fullnet-cdc-monitor-helm-'));
  try {
    const render = async (monitoring) => {
      const values = path.join(directory, 'values.json');
      await writeFile(values, JSON.stringify({ worker: { messaging: { cdcMonitoring: monitoring } } }));
      return spawnSync(helm, ['template', 'cdc-monitor', chartDir,
        '-f', path.join(chartDir, 'ci/values-role-worker.yaml'),
        '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'), '-f', values],
      { encoding: 'utf8', cwd: repositoryRoot });
    };
    const mappings = { 'workflow.collaboration.requested.v1': 'requested-id', 'workflow.collaboration.completed.v1': 'completed-id' };
    const valid = await render({ retentionTimeTopics: mappings });
    assert.equal(valid.status, 0, valid.stderr);
    for (const [topic, id] of Object.entries(mappings))
      assert.ok(valid.stdout.includes(`Messaging__CdcMonitoring__RetentionTimeTopics__${topic}: "${id}"`));
    const single = await render({ retentionTimeTopicId: 'single-topic-id' });
    assert.equal(single.status, 0, single.stderr);
    assert.match(single.stdout, /Messaging__CdcMonitoring__RetentionTimeTopicId: "single-topic-id"/);
    for (const monitoring of [
      { retentionTimeTopicId: 'ambiguous', retentionTimeTopics: mappings },
      { retentionTimeTopics: { 'invalid__injected': 'id' } },
      { retentionTimeTopics: { 'workflow.collaboration.requested.v1': '' } },
      { retentionTimeTopics: { 'workflow.collaboration.requested.v1': 'a'.repeat(65) } },
      { retentionTimeTopics: Object.fromEntries(Array.from({ length: 65 }, (_, index) => [`workflow.stream${index}.v1`, 'id'])) },
    ]) {
      const invalid = await render(monitoring);
      assert.notEqual(invalid.status, 0, 'Invalid monitoring identity unexpectedly rendered');
      // Helm 4 的 Schema 路径诊断与 Helm 3 不同；有效对照通过后，检查无效配置确实被校验拒绝。
      assert.match(invalid.stderr, /schema|CDC|cdcMonitoring/i);
    }
  } finally { await rm(directory, { recursive: true, force: true }); }
});

async function read(relativePath) {
  return readFile(path.join(repositoryRoot, relativePath), 'utf8');
}

async function exists(relativePath) {
  try {
    await access(path.join(repositoryRoot, relativePath));
    return true;
  } catch {
    return false;
  }
}

test('CodeGeneration archives render an independent API volume while Apply remains disabled and require an explicit claim', () => {
  const base = ['template', 'fullnet-codegen-archive-check', chartDir,
    '-f', path.join(chartDir, 'ci/values-role-api.yaml'), '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'),
    '--set', 'codeGeneration.artifacts.enabled=true'];
  const missing = spawnSync(helm, base, { encoding: 'utf8', cwd: repositoryRoot });
  assert.notEqual(missing.status, 0);
  assert.match(`${missing.stderr}${missing.stdout}`, /CodeGeneration archives require/);
  const enabled = spawnSync(helm, [...base, '--set', 'codeGeneration.artifacts.existingClaimName=codegen-archives-rwx'], { encoding: 'utf8', cwd: repositoryRoot });
  assert.equal(enabled.status, 0, enabled.stderr);
  assert.match(enabled.stdout, /CodeGeneration__Artifacts__RootDirectory: "\/var\/fullnet\/codegeneration-artifacts"/);
  assert.match(enabled.stdout, /name: codegeneration-artifacts/);
  assert.match(enabled.stdout, /claimName: codegen-archives-rwx/);
  assert.doesNotMatch(enabled.stdout, /name: codegeneration-workspace/);
  assert.doesNotMatch(enabled.stdout, /CodeGeneration__Apply__Enabled: "true"/);
});

test('Helm chart files required by Task 12 exist', async () => {
  const required = [
    'deploy/helm/fullnet/Chart.yaml',
    'deploy/helm/fullnet/values.yaml',
    'deploy/helm/fullnet/values.schema.json',
    'deploy/helm/fullnet/templates/_helpers.tpl',
    'deploy/helm/fullnet/templates/api-deployment.yaml',
    'deploy/helm/fullnet/templates/api-service.yaml',
    'deploy/helm/fullnet/templates/api-ingress.yaml',
    'deploy/helm/fullnet/templates/api-hpa.yaml',
    'deploy/helm/fullnet/templates/api-pdb.yaml',
    'deploy/helm/fullnet/templates/worker-deployment.yaml',
    'deploy/helm/fullnet/templates/worker-hpa.yaml',
    'deploy/helm/fullnet/templates/worker-pdb.yaml',
    'deploy/helm/fullnet/templates/migrator-job.yaml',
    'deploy/helm/fullnet/templates/data-protection-pvc.yaml',
    'deploy/helm/fullnet/templates/codegeneration-workspace-pvc.yaml',
    'deploy/helm/fullnet/templates/configmap.yaml',
    'deploy/helm/fullnet/templates/serviceaccount.yaml',
    'deploy/helm/fullnet/templates/networkpolicy.yaml',
    'deploy/helm/fullnet/templates/NOTES.txt',
  ];
  for (const file of required) {
    assert.equal(await exists(file), true, `${file} must exist`);
  }
});

test('values encode production replica, HPA, MaxConcurrency and budget keys', async () => {
  const values = await read('deploy/helm/fullnet/values.yaml');
  assert.match(values, /replicaCount:\s*3/);
  assert.match(values, /minReplicas:\s*3/);
  assert.match(values, /maxReplicas:\s*9/);
  assert.match(values, /replicaCount:\s*2/);
  assert.match(values, /minReplicas:\s*2/);
  assert.match(values, /maxReplicas:\s*8/);
  assert.match(values, /maxConcurrency:\s*1/);
  assert.match(values, /messaging:/);
  assert.match(values, /mode:\s*LegacyPolling/);
  assert.match(values, /consumerBufferHighWatermark:\s*256/);
  assert.match(values, /partitionKeyConcurrencySlots:\s*1/);
  assert.match(values, /offsetCommitMode:\s*PerMessage/);
  assert.match(values, /maximumSynchronousMessages:\s*1000/);
  assert.match(values, /executionTimeoutSeconds:\s*45/);
  assert.match(values, /databaseConnectionBudget:/);
  assert.match(values, /apiMaxPoolSize:/);
  assert.match(values, /workerMaxPoolSize:/);
  assert.match(values, /migrationReserve:/);
  assert.match(values, /healthReserve:\s*2/);
  assert.match(values, /workerCriticalReserve:\s*1/);
  assert.match(values, /apiAuthorizationReadReserve:\s*1/);
  assert.match(values, /apiPermitLimit:\s*37/);
  assert.match(values, /apiQueueLimit:\s*0/);
  assert.match(values, /workerPermitLimit:\s*7/);
  assert.match(values, /workerQueueLimit:\s*1/);
  assert.match(values, /edgeProtection:/);
  assert.match(values, /codeGeneration:/);
  assert.doesNotMatch(values, /enabledWhenProduction:/);
  assert.doesNotMatch(values, /\bredis:\s*$/m);
  assert.doesNotMatch(values, /bitnami/i);
});

test('Chart.yaml declares no DB/Redis/S3/observability dependencies', async () => {
  const chart = await read('deploy/helm/fullnet/Chart.yaml');
  assert.doesNotMatch(chart, /dependencies:/);
  assert.match(chart, /does NOT install|不安装/i);
});

test('API deployment uses zero-downtime rolling and hardened security context', async () => {
  const deployment = await read(
    'deploy/helm/fullnet/templates/api-deployment.yaml'
  );
  assert.match(deployment, /maxUnavailable:\s*0/);
  assert.match(deployment, /maxSurge:\s*1/);
  assert.match(deployment, /readOnlyRootFilesystem:\s*true|containerSecurityContext/);
  assert.match(deployment, /\/health\/startup/);
  assert.match(deployment, /\/health\/ready/);
  assert.match(deployment, /\/health\/live/);
  assert.match(deployment, /preStop/);
  assert.match(deployment, /secretKeyRef/);
  assert.doesNotMatch(deployment, /X-Forwarded-For/);
  // 滚动中的旧副本不能掩盖新一批副本集中到同一节点的问题。
  for (const role of ['api', 'worker']) {
    const template = await read(`deploy/helm/fullnet/templates/${role}-deployment.yaml`);
    assert.match(template, /matchLabelKeys:\s*\[pod-template-hash\]/);
  }
});

test('config map wires static database capacity budget and role-specific admission', async () => {
  const configMap = await read('deploy/helm/fullnet/templates/configmap.yaml');
  for (const key of [
    'DatabaseCapacity__Enabled',
    'DatabaseCapacity__HostRole',
    'DatabaseCapacity__PermitLimit',
    'DatabaseCapacity__QueueLimit',
    'DatabaseCapacity__AcquireTimeoutMilliseconds',
    'DatabaseCapacity__ExpectedMaxPoolSize',
    'DatabaseCapacity__HealthReserve',
    'DatabaseCapacity__CriticalWorkerReserve',
    'DatabaseCapacity__ApiMaxReplicas',
    'DatabaseCapacity__ApiMaxPoolSize',
    'DatabaseCapacity__WorkerMaxReplicas',
    'DatabaseCapacity__WorkerMaxPoolSize',
    'DatabaseCapacity__MigrationReserve',
    'DatabaseCapacity__TotalBudget',
  ]) {
    assert.match(configMap, new RegExp(key));
  }
  assert.match(configMap, /\.Values\.roles\.api/);
  assert.match(configMap, /\.Values\.roles\.worker/);
});

test('Migrator waits for ordinary dependency resources and uses a new Job on every revision', async () => {
  const job = await read('deploy/helm/fullnet/templates/migrator-job.yaml');
  assert.match(job, /kind:\s*Job/);
  assert.doesNotMatch(job, /helm\.sh\/hook/);
  assert.match(job, /\.Release\.Revision/);
  assert.match(job, /configMapRef/);
  assert.match(job, /serviceAccountName/);
  const release = await read('eng/deploy/Invoke-FullNetRelease.ps1');
  assert.match(release, /--wait-for-jobs/);
});

test('Ingress defaults to cookie affinity and never trusts raw client XFF alone', async () => {
  const ingress = await read('deploy/helm/fullnet/templates/api-ingress.yaml');
  assert.match(ingress, /session-cookie-name/);
  assert.match(ingress, /use-forwarded-headers/);
  assert.match(ingress, /禁止信任任意客户端 X-Forwarded-For/);
});

test('Ingress keeps existing SignalR sessions on their original pod during scale-up', () => {
  const render = (provider, extra = []) => spawnSync(helm, ['template', 'ingress-affinity', chartDir,
    '-f', path.join(chartDir, 'ci/values-role-api.yaml'),
    '-f', path.join(chartDir, `ci/values-provider-${provider}.yaml`),
    '--set', 'realtime.enabled=true', '--show-only', 'templates/api-ingress.yaml', ...extra
  ], { encoding: 'utf8', cwd: repositoryRoot });

  for (const provider of ['sqlserver', 'mysql']) {
    const enabled = render(provider);
    assert.equal(enabled.status, 0, enabled.stderr);
    assert.match(enabled.stdout, /nginx\.ingress\.kubernetes\.io\/affinity: "cookie"/);
    assert.match(enabled.stdout, /nginx\.ingress\.kubernetes\.io\/affinity-mode: "persistent"/);
  }

  const noAffinity = render('sqlserver', ['--set', 'realtime.transportMode=WebSocketsOnly,realtime.skipNegotiation=true,realtime.requireSessionAffinity=false']);
  assert.equal(noAffinity.status, 0, noAffinity.stderr);
  assert.doesNotMatch(noAffinity.stdout, /nginx\.ingress\.kubernetes\.io\/affinity(?:-mode)?:/);
});

test('helm contract orchestration passes lint, renders, and counterexamples', () => {
  const script = path.join(
    repositoryRoot,
    'scripts/testing/run-helm-contracts.mjs'
  );
  const result = spawnSync(process.execPath, [script], {
    encoding: 'utf8',
    cwd: repositoryRoot,
    env: process.env,
    shell: false,
  });
  assert.equal(
    result.status,
    0,
    `run-helm-contracts failed:\n${result.stdout}\n${result.stderr}`
  );
  assert.match(result.stdout, /Helm contract orchestration passed/);
});

test('rendered API manifest keeps Capacity-not-verified marker', () => {
  const rendered = renderHelm([
    'template', 'fullnet-api-check', chartDir,
    '-f', path.join(chartDir, 'ci/values-role-api.yaml'),
    '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'),
  ]);
  assert.equal(rendered.status, 0, rendered.stderr);
  assert.match(rendered.stdout, /Capacity-not-verified/);
  assert.match(rendered.stdout, /DatabaseCapacity__Enabled:\s*"true"/);
  assert.match(rendered.stdout, /DatabaseCapacity__HostRole:\s*"Api"/);
  assert.match(rendered.stdout, /DatabaseCapacity__PermitLimit:\s*"37"/);
  assert.match(rendered.stdout, /DatabaseCapacity__AuthorizationReadReserve:\s*"1"/);
  assert.match(rendered.stdout, /DatabaseCapacity__QueueLimit:\s*"0"/);
  assert.match(rendered.stdout, /fullnet\.io\/log-ingress:\s*collector/);
  assert.match(rendered.stdout, /DOTNET_ENVIRONMENT:\s*"Production"/);
  assert.match(rendered.stdout, /ASPNETCORE_ENVIRONMENT:\s*"Production"/);
  assert.match(rendered.stdout, /- name: FullNet__Logging__DeliveryMode/);
  assert.match(rendered.stdout, /- name: FullNet__Logging__ExpectedDeliveryMode/);
  assert.match(rendered.stdout, /kind:\s*Deployment/);
  assert.match(rendered.stdout, /component:\s*api/);
  assert.doesNotMatch(rendered.stdout, /kind:\s*StatefulSet/);
});

test('cluster pool budget includes rollout, draining, migration and operations for each role', () => {
  const render = (role, ...settings) => renderHelm(['template', 'pool-budget', chartDir,
    '-f', path.join(chartDir, 'ci/values-role-' + role + '.yaml'),
    '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'),
    '--show-only', 'templates/configmap.yaml', ...settings.flatMap(value => ['--set', value])]);
  for (const role of ['api', 'worker', 'migrator']) {
    const exact = render(role, 'databaseConnectionBudget.total=580');
    assert.equal(exact.status, 0, exact.stderr);
    assert.match(exact.stdout, /DatabaseCapacity__ApiMaxReplicas:\s*"11"/);
    assert.match(exact.stdout, /DatabaseCapacity__WorkerMaxReplicas:\s*"10"/);
    assert.match(exact.stdout, /DatabaseCapacity__OperationsReserve:\s*"20"/);
    assert.match(render(role, 'databaseConnectionBudget.total=579').stderr, /need 580 but total=579/);
  }
  assert.match(render('api', 'databaseConnectionBudget.apiDrainingReplicas=2').stderr, /need 620/);
  assert.match(render('api', 'api.hpa.maxReplicas=12').stderr, /need 700/);
  assert.match(render('api', 'api.hpa.maxReplicas=2').stderr, /must cover minReplicas/);
  assert.notEqual(render('api', 'databaseConnectionBudget.workerDrainingReplicas=0').status, 0);
  const fixed = render('api', 'api.hpa.enabled=false', 'worker.hpa.enabled=false',
    'api.replicaCount=4', 'worker.replicaCount=3', 'databaseConnectionBudget.total=330');
  assert.equal(fixed.status, 0, fixed.stderr);
  assert.match(fixed.stdout, /DatabaseCapacity__ApiMaxReplicas:\s*"6"/);
  assert.match(fixed.stdout, /DatabaseCapacity__WorkerMaxReplicas:\s*"5"/);
});

test('API authorization reserve cannot be negative or overdraw the process pool', () => {
  for (const [setting, expected] of [
    ['databaseConnectionBudget.apiAuthorizationReadReserve=-1', /minimum|greater than or equal to 0|must not be negative/],
    ['databaseConnectionBudget.apiTenantPermitLimit=37', /apiTenantPermitLimit must leave/],
    ['databaseConnectionBudget.apiBulkPermitLimit=38', /apiBulkPermitLimit must leave/],
    ['databaseConnectionBudget.workerBulkPermitLimit=7', /workerBulkPermitLimit must leave/],
    ['databaseConnectionBudget.workerTenantPermitLimit=8', /workerTenantPermitLimit must leave/],
    ['databaseConnectionBudget.apiPermitLimit=38', /requires 41 connections but apiMaxPoolSize=40/],
  ]) {
    const args = ['template', 'fullnet-api-reserve-check', chartDir,
      '-f', path.join(chartDir, 'ci/values-role-api.yaml'),
      '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'), '--set', setting];
    const rendered = renderHelm(args);
    assert.notEqual(rendered.status, 0);
    assert.match(rendered.stderr, expected);
  }
});

test('Collector ingress renders matching Pod route and application expectation', () => {
  for (const role of ['api', 'worker']) {
    const args = [
      'template',
      `fullnet-log-${role}-collector-check`,
      chartDir,
      '-f', path.join(chartDir, `ci/values-role-${role}.yaml`),
      '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'),
      '--set', 'logging.ingress=Collector',
      '--set', 'production=false',
      '--set', 'dotnetEnvironment=Staging',
    ];
    const rendered = renderHelm(args);
    assert.equal(rendered.status, 0, rendered.stderr);
    assert.match(rendered.stdout, /fullnet\.io\/log-ingress:\s*collector/);
    assert.match(rendered.stdout, /- name: FullNet__Logging__DeliveryMode\s+value: "Collector"/);
    assert.match(rendered.stdout, /- name: FullNet__Logging__ExpectedDeliveryMode\s+value: "Collector"/);
    assert.match(rendered.stdout, /DOTNET_ENVIRONMENT:\s*"Staging"/);
    assert.match(rendered.stdout, /ASPNETCORE_ENVIRONMENT:\s*"Staging"/);
  }
});

test('logging index route metadata is opt-in and requires a paired retention policy', () => {
  const base = [
    'template', 'fullnet-log-index-route-check', chartDir,
    '-f', path.join(chartDir, 'ci/values-role-api.yaml'),
    '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'),
    '--set', 'production=false',
    '--set', 'dotnetEnvironment=Staging',
    '--set', 'logging.ingress=Collector',
  ];
  const render = (extra) => {
    const args = [...base, ...extra];
    return renderHelm(args);
  };

  const disabled = render([]);
  assert.equal(disabled.status, 0, disabled.stderr);
  assert.doesNotMatch(disabled.stdout, /FullNet__Logging__IndexRouteVersion/);

  const enabled = render(['--set', 'logging.indexRouteVersion=2', '--set', 'logging.indexRetentionDays=30']);
  assert.equal(enabled.status, 0, enabled.stderr);
  assert.match(enabled.stdout, /- name: FullNet__Logging__IndexRouteVersion\s+value: "2"/);
  assert.match(enabled.stdout, /- name: FullNet__Logging__IndexRetentionDays\s+value: "30"/);

  const unpaired = render(['--set', 'logging.indexRouteVersion=2']);
  assert.notEqual(unpaired.status, 0);
  assert.match(unpaired.stderr, /must be configured together/);
});

test('production Collector renders matching route and keeps capacity unverified', () => {
  for (const role of ['api', 'worker']) {
    const args = [
      'template', `fullnet-log-collector-${role}-production-check`, chartDir,
      '-f', path.join(chartDir, `ci/values-role-${role}.yaml`),
      '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'),
      '--set', 'logging.ingress=Collector',
    ];
    const rendered = renderHelm(args);
    assert.equal(rendered.status, 0, rendered.stderr);
    assert.match(rendered.stdout, /fullnet\.io\/log-ingress: collector/);
    assert.match(rendered.stdout, /- name: FullNet__Logging__DeliveryMode\s+value: "Collector"/);
    assert.match(rendered.stdout, /- name: FullNet__Logging__ExpectedDeliveryMode\s+value: "Collector"/);
    assert.match(rendered.stdout, /DOTNET_ENVIRONMENT: "Production"/);
    assert.match(rendered.stdout, /Capacity-not-verified/);
    assert.doesNotMatch(rendered.stdout, /FullNet__Logging__Kafka__BootstrapServers/);
  }
});

test('non-production Local ingress renders matching Pod route and application expectation', () => {
  for (const role of ['api', 'worker']) {
    const args = [
      'template', `fullnet-log-${role}-local-check`, chartDir,
      '-f', path.join(chartDir, `ci/values-role-${role}.yaml`),
      '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'),
      '--set', 'logging.ingress=Local',
      '--set', 'logging.kafka.caSecretName=log-broker-ca',
      '--set', 'production=false',
      '--set', 'dotnetEnvironment=Staging',
    ];
    const rendered = renderHelm(args);
    assert.equal(rendered.status, 0, rendered.stderr);
    assert.match(rendered.stdout, /fullnet\.io\/log-ingress:\s*local/);
    assert.match(rendered.stdout, /- name: FullNet__Logging__DeliveryMode\s+value: "Local"/);
    assert.match(rendered.stdout, /- name: FullNet__Logging__ExpectedDeliveryMode\s+value: "Local"/);
    assert.match(rendered.stdout, /DOTNET_ENVIRONMENT:\s*"Staging"/);
    assert.match(rendered.stdout, /ASPNETCORE_ENVIRONMENT:\s*"Staging"/);
    assert.doesNotMatch(rendered.stdout, /FullNet__Logging__Kafka__/);
    assert.doesNotMatch(rendered.stdout, /kafka-log-ca|log-broker-ca/);
  }
});

test('explicit logging ingress requires a non-production .NET environment in preview', () => {
  for (const ingress of ['Local', 'Collector']) {
    const args = [
      'template', `fullnet-log-${ingress.toLowerCase()}-environment-check`, chartDir,
      '-f', path.join(chartDir, 'ci/values-role-api.yaml'),
      '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'),
      '--set', `logging.ingress=${ingress}`,
      '--set', 'production=false',
    ];
    const rendered = renderHelm(args);
    assert.notEqual(rendered.status, 0);
    assert.match(rendered.stderr, /dotnetEnvironment must be Staging or Development for non-production logging ingress/);
  }
});

test('production chart cannot run with a non-production .NET environment', () => {
  for (const environment of ['Staging', 'Development']) {
    const args = [
      'template', `fullnet-${environment.toLowerCase()}-production-check`, chartDir,
      '-f', path.join(chartDir, 'ci/values-role-api.yaml'),
      '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'),
      '--set', `dotnetEnvironment=${environment}`,
    ];
    const rendered = renderHelm(args);
    assert.notEqual(rendered.status, 0);
    assert.match(rendered.stderr, /dotnetEnvironment must be Production when production=true/);
  }
});

test('ApplicationKafka requires dedicated Secrets and frozen routes in Staging and Production', () => {
  for (const environment of ['Staging', 'Production']) {
    for (const role of ['api', 'worker']) {
      const args = [
        'template', `fullnet-log-${role}-kafka-check`, chartDir,
        '-f', path.join(chartDir, `ci/values-role-${role}.yaml`),
        '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'),
        '--set', `production=${environment === 'Production'}`,
        '--set', `dotnetEnvironment=${environment}`,
        '--set', 'logging.ingress=ApplicationKafka',
      ];
      const render = (extra = []) => renderHelm([...args, ...extra]);
      const missing = render();
      assert.notEqual(missing.status, 0);
      assert.match(missing.stderr, /logging\.kafka\.configurationSecretName/);

      const missingRoute = render(['--set', 'logging.kafka.configurationSecretName=log-producer-config']);
      assert.notEqual(missingRoute.status, 0);
      assert.match(missingRoute.stderr, /requires logging.indexRouteVersion/);

      const rendered = render([
        '--set', 'logging.kafka.configurationSecretName=log-producer-config',
        '--set', 'logging.indexRouteVersion=2',
        '--set', 'logging.indexRetentionDays=30',
      ]);
      assert.equal(rendered.status, 0, rendered.stderr);
      assert.match(rendered.stdout, /fullnet\.io\/log-ingress:\s*applicationkafka/);
      assert.match(rendered.stdout, new RegExp(`DOTNET_ENVIRONMENT:\\s*"${environment}"`));
      assert.match(rendered.stdout, /Capacity-not-verified/);
      assert.match(rendered.stdout, /- name: FullNet__Logging__DeliveryMode\s+value: "ApplicationKafka"/);
      const configMapDocument = rendered.stdout.split(/^---\s*$/m)
        .find((document) => /kind: ConfigMap/.test(document));
      const deploymentDocument = rendered.stdout.split(/^---\s*$/m)
        .find((document) => /kind: Deployment/.test(document));
      assert.ok(configMapDocument);
      assert.ok(deploymentDocument);
      assert.doesNotMatch(configMapDocument, /FullNet__Logging__(?:Expected)?DeliveryMode/);
      assert.match(deploymentDocument, /- name: FullNet__Logging__DeliveryMode\s+value: "ApplicationKafka"/);
      assert.match(deploymentDocument, /- name: FullNet__Logging__ExpectedDeliveryMode\s+value: "ApplicationKafka"/);
      assert.match(rendered.stdout, /- name: FullNet__Logging__Kafka__BootstrapServers\s+valueFrom:\s+secretKeyRef:\s+name: "log-producer-config"\s+key: bootstrapServers/);
      assert.match(rendered.stdout, /- name: FullNet__Logging__Kafka__GeneralTopic\s+valueFrom:\s+secretKeyRef:\s+name: "log-producer-config"\s+key: generalTopic/);
      assert.doesNotMatch(rendered.stdout, /- secretRef:\s*\n\s*name: "log-producer-config"/);
      assert.doesNotMatch(deploymentDocument, /FullNet__Logging__Kafka__SslCaLocation|kafka-log-ca/);

      const withPrivateCa = render([
        '--set', 'logging.kafka.configurationSecretName=log-producer-config',
        '--set', 'logging.kafka.caSecretName=log-broker-ca',
        '--set', 'logging.indexRouteVersion=2',
        '--set', 'logging.indexRetentionDays=30',
      ]);
      assert.equal(withPrivateCa.status, 0, withPrivateCa.stderr);
      assert.match(withPrivateCa.stdout, /- name: FullNet__Logging__Kafka__SslCaLocation\s+value: "\/var\/run\/fullnet\/logging\/kafka-ca\/ca\.crt"/);
      assert.match(withPrivateCa.stdout, /- name: kafka-log-ca\s+mountPath: \/var\/run\/fullnet\/logging\/kafka-ca\s+readOnly: true/);
      assert.match(withPrivateCa.stdout, /- name: kafka-log-ca\s+secret:\s+secretName: "log-broker-ca"\s+items:\s+- key: ca\.crt\s+path: ca\.crt/);
    }
  }
});

test('production Console-only Local ingress remains rejected by Helm', () => {
  for (const ingress of ['Local']) {
    const args = [
      'template', `fullnet-log-${ingress.toLowerCase()}-check`, chartDir,
      '-f', path.join(chartDir, 'ci/values-role-api.yaml'),
      '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'),
      '--set', `logging.ingress=${ingress}`,
    ];
    const rendered = renderHelm(args);
    assert.notEqual(rendered.status, 0);
    assert.match(rendered.stderr, /logging\.ingress=Local requires logging.localFile.enabled/);
  }
});

test('production Local files require persistent storage and an exclusive single replica', () => {
  const base = ['template', 'fullnet-local-files', chartDir,
    '-f', path.join(chartDir, 'ci/values-role-api.yaml'),
    '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'),
    '--set', 'logging.ingress=Local', '--set', 'logging.localFile.enabled=true'];
  const render = (extra) => renderHelm([...base, ...extra]);
  const missingVolume=render([]);
  assert.notEqual(missingVolume.status, 0);
  assert.match(missingVolume.stderr, /localFile.existingClaimName is required/);
  const concurrent=render(['--set','logging.localFile.existingClaimName=log-files']);
  assert.notEqual(concurrent.status, 0);
  assert.match(concurrent.stderr, /one replica per role and API\/Worker HPA disabled/);
  const accepted = render(['--set','logging.localFile.existingClaimName=log-files', '--set','api.replicaCount=1', '--set','api.hpa.enabled=false']);
  assert.equal(accepted.status, 0, accepted.stderr);
  assert.match(accepted.stdout, /FullNet__Logging__LocalFile__Directory\s+value: "\/var\/fullnet\/logs"/);
  assert.match(accepted.stdout, /FullNet__Logging__LocalFile__PriorityReservePercent\s+value: "20"/);
  for (const percent of ['0', '50']) {
    const configured = render(['--set','logging.localFile.existingClaimName=log-files', '--set','api.replicaCount=1', '--set','api.hpa.enabled=false', '--set',`logging.localFile.priorityReservePercent=${percent}`]);
    assert.equal(configured.status, 0, configured.stderr);
    assert.match(configured.stdout, new RegExp(`FullNet__Logging__LocalFile__PriorityReservePercent\\s+value: "${percent}"`));
  }
  for (const percent of ['-1', '51', '20.5']) {
    const rejected = render(['--set','logging.localFile.existingClaimName=log-files', '--set','api.replicaCount=1', '--set','api.hpa.enabled=false', '--set',`logging.localFile.priorityReservePercent=${percent}`]);
    assert.notEqual(rejected.status, 0);
    assert.match(rejected.stderr, /priorityReservePercent/);
  }
  assert.match(accepted.stdout, /claimName: "log-files"/);
  assert.match(accepted.stdout, /strategy:\s+type: Recreate/);
  assert.doesNotMatch(accepted.stdout, /kind: HorizontalPodAutoscaler/);
  assert.notEqual(render(['--set','logging.ingress=Collector', '--set','logging.localFile.existingClaimName=log-files']).status, 0);
  const nonLocal=render(['--set','logging.ingress=Collector','--set','logging.localFile.enabled=false','--set','api.replicaCount=1']);
  assert.notEqual(nonLocal.status,0);
  assert.match(nonLocal.stderr,/(?:api\.replicaCount|\/api\/replicaCount)/);
  assert.match(nonLocal.stderr,/minimum|greater than or equal to 2/i);
  const worker=render(['--set','roles.api=false','--set','roles.worker=true','--set','logging.localFile.existingClaimName=log-files','--set','worker.replicaCount=1']);
  assert.notEqual(worker.status,0);assert.match(worker.stderr,/API\/Worker HPA disabled/);
  const workerAccepted=render(['--set','roles.api=false','--set','roles.worker=true','--set','logging.localFile.existingClaimName=log-files','--set','worker.replicaCount=1','--set','worker.hpa.enabled=false']);
  assert.equal(workerAccepted.status,0,workerAccepted.stderr);assert.doesNotMatch(workerAccepted.stdout,/kind: HorizontalPodAutoscaler/);
});


test('API and Worker mount the configured Data Protection certificate and inject its password from Secret', () => {
  for (const role of ['api', 'worker']) {
    const args = ['template', 'fullnet-review', chartDir, '-f', path.join(chartDir, `ci/values-role-${role}.yaml`),
      '-f', path.join(chartDir, 'ci/values-provider-sqlserver.yaml'), '--set', 'dataProtection.certificateSecretName=review-dp',
      '--set', 'dataProtection.certificateSecretKey=custom.pfx', '--set', 'dataProtection.certificatePasswordSecretKey=custom-password'];
    const result = renderHelm(args);
    assert.equal(result.status, 0, result.stderr);
    assert.match(result.stdout, /name: DataProtection__CertificatePath\s+value: \/var\/fullnet\/data-protection-certificate\/active.pfx/);
    assert.match(result.stdout, /name: DataProtection__CertificatePassword\s+valueFrom:\s+secretKeyRef:\s+name: review-dp\s+key: custom-password/);
    assert.match(result.stdout, /secretName: review-dp\s+items:\s+- key: custom.pfx\s+path: active.pfx/);
    assert.match(result.stdout, /mountPath: \/var\/fullnet\/data-protection-certificate\s+readOnly: true/);
  }
});
