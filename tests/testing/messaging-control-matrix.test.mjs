import assert from 'node:assert/strict';
import test from 'node:test';
import { loadTestMatrix } from '../../scripts/testing/run-dotnet-test-suite.mjs';
import { jitDualWorkerMatrixIdentity, processRecoveryMatrixIdentity, resolveAlertShard } from '../../scripts/testing/run-messaging-reliability.mjs';

test('消息控制面单元选择锁定直接边界与最低发现数', () => {
  const selection = loadTestMatrix().dotnetSuites.unit.selections['messaging-control'];
  assert.equal(selection.minimum, 70);
  for (const name of ['KafkaDeliveryControlTests', 'KafkaCutoverShadowProbeTests', 'CdcDeliveryPositionTests', 'KafkaConnectAdminClientTests', 'KafkaConsumerLagObserverTests'])
    assert.ok(selection.filter.includes(`FullyQualifiedName~${name}`));
});

test('291/292 双库恢复映射与重型分片保持一致', () => {
  const integration = loadTestMatrix().integration;
  for (const number of ['291', '292']) {
    assert.match(integration.migrationSelections[number].filter, /MessagingDeliveryControlTests\.MySql_/);
    assert.match(integration.migrationSelections[number].filter, /MessagingDeliveryControlTests\.SqlServer_/);
  }
  assert.ok(integration.shards['messaging-heavy'].filter.includes('FullyQualifiedName~MessagingDeliveryControlTests'));
  assert.ok(integration.shards.infrastructure.filter.includes('FullyQualifiedName!~MessagingDeliveryControlTests'));
  assert.equal(integration.shards['messaging-control'].minimumPassedOnTestcontainers, 2);
});

test('真实受控影子 CDC 独立选择且只归属消息重型分片', () => {
  const shards = loadTestMatrix().integration.shards;
  const name = 'MessagingShadowCaptureDebeziumTests';
  assert.equal(shards['messaging-real-cdc'].filter, `FullyQualifiedName~${name}`);
  assert.equal(shards['messaging-real-cdc'].minimum, 3);
  assert.equal(shards['messaging-real-cdc'].minimumPassedOnTestcontainers, 3);
  assert.ok(shards['messaging-heavy'].filter.includes(`FullyQualifiedName~${name}`));
  assert.ok(shards.infrastructure.filter.includes(`FullyQualifiedName!~${name}`));
});

test('完整真实切流回退与配置/屏障回归有独立聚焦选择', () => {
  const matrix = loadTestMatrix();
  const unit = matrix.dotnetSuites.unit.selections['messaging-real-control-contracts'];
  assert.equal(unit.minimum, 10);
  assert.match(unit.filter, /KafkaConnectorDeploymentContractTests/);
  assert.match(unit.filter, /MessagingProducerFenceHttpTests/);
  const shards = matrix.integration.shards;
  const name = 'MessagingCutoverRollbackDebeziumTests';
  assert.equal(shards['messaging-cutover-rollback-real'].filter, `FullyQualifiedName~${name}`);
  assert.equal(shards['messaging-cutover-rollback-real'].minimumPassedOnTestcontainers, 2);
  assert.ok(shards['messaging-heavy'].filter.includes(`FullyQualifiedName~${name}`));
  assert.ok(shards.infrastructure.filter.includes(`FullyQualifiedName!~${name}`));
});

test('双 Worker 半小时入口保留相同双库用例和独立总时限', () => {
  const shards = loadTestMatrix().integration.shards;
  const smoke = shards['messaging-dual-worker-smoke'];
  const bounded = shards['messaging-dual-worker-soak-30m'];
  assert.equal(bounded.filter, smoke.filter);
  assert.equal(bounded.minimumPassedOnTestcontainers, 2);
  assert.ok(Number.parseInt(bounded.timeout, 10) > 60);
  assert.ok(Number.parseInt(bounded.timeout, 10) < Number.parseInt(shards['messaging-dual-worker-soak'].timeout, 10));
});

