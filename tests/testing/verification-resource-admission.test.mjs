import assert from 'node:assert/strict';
import { EventEmitter } from 'node:events';
import { existsSync } from 'node:fs';
import { mkdtemp, readdir, rm } from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import test from 'node:test';
import { runFocusedIntegration, runIntegrationShard } from '../../scripts/testing/run-integration-shard.mjs';
import { runWorkerAotAnalyzers } from '../../scripts/testing/run-worker-aot-analyzers.mjs';
import { testRunEnvironment, withTestRun } from '../../scripts/testing/test-run-context.mjs';

test('分片、定向程序集和 Worker 分析器等待同机重型验收', { timeout: 10_000 }, async t => {
  const root = await mkdtemp(path.join(os.tmpdir(), 'fullnet-verification-admission-'));
  const lockRoot = path.join(root, 'locks');
  const admitted = Promise.withResolvers();
  const release = Promise.withResolvers();
  t.after(async () => {
    release.resolve();
    await rm(root, { recursive: true, force: true });
  });
  const measurement = withTestRun({ cwd: path.join(root, 'measurement'), heavy: true, lockRoot }, async () => {
    admitted.resolve();
    await release.promise;
  });
  await admitted.promise;

  const shardWait = Promise.withResolvers();
  const focusedWait = Promise.withResolvers();
  const workerWait = Promise.withResolvers();
  const firstChild = Promise.withResolvers();
  const workerCommands = [];
  let shardHeldUntilClose;
  const shard = runIntegrationShard('smoke', {
    cwd: path.join(root, 'integration'),
    lockRoot,
    onWait: file => { if (path.basename(file) === 'heavy.lock') shardWait.resolve(); },
    spawnDotnet: (command, args, { env }) => {
      firstChild.resolve('started');
      assert.equal(command, 'dotnet');
      assert.ok(args[0].endsWith('Full.NET.IntegrationTests.dll'));
      assert.equal(env.TEMP, env.TMP);
      assert.ok(existsSync(path.join(lockRoot, 'heavy.lock')));
      const child = new EventEmitter();
      setImmediate(() => {
        child.emit('exit', 0, null);
        setImmediate(() => {
          shardHeldUntilClose = existsSync(path.join(lockRoot, 'heavy.lock'));
          child.emit('close', 0, null);
        });
      });
      return child;
    }
  });
  const focusedCwd = path.join(root, 'focused');
  const focusedAssembly = path.join('isolated output', 'Full.NET.IntegrationTests.dll');
  const selected = ['--filter', '(FullyQualifiedName~ProviderTests&Name~MySql)', '--minimum-expected-tests', '1'];
  const focused = runFocusedIntegration([focusedAssembly, ...selected], {
    cwd: focusedCwd,
    lockRoot,
    onWait: file => { if (path.basename(file) === 'heavy.lock') focusedWait.resolve(); },
    spawnDotnet: (command, args, { cwd }) => {
      firstChild.resolve('started');
      assert.equal(command, 'dotnet');
      assert.equal(cwd, focusedCwd);
      assert.deepEqual(args, [path.resolve(focusedCwd, focusedAssembly), ...selected]);
      assert.ok(existsSync(path.join(lockRoot, 'heavy.lock')));
      const child = new EventEmitter();
      setImmediate(() => child.emit('close', 9, null));
      return child;
    }
  });
  const analyzer = runWorkerAotAnalyzers({
    lockRoot,
    onWait: file => { if (path.basename(file) === 'heavy.lock') workerWait.resolve(); },
    resourceProbe: async () => ({ cpuCount: 8, freePhysicalGiB: 24, freeCommitGiB: 24 }),
    runCommand: (command, args) => {
      firstChild.resolve('started');
      assert.equal(command, 'dotnet');
      assert.equal(testRunEnvironment().UseSharedCompilation, 'false');
      workerCommands.push(args);
      return workerCommands.length === 1 ? 17 : 0;
    }
  });
  const completed = Promise.allSettled([shard, focused, analyzer]);
  let state;
  try {
    state = await Promise.race([
      Promise.all([shardWait.promise, focusedWait.promise, workerWait.promise]).then(() => 'queued'),
      firstChild.promise,
    ]);
  } finally {
    release.resolve();
    await measurement;
  }

  const [shardResult, focusedResult, workerResult] = await completed;
  assert.equal(state, 'queued');
  assert.equal(shardResult.status, 'fulfilled');
  assert.equal(shardHeldUntilClose, true);
  assert.equal(focusedResult.status, 'rejected');
  assert.equal(focusedResult.reason.exitCode, 9);
  assert.equal(workerResult.status, 'rejected');
  assert.equal(workerResult.reason.exitCode, 17);
  assert.deepEqual(workerCommands.map(args => args[0]), ['build', 'restore', 'build']);
  assert.ok(workerCommands[0].includes('-p:FullNetAotAnalysis=true'));
  assert.ok(workerCommands[2].includes('-t:Rebuild'));
  assert.deepEqual(await readdir(lockRoot), []);
});

test('定向入口拒绝错误程序集和缺失筛选条件', async () => {
  const options = { spawnDotnet: () => assert.fail('无效参数不能启动 dotnet') };
  for (const args of [
    [],
    ['Full.NET.UnitTests.dll', '--filter', 'ProviderTests'],
    ['Full.NET.IntegrationTests.dll', '--filter', ' '],
    ['Full.NET.IntegrationTests.dll', '--filter', '--report-trx'],
    ['Full.NET.IntegrationTests.dll', '--report-trx']
  ]) {
    await assert.rejects(runFocusedIntegration(args, options), /用法/);
  }
});
