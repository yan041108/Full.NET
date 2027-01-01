import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtemp, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import path from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const chart = path.join(root, 'deploy/helm/fullnet');
const helm = process.env.FULLNET_HELM_BINARY ?? 'helm';
const render = (role, extra = [], provider = 'sqlserver') => {
  const result = spawnSync(helm, ['template', 'runtime-config', chart,
  '-f', path.join(chart, `ci/values-role-${role}.yaml`),
  '-f', path.join(chart, `ci/values-provider-${provider}.yaml`),
  '--set', 'database.connectionSecretName=selected-database', ...extra], { encoding: 'utf8', cwd: root });
  return { ...result, stdout: result.stdout?.replaceAll('\r\n', '\n') };
};
const valid = result => assert.equal(result.status, 0, result.stderr || result.error?.message);

// 运行配置可能由多个角色共用，显式环境变量必须对每个常驻角色保持关闭。
for (const role of ['api', 'worker', 'migrator']) {
  test(`CDC window: shared runtime configuration cannot enable the ${role} cutover gate`, () => {
    const result = render(role, ['--set', 'runtime.configMapName=shared-config,runtime.secretName=shared-secret']);
    valid(result);
    assert.doesNotMatch(result.stdout, /^kind: Pod$/m);
    assert.equal(result.stdout.match(/Messaging__DeliveryCutover__Enabled/g)?.length, 1);
    const workload = result.stdout.split('\n---\n').find(part => /^kind: (?:Deployment|Job)$/m.test(part));
    assert.ok(workload);
    const env = workload.split('\n          env:\n')[1]?.split('\n          volumeMounts:')[0];
    assert.match(env, /- name: Messaging__DeliveryCutover__Enabled\s+value: "false"/);
  });
}

const apiDigest = 'sha256:' + 'a'.repeat(64);
const windowValues = {
  image: { digests: { api: apiDigest } },
  runtime: { configMapName: 'api-settings', secretName: 'api-credentials' },
  databaseConnectionBudget: { total: 620 },
};

async function renderWindow(role, provider, overrides = {}) {
  const directory = await mkdtemp(path.join(tmpdir(), 'fullnet-cdc-values-'));
  try {
    const values = path.join(directory, 'window.json');
    await writeFile(values, JSON.stringify({ ...windowValues, ...overrides }));
    return spawnSync(process.execPath, ['eng/deploy/Render-FullNetCdcWindow.mjs', 'business', 'cdc-test',
      path.join(chart, `ci/values-role-${role}.yaml`), path.join(chart, `ci/values-provider-${provider}.yaml`), values],
    { cwd: root, encoding: 'utf8' });
  } finally {
    await rm(directory, { recursive: true, force: true });
  }
}

for (const provider of ['sqlserver', 'mysql', 'postgresql', 'oracle']) {
  test(`CDC window: ${provider} renders one bounded Pod outside API Service and Deployment selectors`, async () => {
    const result = await renderWindow('api', provider);
    valid(result);
    const pod = JSON.parse(result.stdout);
    assert.equal(pod.kind, 'Pod');
    assert.equal(pod.metadata.namespace, 'cdc-test');
    assert.equal(pod.metadata.name, 'business-fullnet-cdc-cutover');
    assert.equal(pod.metadata.labels['app.kubernetes.io/component'], 'cdc-cutover');
    assert.equal(pod.metadata.labels['app.kubernetes.io/instance'], 'business');
    assert.equal(pod.spec.restartPolicy, 'Never');
    assert.equal(pod.spec.activeDeadlineSeconds, 300);
    assert.equal(pod.spec.automountServiceAccountToken, false);
    assert.equal(pod.spec.containers.length, 1);
    const [api] = pod.spec.containers;
    assert.equal(api.image, 'fullnet-api@' + apiDigest);
    assert.equal(api.readinessProbe.httpGet.path, '/health/ready');
    assert.equal(api.securityContext.allowPrivilegeEscalation, false);
    assert.deepEqual(api.envFrom, [
      { configMapRef: { name: 'business-fullnet-config' } },
      { configMapRef: { name: 'api-settings' } },
      { secretRef: { name: 'api-credentials' } },
    ]);
    const gate = 'Messaging__DeliveryCutover__Enabled';
    assert.deepEqual(api.env.filter(item => item.name === gate), [{ name: gate, value: 'true' }]);
    assert.equal(api.env.find(item => item.name === 'Database__ConnectionString').valueFrom.secretKeyRef.name, 'fullnet-database');
    assert.equal(api.env.find(item => item.name === 'Database__Provider').valueFrom.configMapKeyRef.name, 'business-fullnet-config');
  });
}

