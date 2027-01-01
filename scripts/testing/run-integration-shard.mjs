import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { existsSync, readFileSync } from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

import { loadTestMatrix } from './run-dotnet-test-suite.mjs';
import { renderSummary, summarizeTrxOutcomes } from './summarize-trx-outcomes.mjs';
import { prepareMessagingShardHosts } from './messaging-shard-hosts.mjs';
import { testRunEnvironment, withTestRun } from './test-run-context.mjs';

const matrix = loadTestMatrix();
const assembly = matrix.integration.assembly;
const configuredShards = matrix.integration.shards;
export const shards = Object.fromEntries(Object.entries(configuredShards).map(([name, shard]) => {
  if (!shard.filterFrom) return [name, shard];
  const base = configuredShards[shard.filterFrom];
  if (!base?.filter || base.filterFrom || !shard.filter) {
    throw new Error(`Integration 分片“${name}”必须引用带有独立筛选条件的分片。`);
  }
  return [name, { ...shard, filter: `(${base.filter})&(${shard.filter})` }];
}));

export function argumentsFor(shardName) {
  const shard = shards[shardName];
  if (!shard) {
    throw new Error(
      `未知 Integration 分片“${shardName}”；可选值：${Object.keys(shards).join(', ')}`
    );
  }

  const args = [assembly, '--no-ansi', '--progress', 'off'];
  if (shard.filter) {
    args.push('--filter', shard.filter);
  }
  const minimumExpectedTests = shard.minimumPassedOnTestcontainers ?? shard.minimum;
  args.push(
    '--minimum-expected-tests',
    String(minimumExpectedTests),
    '--timeout',
    shard.timeout,
    '--report-trx',
    '--report-trx-filename',
    `Full.NET.IntegrationTests-${shardName}.trx`
  );
  return args;
}

function reportTrxOutcomes(shardName, cwd) {
  const trxFile = path.join(cwd, `Full.NET.IntegrationTests-${shardName}.trx`);
  if (!existsSync(trxFile)) {
    return;
  }

  const xml = readFileSync(trxFile, 'utf8');
  const report = summarizeTrxOutcomes(xml);
  process.stdout.write(`\n${renderSummary(report)}\n`);
  if (shardName.startsWith('messaging-') && report.outcomes.Inconclusive > 0) {
    process.stdout.write(
      '注意：' + shardName + ' 含 Inconclusive 项；SQL Server CDC 在 Testcontainers 上为已知环境债务，'
      + '不得当作双库验收 Pass。见 docs/verification/sqlserver-cdc-ci-debt.md\n'
    );
  }
}

/** 独立分片从冻结宿主到验证结束都占用同机重型资源。 */
export async function runIntegrationShard(shardName, options) {
  return runIntegration(argumentsFor(shardName), { ...options, shardName });
}

/** 复用调用方已构建的程序集和筛选条件，并与同机重型验收互斥。 */
export async function runFocusedIntegration([assemblyPath, ...testArgs], { cwd = process.cwd(), ...options } = {}) {
  const filterIndex = testArgs.indexOf('--filter');
  const filter = testArgs[filterIndex + 1];
  if (!assemblyPath || path.basename(assemblyPath) !== path.basename(assembly) ||
      filterIndex < 0 || !filter?.trim() || filter.startsWith('--')) {
    throw new Error('用法：node scripts/testing/run-integration-shard.mjs --assembly Full.NET.IntegrationTests.dll --filter <筛选条件> [测试参数]');
  }
  return runIntegration([path.resolve(cwd, assemblyPath), ...testArgs], { ...options, cwd });
}

async function runIntegration(args, { cwd = process.cwd(), lockRoot, onWait, spawnDotnet = spawn, shardName }) {
  return withTestRun({ cwd, heavy: true, lockRoot, onWait }, async () => {
    const env = testRunEnvironment();
    const hosts = (shardName === 'full' || shardName?.startsWith('messaging-')) ? await prepareMessagingShardHosts(cwd, env) : null;
    const child = spawnDotnet('dotnet', args, { cwd, stdio: 'inherit', shell: false, env: hosts?.env ?? env });
    const [code, signal] = await once(child, 'close').catch(error => {
      throw new Error(`无法启动 dotnet：${error.message}`, { cause: error });
    });
    await hosts?.verify();
    if (signal) {
      throw new Error(`Integration 验证被信号 ${signal} 终止。`);
    }
    if (code !== 0) {
      throw Object.assign(new Error(`Integration 验证退出：${code ?? 1}。`), { exitCode: code ?? 1 });
    }
    if (shardName) reportTrxOutcomes(shardName, cwd);
  });
}

if (
  process.argv[1]
  && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href
) {
  try {
    const [mode, ...args] = process.argv.slice(2);
    if (mode === '--assembly') await runFocusedIntegration(args);
    else await runIntegrationShard(mode ?? '');
  } catch (error) {
    process.stderr.write(`${error.message}\n`);
    process.exitCode = error.exitCode ?? 1;
  }
}
