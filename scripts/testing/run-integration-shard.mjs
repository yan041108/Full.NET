import { spawn } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

import { loadTestMatrix } from './run-dotnet-test-suite.mjs';
import { renderSummary, summarizeTrxOutcomes } from './summarize-trx-outcomes.mjs';
import { prepareMessagingShardHosts } from './messaging-shard-hosts.mjs';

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

function reportTrxOutcomes(shardName) {
  const trxFile = `Full.NET.IntegrationTests-${shardName}.trx`;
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

async function run(shardName) {
  const hosts = shardName === 'full' || shardName.startsWith('messaging-') ? await prepareMessagingShardHosts(process.cwd()) : null;
  const child = spawn('dotnet', argumentsFor(shardName), {
    cwd: process.cwd(),
    stdio: 'inherit',
    shell: false,
    env: hosts?.env ?? process.env
  });
  child.on('error', error => {
    process.stderr.write(`无法启动 dotnet：${error.message}\n`);
    process.exitCode = 1;
  });
  child.on('exit', async (code, signal) => {
    try { await hosts?.verify(); }
    catch (error) { process.stderr.write(`${error.message}\n`); process.exitCode = 1; return; }
    if (signal) {
      process.stderr.write(`Integration 分片被信号 ${signal} 终止。\n`);
      process.exitCode = 1;
      return;
    }
    if (code === 0) {
      try {
        reportTrxOutcomes(shardName);
      } catch (error) {
        process.stderr.write(`${error.message}\n`);
        process.exitCode = 1;
        return;
      }
    }
    process.exitCode = code ?? 1;
  });
}

if (
  process.argv[1]
  && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href
) {
  try {
    await run(process.argv[2] ?? '');
  } catch (error) {
    process.stderr.write(`${error.message}\n`);
    process.exitCode = 1;
  }
}