test('CDC window: invalid roles, configuration and insufficient budgets emit no Pod', async () => {
  for (const [role, overrides, reason] of [
    ['worker', {}, /API-only/],
    ['migrator', {}, /API-only/],
    ['api', { image: {} }, /image.digests.api/],
    ['api', { runtime: {} }, /external runtime configuration/],
    ['api', { networkPolicy: { enabled: false } }, /NetworkPolicy/],
    ['api', { databaseConnectionBudget: { total: 619 } }, /requires 620/],
    ['api', { api: { hpa: { enabled: false }, replicaCount: 13 } }, /requires 660/],
    ['api', { edgeProtection: { globalRateLimitPerSecond: 20 } }, /exceeds edge global rate budget/],
  ]) {
    const result = await renderWindow(role, 'sqlserver', overrides);
    assert.notEqual(result.status, 0);
    assert.equal(result.stdout, '');
    assert.match(result.stderr, reason);
  }
});

// 校验实际渲染结果，外部运行配置不得改变数据库连接的显式权威引用。
for (const role of ['api', 'worker', 'migrator']) {
  test(`runtime configuration: ${role} preserves string references and explicit database binding`, () => {
    const baseline = render(role); valid(baseline);
    assert.doesNotMatch(baseline.stdout, /(?:configMapRef|secretRef):\s+name: "(?:true|123)"/);
    const configured = render(role, ['--set-string', 'runtime.configMapName=true', '--set-string', 'runtime.secretName=123']);
    valid(configured);
    const map = configured.stdout.indexOf('configMapRef:\n                name: "true"');
    const secret = configured.stdout.indexOf('secretRef:\n                name: "123"');
    assert.ok(map >= 0 && secret > map, '运行 Secret 应覆盖外部 ConfigMap 的同名环境变量');
    assert.match(configured.stdout, /name: Database__ConnectionString\s+valueFrom:\s+secretKeyRef:\s+name: "selected-database"/);
  });

  test(`runtime configuration: ${role} includes extra mounts only when configured`, () => {
    const baseline = render(role); valid(baseline); assert.doesNotMatch(baseline.stdout, /runtime-extra-ca/);
    const configured = render(role, ['--set-json', 'runtime.volumes=[{"name":"runtime-extra-ca","configMap":{"name":"extra-ca"}}]',
      '--set-json', 'runtime.volumeMounts=[{"name":"runtime-extra-ca","mountPath":"/etc/fullnet/extra-ca","readOnly":true}]']);
    valid(configured);
    assert.equal((configured.stdout.match(/name: runtime-extra-ca\b/g) ?? []).length, 2);
    assert.match(configured.stdout, /mountPath: \/etc\/fullnet\/extra-ca/);
    assert.match(configured.stdout, /configMap:\s+name: extra-ca/);
  });
}

