import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { globSync, readFileSync, readdirSync, realpathSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import { testRunEnvironment, withTestRun } from './test-run-context.mjs';

const matrixFile = 'eng/testing/security-controls.json';
const reader = 'eng/testing/Measure-CapabilityEvidence.ps1';
const hash = bytes => createHash('sha256').update(bytes).digest('hex');

// 只选择登记方法。执行器不得用测试项目、目录或类名的部分匹配扩大范围。
export function selectControls(matrix, scope) {
  if (!['unit', 'controls'].includes(scope)) throw new Error('范围必须为 unit 或 controls。');
  const groups = new Map();
  for (const row of matrix.controls) {
    const name = row.testFile.slice(6, -3).replaceAll('/', '.') + '.' + row.method;
    const project = row.testFile.split('/')[1];
    if (!/^Full\.NET\.(Unit|Architecture|Integration)Tests$/.test(project) ||
        !/^tests\/[\w./]+\.cs$/.test(row.testFile) || !/^\w+$/.test(row.method)) throw new Error('控制项的测试标识无效。');
    if (scope === 'unit' && project !== 'Full.NET.UnitTests') continue;
    const group = groups.get(project) ?? { project, cases: [], minimum: 0, inputs: [] };
    group.cases.push('FullyQualifiedName=' + name);
    group.minimum += row.minimum * row.providers.length;
    group.inputs.push(row.testFile, row.implementation);
    groups.set(project, group);
  }
  if (!groups.size) throw new Error('没有选中控制项。');
  return [...groups.values()];
}

// 摘要绑定选定的测试程序集、同目录依赖、控制目录和直接源码。它不是发布镜像或原生产物摘要。
export function fingerprint(output, groups) {
  const files = new Set([matrixFile, reader, 'scripts/testing/run-capability-controls.mjs']);
  const records = [];
  for (const { project, inputs } of groups) {
    for (const path of inputs) files.add(path);
    // 依赖方向测试读取全部基础项目。每次核对都重新枚举，以捕获验收过程中增删的项目。
    if (project === 'Full.NET.ArchitectureTests') {
      files.add('tests/Full.NET.ArchitectureTests/ArchitectureRepositoryRoot.cs');
      for (const path of globSync('src/BuildingBlocks/**/*.csproj')) files.add(path.replaceAll('\\', '/'));
    }
    const folder = join(output, 'bin', project, 'release');
    const names = readdirSync(folder).filter(name => /\.(dll|deps\.json|runtimeconfig\.json)$/i.test(name)).sort();
    if (!names.includes(project + '.dll')) throw new Error('缺少候选程序集 ' + project);
    for (const name of names) records.push([project + '/' + name, hash(readFileSync(join(folder, name)))]);
  }
  for (const path of [...files].sort()) records.push([path, hash(readFileSync(path))]);
  return hash(JSON.stringify(records));
}

async function main([scope, folder, expected, ...extra]) {
  if (!folder || extra.length || !(expected === '--fingerprint' || /^[0-9a-f]{64}$/.test(expected)))
    throw new Error('用法：node scripts/testing/run-capability-controls.mjs unit|controls 隔离输出目录 --fingerprint|候选摘要');
  const output = realpathSync(folder);
  const marker = JSON.parse(readFileSync(join(output, '.fullnet-build-output.json'), 'utf8'));
  const key = value => process.platform === 'win32' ? value.toLowerCase() : value;
  if (marker.schemaVersion !== 1 || marker.source !== key(realpathSync('.')) ||
      marker.output !== key(output) || marker.layout !== 'dotnet-artifacts') throw new Error('构建输出不属于当前工作区。');
  const matrix = JSON.parse(readFileSync(matrixFile, 'utf8'));
  const groups = selectControls(matrix, scope);
  if (expected === '--fingerprint') return console.log(fingerprint(output, groups));
  await withTestRun({ cwd: output, heavy: scope === 'controls', buildBudget: { cpu: 2, memoryGiB: 3 } }, async () => {
    const verify = () => {
      if (JSON.stringify(JSON.parse(readFileSync(matrixFile, 'utf8'))) !== JSON.stringify(matrix))
        throw new Error('控制目录已更改。');
      if (fingerprint(output, groups) !== expected) throw new Error('验收输入已改变。');
    };
    verify();
    const env = { ...testRunEnvironment(), FULLNET_TEST_REPOSITORY_ROOT: process.cwd() };
    const reports = [];
    for (const { project, cases, minimum } of groups) {
      const dll = join(output, 'bin', project, 'release', project + '.dll');
      const file = project.replaceAll('.', '-') + '.trx';
      const result = spawnSync('dotnet', [dll, '--no-ansi', '--progress', 'off', '--timeout', '15m',
        '--filter', cases.join('|'), '--minimum-expected-tests', String(minimum), '--results-directory', env.TEMP,
        '--report-trx', '--report-trx-filename', file], { env, windowsHide: true, stdio: 'inherit' });
      if (result.error || result.status !== 0) throw result.error ?? new Error(project + ' 测试失败。');
      reports.push({ file, sha256: hash(readFileSync(join(env.TEMP, file))) });
    }
    verify();
    const receipt = join(env.TEMP, 'controls.json');
    writeFileSync(receipt, JSON.stringify({ schemaVersion: 1, candidateSha256: expected, runtime: 'Jit',
      client: 'DotNetTests', reports }), { flag: 'wx' });
    const measurement = spawnSync('pwsh', ['-NoProfile', '-NonInteractive', '-File', reader,
      '-CandidateSha256', expected, '-Receipt', receipt, ...(scope === 'controls' ? ['-RequireAll'] : [])],
      { encoding: 'utf8', env, windowsHide: true });
    if (measurement.error || measurement.status !== 0) throw measurement.error ?? new Error(measurement.stderr || measurement.stdout);
    const report = JSON.parse(measurement.stdout);
    console.log(JSON.stringify(report));
    const selected = new Set(matrix.controls.filter(item => groups.some(group => group.inputs.includes(item.testFile))).map(item => item.id));
    if (!report.runSucceeded || matrix.controls.some(item => selected.has(item.id) &&
        item.providers.some(provider => !report.results.some(row => row.control === item.id &&
          row.provider === provider && row.status === 'Passed'))))
      throw new Error('所选控制项包含未通过、未执行或不完整结果。');
  });
}

if (process.argv[1] && pathToFileURL(resolve(process.argv[1])).href === import.meta.url)
  await main(process.argv.slice(2));