test('JIT 双 Worker 只接受原预检和长稳分片输入', () => {
  const matrix = loadTestMatrix();
  const original = jitDualWorkerMatrixIdentity(matrix);
  matrix.integration.shards['messaging-three-broker-recovery'].timeout = '15m';
  assert.equal(jitDualWorkerMatrixIdentity(matrix), original);
  matrix.integration.shards['messaging-dual-worker-smoke'].filter = 'different-filter';
  assert.notEqual(jitDualWorkerMatrixIdentity(matrix), original);
});

test('双库故障恢复冻结实际分片，缺失或修改门槛均不能沿用原指纹', () => {
  const matrix = structuredClone(loadTestMatrix());
  const shards = matrix.integration.shards;
  const original = processRecoveryMatrixIdentity(matrix);
  const recovery = shards['messaging-process-recovery'];
  assert.equal(recovery.minimum, 2);
  assert.equal(recovery.minimumPassedOnTestcontainers, 2);
  assert.match(recovery.filter, /MessagingMultiProcessRecoveryTests.*recover_durable_operations/);
  shards['messaging-dual-worker-smoke'].timeout = '1m';
  assert.equal(processRecoveryMatrixIdentity(matrix), original);
  for (const change of [{ filter: 'other' }, { minimum: 1 }, { minimumPassedOnTestcontainers: 1 }, { timeout: '1m' }]) {
    shards['messaging-process-recovery'] = { ...recovery, ...change };
    assert.notEqual(processRecoveryMatrixIdentity(matrix), original);
  }
  delete shards['messaging-process-recovery'];
  assert.throws(() => processRecoveryMatrixIdentity(matrix), /messaging-process-recovery/);
});

test('真实告警只冻结所选分片，缺少过滤条件不得运行', () => {
  const matrix = structuredClone(loadTestMatrix());
  const shards = matrix.integration.shards;
  const live = resolveAlertShard(matrix, 'alerts');
  const time = resolveAlertShard(matrix, 'component-time-alerts');
  assert.deepEqual(resolveAlertShard(matrix, 'component-alerts'), live);
  assert.equal(live.name, 'messaging-live-alerts');
  assert.equal(time.name, 'messaging-time-alerts');
  assert.equal(resolveAlertShard(matrix, 'process'), null);
  assert.match(live.shard.filter, /MessagingCdcAlertLoopTests/);
  assert.match(time.shard.filter, /KafkaRetentionTimeObservationTests\.Real_time_ratio_fires_original_ten_minute_alert/);
  shards[time.name].timeout = '1m';
  assert.equal(resolveAlertShard(matrix, 'alerts').sha256, live.sha256);
  assert.notEqual(resolveAlertShard(matrix, 'component-time-alerts').sha256, time.sha256);
  delete shards[live.name].filter;
  assert.throws(() => resolveAlertShard(matrix, 'alerts'), /messaging-live-alerts/);
});

test('回退保护和 Connector 停运告警独立选择双库，仅归入消息重型分片', () => {
  const matrix = loadTestMatrix();
  const { name, shard } = resolveAlertShard(matrix, 'control-alerts');
  assert.equal(name, 'messaging-control-alerts');
  assert.equal(shard.filter, 'FullyQualifiedName~MessagingCdcControlAlertLoopTests');
  assert.equal(shard.minimum, 2);
  assert.equal(shard.minimumPassedOnTestcontainers, 2);
  const shards = matrix.integration.shards;
  assert.ok(shards['messaging-heavy'].filter.split('|').includes(shard.filter));
  assert.ok(shards.infrastructure.filter.split('&').includes('FullyQualifiedName!~MessagingCdcControlAlertLoopTests'));
  assert.ok(!shards['messaging-source-window-alerts'].filter.includes('MessagingCdcControlAlertLoopTests'));
});