for (const [overlay, provider] of [
  ['sqlserver', 'SqlServer'],
  ['mysql', 'MySql'],
  ['postgresql', 'PostgreSql'],
  ['oracle', 'Oracle'],
]) {
  test(`database configuration: ${provider} explicitly binds the provider and Secret for every role`, () => {
    for (const role of ['api', 'worker', 'migrator']) {
      const result = render(role, [
        '--set-string', 'runtime.configMapName=external-settings',
        '--set-string', 'runtime.secretName=external-credentials',
        '--set-string', 'database.connectionSecretName=true',
        '--set-string', 'database.connectionSecretKey=123',
      ], overlay);
      valid(result);
      const documents = result.stdout.split('\n---\n');
      const config = documents.find(document => /^kind: ConfigMap$/m.test(document));
      const workloadKind = role === 'migrator' ? 'Job' : 'Deployment';
      const workload = documents.find(document => new RegExp(`^kind: ${workloadKind}$`, 'm').test(document));
      assert.ok(config && workload, `${provider}/${role} must render a ConfigMap and ${workloadKind}`);
      const configName = config.match(/^  name: ([a-z0-9-]+)$/m)?.[1];
      assert.ok(configName);
      assert.match(config, new RegExp(`^  Database__Provider: "${provider}"$`, 'm'));
      assert.match(workload, /configMapRef:\s+name: "external-settings"/);
      assert.match(workload, /secretRef:\s+name: "external-credentials"/);
      assert.match(workload, new RegExp(`- name: Database__Provider\\s+valueFrom:\\s+configMapKeyRef:\\s+name: "${configName}"\\s+key: Database__Provider`));
      assert.match(workload, /- name: Database__ConnectionString\s+valueFrom:\s+secretKeyRef:\s+name: "true"\s+key: "123"/);
    }
  });
}

test('database configuration: rejects invalid provider and Secret values before rendering', () => {
  for (const [key, value] of [
    ['provider', 'Postgresql'],
    ['provider', null],
    ['connectionSecretName', 'FullNet-Database'],
    ['connectionSecretKey', ''],
    ['connectionSecretKey', 'credentials/password'],
  ]) {
    const setting = `database.${key}`;
    const args = value === null ? ['--set', `${setting}=null`] : ['--set-string', `${setting}=${value}`];
    const invalid = render('migrator', args, 'oracle');
    assert.notEqual(invalid.status, 0, `${setting}=${value} should fail`);
    assert.match(invalid.stderr, new RegExp(key));
  }
});

for (const [overlay, provider] of [['tidb', 'TiDb'], ['oceanbase', 'OceanBase']]) {
  test(`distributed migration: ${provider} renders a migration-only Job with its own credential`, () => {
    const result = render('migrator', ['--set-string', 'migrator.connectionSecretKey=migrationDsn'], overlay);
    valid(result);
    assert.doesNotMatch(result.stdout, /^kind: Deployment$/m);
    const job = result.stdout.split('\n---\n').find(part => /^kind: Job$/m.test(part));
    assert.ok(job);
    assert.match(job, /args:\s+\[\]/);
    assert.match(job, /backoffLimit: 0/);
    assert.match(job, /- name: Database__MySqlGuidStorageMode\s+value: "Binary16"/);
    assert.match(job, new RegExp(`- name: Database__ConnectionString\\s+valueFrom:\\s+secretKeyRef:\\s+name: "fullnet-${overlay}-migrator"\\s+key: "migrationDsn"`));
    assert.doesNotMatch(job, /selected-database/);
    if (provider === 'OceanBase')
      assert.match(job, /- name: Database__OceanBaseTenant\s+value: "fullnet"/);
    else assert.doesNotMatch(job, /Database__OceanBaseTenant/);
  });

  test(`distributed migration: ${provider} rejects business roles, seeds and shared credentials`, () => {
    for (const role of ['api', 'worker']) {
      const result = render(role, [], overlay);
      assert.notEqual(result.status, 0);
      assert.match(result.stderr, /require a Migrator-only release/);
    }
    for (const [setting, diagnostic] of [
      ['migrator.seedArgs={--seed,baseline}', /seedArgs must be empty/],
      ['migrator.connectionSecretName=', /dedicated migration Secret/],
      ['migrator.connectionSecretName=selected-database', /dedicated migration Secret/],
      [`runtime.secretName=fullnet-${overlay}-migrator`, /dedicated migration Secret/],
    ]) {
      const result = render('migrator', ['--set', setting], overlay);
      assert.notEqual(result.status, 0);
      assert.match(result.stderr, diagnostic);
    }
  });
}

