import { execFileSync, spawn } from 'node:child_process';
import { createHash } from 'node:crypto';
import { mkdir, mkdtemp, readFile, readdir, writeFile } from 'node:fs/promises';
import { basename, dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { testRunEnvironment, withTestRun } from './test-run-context.mjs';
import { summarizeTrxOutcomes } from './summarize-trx-outcomes.mjs';
import { validatePublishWarnings } from './api-native-aot-publish-warnings.mjs';

// 仅操作 Docker Desktop 的本地 Linux 引擎。集群、容器、端口和证据目录均由本次执行独占。
const provider = process.argv[4] ?? 'SqlServer';
const scenario = process.argv[5] ?? 'organization';
const nativeRoot = process.argv[6] && resolve(process.argv[6]);
const priorNativeEvidence = process.argv[7] && resolve(process.argv[7]);
const failover = ['workflow-four-worker-replacement', 'workflow-four-broker-failover'].includes(scenario);
if ((!failover && !['organization', 'workflow', 'workflow-soak', 'workflow-four', 'workflow-four-soak'].includes(scenario))
  || (failover && !nativeRoot)
  || (priorNativeEvidence && !failover)
  || process.platform !== 'win32' || ![4, 5, 6, 7, 8].includes(process.argv.length) || !['SqlServer', 'MySql'].includes(provider)) {
  throw Error('Windows 本地验收用法：node scripts/testing/run-messaging-kind.mjs <独立构建目录> <证据目录> [SqlServer|MySql] [organization|workflow|workflow-soak|workflow-four|workflow-four-soak|workflow-four-worker-replacement|workflow-four-broker-failover] [Native AOT 发布根目录 [同库原生四流通过证据目录]]');
}
const root = fileURLToPath(new URL('../../', import.meta.url));
const build = resolve(process.argv[2]);
const output = resolve(process.argv[3]);
const hosts = ['Full.NET.IntegrationTests', 'Full.NET.Host.Api', 'Full.NET.Host.Worker'];
const binaries = hosts.map(host => join(build, 'bin', host, 'release', host + '.dll'));
const workflowBinaries = hosts.slice(1).map(host => join(build, 'bin', host, 'release', 'Full.NET.Modules.Workflow.dll'));
const native = {};
const artifacts = [binaries[0]];
const nativeDirectories = [];
const workflowInputs = [];
const workflowInput = entry =>
  /^src\/(?:Modules\/Full\.NET\.Modules\.(?:Workflow|Messaging)|BuildingBlocks\/Full\.NET\.(?:Messaging|Modularity|Data\.Dapper))(?:[/.])/u.test(entry.file);
async function readJson(file) {
  return JSON.parse(await readFile(file, 'utf8'));
}
async function readAdoptedApi(directory) {
  const records = ['adoption-evidence.json', 'source-snapshot.json', 'snapshot-check.json', 'publish.log']
    .map(file => join(directory, file));
  const [adoption, snapshot, check] = await Promise.all(records.slice(0, 3).map(readJson));
  const manifest = adoption.publisherManifest;
  const executable = join(directory, 'publish', hosts[1]);
  const bytes = await readFile(executable);
  const warnings = validatePublishWarnings(await readFile(records[3], 'utf8'), 'api');
  if (manifest.role !== 'api' || manifest.properties.FullNetPublishMode !== 'NativeAot'
    || manifest.properties.RuntimeIdentifier !== 'linux-x64' || manifest.properties.SelfContained !== 'true'
    || warnings.length !== adoption.allowlistedWarnings || bytes.length !== manifest.executableBytes
    || bytes.subarray(0, 6).toString('hex') !== '7f454c460201' || bytes.readUInt16LE(18) !== 62
    || createHash('sha256').update(bytes).digest('hex') !== adoption.artifactSha256
    || snapshot.id !== check.snapshotId || snapshot.baseRef !== check.baseline || check.changes !== 0
    || !/^[a-f0-9]{40}$/.test(snapshot.baseRef) || !/^[a-f0-9]{64}$/.test(adoption.sourceBefore.sha256)
    || adoption.sourceBefore.sha256 !== adoption.sourceAfter.sha256 || adoption.sourceBefore.count !== adoption.sourceAfter.count
    || !(Date.parse(snapshot.createdAt) <= Date.parse(adoption.startedAt) && Date.parse(adoption.startedAt) <= Date.parse(check.checkedAt))) {
    throw Error('复用的 API Native AOT 发布产物、源码快照或告警证据无效');
  }
  if (!priorNativeEvidence) {
    // 使用发布前 Git 快照还原业务和投递共享输入，包括当时尚未提交的文件。
    const tracked = new Map(execFileSync('git', ['ls-tree', '-r', '-z', snapshot.baseRef, 'src'],
      { cwd: root, encoding: 'utf8', maxBuffer: 16 * 1024 * 1024 })
      .split('\0').filter(Boolean).map(line => {
        const [metadata, file] = line.split('\t');
        return [file, metadata.split(' ').at(-1)];
      }));
    for (const [file, record] of Object.entries(snapshot.files)) {
      if (workflowInput({ file })) tracked.set(file, record.worktreeHash);
    }
    const files = [...tracked].filter(([file, hash]) => workflowInput({ file }) && hash).map(([file]) => file);
    const current = execFileSync('git', ['hash-object', '--stdin-paths'],
      { cwd: root, encoding: 'utf8', stdio: ['pipe', 'pipe', 'pipe'], input: files.join('\n') + '\n' }).trim().split(/\r?\n/u);
    if (files.length !== current.length || files.some((file, index) => current[index] !== tracked.get(file))) {
      throw Error('复用的 API Native AOT 源码与当前 Workflow/投递共享输入不一致');
    }
    workflowInputs.push(await Promise.all(files.map(async file => ({
      file, sha256: createHash('sha256').update(await readFile(join(root, file))).digest('hex'),
    }))));
  }
  native.Api = { executable, sha256: adoption.artifactSha256, head: snapshot.baseRef };
  nativeDirectories.push(dirname(executable));
  artifacts.push(...records);
}
async function getFiles(directory) {
  const files = [];
  for (const entry of await readdir(directory, { withFileTypes: true })) {
    const file = join(directory, entry.name);
    if (entry.isSymbolicLink()) throw Error('Native AOT 发布目录包含符号链接');
    if (entry.isDirectory()) files.push(...await getFiles(file));
    else if (entry.isFile() && !/\.(?:dbg|pdb)$/i.test(entry.name)) files.push(file);
  }
  return files.sort();
}
if (nativeRoot) {
  for (const [role, name] of [['Api', hosts[1]], ['Worker', hosts[2]]]) {
    const manifestPath = join(nativeRoot, role === 'Api' ? 'latest.json' : 'latest-worker.json');
    const manifest = await readJson(manifestPath).catch(error => {
      if (role !== 'Api' || error.code !== 'ENOENT') throw error;
      return null;
    });
    if (!manifest) {
      await readAdoptedApi(join(nativeRoot, 'adopted-api'));
      continue;
    }
    // 已发布角色可复制到本轮证据根目录。保留原发布清单，重验复制品的 ELF 与发布记录。
    const publication = join(nativeRoot, basename(manifest.directory));
    const executable = join(publication, 'publish', name);
    const bytes = await readFile(executable);
    if (manifest.schemaVersion !== 2 || manifest.runtimeIdentifier !== 'linux-x64' || manifest.host !== role.toLowerCase()
      || !/^[a-f0-9]{40}$/.test(manifest.head) || join(manifest.directory, 'publish', name) !== resolve(manifest.executable)
      || !['managedInputsVerified', 'nativeInputsUnchanged', 'managedArtifactsUnchanged', 'headUnchanged', 'toolingInputsUnchanged'].every(key => manifest[key] === true)
      || !Array.isArray(manifest.sourceChangesDuringNative)
      || manifest.sourceChangesDuringNative.some(file => file.includes('Full.NET.Modules.Workflow'))
      || bytes.subarray(0, 6).toString('hex') !== '7f454c460201'
      || bytes.readUInt16LE(18) !== 62 || bytes.length !== manifest.bytes
      || createHash('sha256').update(bytes).digest('hex') !== manifest.sha256) {
      throw Error(`${name} 的 linux-x64 Native AOT 产物或发布摘要无效`);
    }
    native[role] = { executable, sha256: manifest.sha256, head: manifest.head };
    // 两个角色可能在不同提交点发布。比较双方共用的业务和投递源码，并保留各自发布基线。
    const attempts = (await readdir(publication, { withFileTypes: true }))
      .filter(entry => entry.isDirectory() && entry.name.startsWith('attempt-'));
    const matching = [];
    for (const attempt of attempts) {
      const candidate = join(publication, attempt.name, 'manifest.json');
      const published = await readFile(candidate, 'utf8').catch(error => {
        if (error.code !== 'ENOENT') throw error;
        return null;
      });
      if (published && JSON.stringify(JSON.parse(published)) === JSON.stringify(manifest)) matching.push(dirname(candidate));
    }
    if (matching.length !== 1) throw Error(`${name} 的冻结发布记录缺失或重复`);
    const sourceInput = join(matching[0], 'source-input.json');
    workflowInputs.push((await readJson(sourceInput)).filter(workflowInput));
    artifacts.push(manifestPath, sourceInput);
    nativeDirectories.push(dirname(executable));
  }
  if (!priorNativeEvidence) {
    const worker = new Map(workflowInputs[1].map(entry => [entry.file, entry.sha256]));
    const shared = workflowInputs[0].filter(entry => worker.has(entry.file));
    const moduleFiles = entries => entries.map(entry => entry.file)
      .filter(file => file.startsWith('src/Modules/Full.NET.Modules.Workflow/')).sort();
    const apiWorkflow = moduleFiles(workflowInputs[0]);
    if (!apiWorkflow.length || JSON.stringify(apiWorkflow) !== JSON.stringify(moduleFiles(workflowInputs[1]))
      || shared.some(entry => entry.sha256 !== worker.get(entry.file))) {
      throw Error('Native AOT API 和 Worker 的共有 Workflow/投递源码输入不一致');
    }
  }
} else artifacts.push(...binaries.slice(1), ...workflowBinaries);
async function verifyPriorNativePair() {
  const directory = priorNativeEvidence;
  const files = await readdir(directory);
  const proofNames = files.filter(file => /^fn-cdc-[a-f0-9]{9}\.json$/.test(file));
  if (proofNames.length !== 1) throw Error('缺少唯一的既有 kind 验收记录');
  const records = [proofNames[0], 'kind.trx', 'inputs.json', 'native-pods.jsonl'].map(file => join(directory, file));
  const proof = await readJson(records[0]);
  const result = summarizeTrxOutcomes(await readFile(records[1], 'utf8'));
  const prior = new Map((await readJson(records[2])).map(entry => [resolve(entry.file), entry.sha256]));
  const pods = (await readFile(records[3], 'utf8')).trim().split(/\r?\n/u).map(line => JSON.parse(line));
  if (proof.provider !== provider || !proof.passed || !proof.clean || proof.windows !== 4
    || result.total !== 1 || result.outcomes.Passed !== 1
    || !['Api', 'Worker'].every(role => proof[role]?.runtime === 'NativeAot'
      && proof[role].artifactSha256 === native[role].sha256
      && pods.some(pod => pod.role === role && pod.sha256 === native[role].sha256))) {
    throw Error('既有四流验收证据未证明本轮同库的 Native AOT 宿主对');
  }
  const priorFiles = new Map([...prior].filter(([file]) => file.startsWith(nativeRoot + (process.platform === 'win32' ? '\\' : '/'))));
  const currentFiles = artifacts.slice(1).concat((await Promise.all(nativeDirectories.map(getFiles))).flat());
  if (priorFiles.size !== currentFiles.length) throw Error('既有 Native AOT 文件清单与本轮不一致');
  for (const file of currentFiles) {
    if (priorFiles.get(resolve(file)) !== createHash('sha256').update(await readFile(file)).digest('hex')) {
      throw Error('既有 Native AOT 验收后文件发生变化：' + file);
    }
  }
  return records;
}
const priorRecords = priorNativeEvidence ? await verifyPriorNativePair() : [];
const deploymentPaths = ['eng/deploy/Render-FullNetCdcWindow.mjs', 'deploy/messaging/cdc-cutover-pod.tpl'];
async function freezeDeployment() {
  const directory = join(output, scenario === 'workflow-four-worker-replacement' ? 'worker-replacement-deployment' : 'broker-failover-deployment');
  const manifestPath = join(directory, 'snapshot.json');
  const identifySources = async () => {
    const chartFiles = (await getFiles(join(root, 'deploy', 'helm', 'fullnet'))).map(file => relative(root, file));
    return Promise.all([...deploymentPaths, ...chartFiles].map(async file => ({
      file, sha256: createHash('sha256').update(await readFile(join(root, file))).digest('hex'),
    })));
  };
  // 两库共享同一份小型部署快照。采集时源文件变化即失败，执行只读取已记录且复核过的副本。
  try {
    await mkdir(directory);
    const source = await identifySources();
    for (const item of source) {
      const target = join(directory, item.file);
      const bytes = await readFile(join(root, item.file));
      if (createHash('sha256').update(bytes).digest('hex') !== item.sha256) throw Error('采集期间部署输入变化：' + item.file);
      await mkdir(dirname(target), { recursive: true });
      await writeFile(target, bytes);
    }
    if (JSON.stringify(source) !== JSON.stringify(await identifySources())) throw Error('采集期间部署文件清单变化');
    await writeFile(manifestPath, JSON.stringify({ source, head: execFileSync('git', ['rev-parse', 'HEAD'], { cwd: root, encoding: 'utf8' }).trim() }, null, 2));
  } catch (error) {
    if (error.code !== 'EEXIST') throw error;
  }
  const { source } = await readJson(manifestPath);
  const files = (await getFiles(directory)).filter(file => file !== manifestPath);
  const expected = new Map(source.map(item => [resolve(directory, item.file), item.sha256]));
  if (files.length !== expected.size) throw Error('部署快照文件数量不匹配');
  for (const file of files)
    if (createHash('sha256').update(await readFile(file)).digest('hex') !== expected.get(file)) throw Error('部署快照发生变化：' + file);
  return { directory, files: [manifestPath, ...files] };
}
await mkdir(output, { recursive: true });
const deployment = failover ? await freezeDeployment() : null;
const inputs = [...artifacts, ...priorRecords, ...[
  'scripts/testing/run-messaging-kind.mjs', 'tests/Full.NET.IntegrationTests/Workflow/WorkflowCollaborationRequestApiTests.Kafka.cs',
  'tests/Shared/Testing/MessagingKindCutover.cs', 'tests/Shared/Testing/MessagingKindWorkflow.cs', 'scripts/testing/messaging-kind-window.ps1',
].map(file => join(root, file)), ...(deployment?.files ?? deploymentPaths.map(file => join(root, file)))];
const identify = async () => {
  const files = inputs.concat((await Promise.all(nativeDirectories.map(getFiles))).flat());
  return Promise.all(files.map(async file => ({ file, sha256: createHash('sha256').update(await readFile(file)).digest('hex') })));
};
const before = await identify();
const evidence = await mkdtemp(join(output, 'kind-'));
console.log(evidence);
await withTestRun({ cwd: build, heavy: true, timeoutMs: 90 * 60_000 }, async () => {
  const checkInputs = async () => {
    if (JSON.stringify(await identify()) !== JSON.stringify(before)) throw Error('验收输入变化');
  };
  await checkInputs();
  await writeFile(join(evidence, 'inputs.json'), JSON.stringify(before, null, 2));
  const env = { ...testRunEnvironment(), DOCKER_HOST: 'npipe://./pipe/dockerDesktopLinuxEngine',
    FULLNET_KIND_SCENARIO: scenario, FULLNET_TEST_REPOSITORY_ROOT: root, FULLNET_MESSAGING_BUILD_ROOT: build, FULLNET_MESSAGING_EVIDENCE_DIR: evidence,
    FULLNET_KIND_NATIVE_HOSTS: nativeRoot ? JSON.stringify(native) : '',
    FULLNET_KIND_DEPLOYMENT_ROOT: deployment?.directory ?? '',
    FULLNET_TESTCONTAINERS_REUSE: '0', FULLNET_API_SCHEMA_TEMPLATE: '0' };
  const trx = join(evidence, 'kind.trx');
  const code = await new Promise((done, reject) => {
    const child = spawn('dotnet', [binaries[0], '--no-ansi', '--progress', 'off',
      '--filter', `FullyQualifiedName=Full.NET.IntegrationTests.Messaging.MessagingMultiProcessRecoveryTests.${provider}_kind_window_delivers_and_rolls_back`,
      '--minimum-expected-tests', '1', '--timeout', scenario.endsWith('-soak') ? '65m' : '30m', '--report-trx', '--report-trx-filename', trx],
    { cwd: root, env, stdio: 'inherit', windowsHide: true });
    child.on('error', reject);
    child.on('close', done);
  });
  await checkInputs();
  if (code !== 0) throw Error('kind 验收退出码 ' + code);
  const report = summarizeTrxOutcomes(await readFile(trx, 'utf8'));
  if (report.total !== 1 || report.outcomes.Passed !== 1) throw Error('未取得唯一通过的 TRX 记录');
  console.log('kind CDC 1/1');
});
