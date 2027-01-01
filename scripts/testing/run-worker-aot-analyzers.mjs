import { spawnSync } from 'node:child_process';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { testRunEnvironment, withTestRun } from './test-run-context.mjs';

const repositoryRoot = path.resolve(
  path.dirname(fileURLToPath(import.meta.url)),
  '../..'
);

const workerProject = path.join(
  repositoryRoot,
  'src',
  'Hosts',
  'Full.NET.Host.Worker',
  'Full.NET.Host.Worker.csproj'
);

function run(command, args) {
  const result = spawnSync(command, args, {
    cwd: repositoryRoot,
    env: testRunEnvironment(),
    encoding: 'utf8',
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  if (result.stdout) {
    process.stdout.write(result.stdout);
  }
  if (result.stderr) {
    process.stderr.write(result.stderr);
  }
  return result.status ?? 1;
}

/** 同一个构建名额覆盖 AOT 分析和 JIT 恢复，防止其他验证读到中间产物。 */
export async function runWorkerAotAnalyzers({ lockRoot, resourceProbe, onWait, runCommand = run } = {}) {
  return withTestRun({ cwd: repositoryRoot, lockRoot, resourceProbe, onWait }, () => {
    const buildStatus = runCommand('dotnet', [
      'build',
      workerProject,
      '--configuration',
      'Release',
      '--nologo',
      '-p:FullNetAotAnalysis=true',
      '-clp:ErrorsOnly',
    ]);

    // restore 不会替换条件编译产物，分析失败后也要重新构建默认 JIT 产物。
    const restoreStatus = runCommand('dotnet', ['restore', workerProject, '--nologo']);
    const rebuildStatus = restoreStatus === 0
      ? runCommand('dotnet', [
          'build',
          workerProject,
          '--configuration',
          'Release',
          '--no-restore',
          '--nologo',
          '-t:Rebuild',
          '-clp:ErrorsOnly',
        ])
      : restoreStatus;
    const exitCode = buildStatus !== 0 ? buildStatus : rebuildStatus;
    if (exitCode !== 0) {
      throw Object.assign(new Error(`Worker AOT 分析或 JIT 恢复退出：${exitCode}。`), { exitCode });
    }
  });
}

if (import.meta.main) {
  try {
    await runWorkerAotAnalyzers();
  } catch (error) {
    process.stderr.write(`${error.message}\n`);
    process.exitCode = error.exitCode ?? 1;
  }
}