test('distributed migration: OceanBase requires an explicit business tenant', () => {
  for (const tenant of ['', 'SyS']) {
    const result = render('migrator', ['--set-string', `database.oceanBaseTenant=${tenant}`], 'oceanbase');
    assert.notEqual(result.status, 0);
    assert.match(result.stderr, /must name an OceanBase business tenant/);
  }
});

test('database configuration: API and Worker never reference the dedicated migration Secret', () => {
  for (const role of ['api', 'worker']) {
    const result = render(role, ['--set-string', 'migrator.connectionSecretName=private-migrator'], 'mysql');
    valid(result);
    assert.doesNotMatch(result.stdout, /private-migrator/);
    for (const setting of ['database.connectionSecretName', 'runtime.secretName']) {
      const leaked = render(role, ['--set-string', 'migrator.connectionSecretName=private-migrator',
        '--set-string', `${setting}=private-migrator`], 'mysql');
      assert.notEqual(leaked.status, 0);
      assert.match(leaked.stderr, /dedicated migration Secret/);
    }
  }
});

for (const [name, args] of [
  ['non-string reference', ['--set', 'runtime.configMapName=123']],
  ['non-array mounts', ['--set-json', 'runtime.volumeMounts={"name":"invalid"}']],
  ['unknown setting', ['--set', 'runtime.unrecognized=true']],
]) {
  test(`runtime configuration: rejects ${name}`, () => {
    valid(render('api'));
    const invalid = render('api', args);
    assert.notEqual(invalid.status, 0);
    assert.ok(invalid.stderr.length > 0);
  });
}

for (const role of ['api', 'worker']) {
  test(`runtime configuration: ${role} leaves replica count to its enabled HPA`, () => {
    const autoscaled = render(role);
    const fixed = render(role, ['--set', `${role}.hpa.enabled=false,${role}.replicaCount=4`]);
    valid(autoscaled);
    valid(fixed);
    const deployment = output => output.split('\n---\n').find(part => part.includes('kind: Deployment'));
    assert.match(autoscaled.stdout, /kind: HorizontalPodAutoscaler/);
    assert.doesNotMatch(deployment(autoscaled.stdout), /^  replicas:/m);
    assert.doesNotMatch(fixed.stdout, /kind: HorizontalPodAutoscaler/);
    assert.match(deployment(fixed.stdout), /^  replicas: 4$/m);
  });

  test(`runtime configuration: ${role} switches versioned external references in its Pod template`, () => {
    const manifests = ['v1', 'v2', 'v1'].map(version => {
      const rendered = render(role, [
        '--set', `runtime.configMapName=runtime-${version}`,
        '--set', `runtime.secretName=credentials-${version}`,
      ]);
      valid(rendered);
      const deployment = rendered.stdout.split('\n---\n').find(part => part.includes('kind: Deployment'));
      assert.match(deployment, new RegExp(`configMapRef:\\s+name: "runtime-${version}"`));
      assert.match(deployment, new RegExp(`secretRef:\\s+name: "credentials-${version}"`));
      return deployment;
    });
    assert.equal(manifests[2], manifests[0]);
    assert.equal(manifests[1].replace('runtime-v2', 'runtime-v1').replace('credentials-v2', 'credentials-v1'), manifests[0]);
  });

  test(`runtime configuration: ${role} rolls when only Chart configuration changes`, () => {
    const digest = output => output.match(/checksum\/config: "([a-f0-9]{64})"/)?.[1];
    const initial = render(role);
    const changed = render(role, ['--set', 'databaseConnectionBudget.' + role + 'QueueLimit=33']);
    const restored = render(role);
    for (const result of [initial, changed, restored]) valid(result);
    assert.ok(digest(initial.stdout));
    assert.ok(digest(changed.stdout));
    assert.notEqual(digest(initial.stdout), digest(changed.stdout));
    assert.equal(digest(initial.stdout), digest(restored.stdout));
    const deployment = output => output.split('\n---\n').find(part => part.includes('kind: Deployment'));
    assert.equal(deployment(initial.stdout), deployment(changed.stdout).replace(digest(changed.stdout), digest(initial.stdout)));
  });
}
