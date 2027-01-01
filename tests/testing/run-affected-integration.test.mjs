import assert from 'node:assert/strict';
import { execFile } from 'node:child_process';
import { mkdtemp, mkdir, rm, writeFile } from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import test from 'node:test';
import { promisify } from 'node:util';

import {
  argumentsForFocused,
  classifyChangedPaths,
  combineFilterTargets,
  collectChangedPaths,
  createTaskSnapshot,
  estimateSelectionSeconds,
  parseArguments,
  targetsForPhase,
  verifyFocusedDiscovery
} from '../../scripts/testing/run-affected-integration.mjs';
import * as affectedIntegration
  from '../../scripts/testing/run-affected-integration.mjs';

const execFileAsync = promisify(execFile);

test('积分和签到登记独立模块与四库迁移，数据行按提供程序名称发现', () => {
  for (const [name, number, script, fixture] of [
    ['Points', '400', 'PointsFoundation', 'PointsLedgerTests'],
    ['Growth', '401', 'GrowthCheckin', 'CheckinFlowTests'],
    ['Growth', '402', 'GrowthDailyTasks', 'CheckinFlowTests'],
    ['Growth', '404', 'GrowthActivation', 'CheckinFlowTests'],
    ['Growth', '405', 'GrowthCampaigns', 'CheckinFlowTests'],
    ['Growth', '406', 'GrowthRecovery', 'CheckinFlowTests'],
    ['Growth', '407', 'GrowthLoginEntry', 'CheckinFlowTests'],
    ['Growth', '408', 'GrowthSettlement', 'CheckinFlowTests'],
    ['Growth', '409', 'GrowthActivationIdentity', 'CheckinFlowTests'],
    ['Growth', '410', 'GrowthMergeCases', 'CheckinFlowTests'],
    ['Growth', '411', 'GrowthLearning', 'CheckinFlowTests'],
    ['Points', '412', 'PointsDailyTasks', 'PointsLedgerTests'],
    ['Growth', '413', 'GrowthCampaignBudget', 'CheckinFlowTests'],
    ['Points', '414', 'PointsCampaignBudget', 'PointsLedgerTests'],
    ['Points', '422', 'PointsRecovery', 'PointsLedgerTests'],
    ['Points', '416', 'PointsRedemptions', 'PointsLedgerTests'],
    ['Growth', '415', 'GrowthEligibility', 'CheckinFlowTests'],
    ['Growth', '423', 'GrowthPromoters', 'CheckinFlowTests'],
    ['Growth', '424', 'GrowthReferralLinks', 'CheckinFlowTests'],
    ['Growth', '425', 'GrowthReferralAttribution', 'CheckinFlowTests'],
    ['Points', '426', 'PointsReferralBudgets', 'PointsLedgerTests'],
    ['Growth', '427', 'GrowthReferralCommitments', 'CheckinFlowTests'],
    ['Growth', '428', 'GrowthReferralChannels', 'CheckinFlowTests'],
    ['Growth', '429', 'GrowthReferralRetention', 'CheckinFlowTests'],
    ['Growth', '430', 'GrowthReferralObservations', 'CheckinFlowTests'],
    ['Points', '431', 'PointsReferralSettlements', 'PointsLedgerTests'],
    ['Growth', '432', 'GrowthReferralSettlementDispatch', 'CheckinFlowTests'],
    ['Points', '433', 'PointsReferralAppeals', 'PointsLedgerTests'],
    ['Growth', '434', 'GrowthReferralCases', 'CheckinFlowTests'],
    ['Growth', '437', 'GrowthReferralInstallments', 'ReferralInstallmentTests'],
    ['Points', '438', 'PointsReferralInstallments', 'PointsLedgerTests'],
    ['Mall', '418', 'MallRedemptions', 'MallFlowTests'],
    ['Mall', '419', 'MallReading', 'MallFlowTests'],
    ['Mall', '420', 'MallAppeals', 'MallFlowTests'],
    ['Mall', '421', 'MallRecovery', 'MallFlowTests']
  ]) {
    const selection = classifyChangedPaths([
      `src/Modules/Full.NET.Modules.${name}/Features/Endpoint.cs`,
      `tests/Full.NET.IntegrationTests/${name}/${fixture}.cs`,
      ...['MySql', 'SqlServer', 'PostgreSql', 'Oracle'].map(provider =>
        `src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/${provider}/${number}_${script}.sql`)
    ]);
    assert.equal(selection.targets.length, 4);
    assert.ok(selection.targets.every(t => t.kind === 'filter'));
    const inner = targetsForPhase(selection.targets, 'inner');
    assert.equal(inner.length, 4);
    for (const target of inner) {
      assert.ok(target.filter.includes('Full.NET.IntegrationTests.' + name + '.'));
      assert.ok(target.filter.endsWith('Name~' + (target.provider ?? 'MySql')));
      if (number === '438') {
        assert.ok(target.filter.includes('Full.NET.IntegrationTests.Growth.ReferralInstallmentTests'));
      }
    }
  }
  const signedFeed = classifyChangedPaths(['SqlServer', 'MySql', 'PostgreSql', 'Oracle'].map(provider =>
    `src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/${provider}/436_TenancyProductReferralFeed.sql`));
  assert.equal(signedFeed.targets.filter(target => target.name.startsWith('migration-436')
    && target.filter.includes('Full.NET.IntegrationTests.Growth.ReferralInstallmentTests')).length, 3);
});

test('交互登录列同时触发 Identity 和四库凭证查询验证', () => {
  const paths = ['MySql', 'SqlServer', 'PostgreSql', 'Oracle'].map(provider =>
    `src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/${provider}/403_IdentityInteractiveLogin.sql`);
  const inner = targetsForPhase(classifyChangedPaths(paths).targets, 'inner');
  assert.ok(inner.some(x => x.name === 'Identity'));
  const recovery = inner.filter(x => x.name.startsWith('migration-403'));
  assert.equal(recovery.length, 3);
  for (const target of recovery) {
    assert.ok(target.filter.includes('Full.NET.IntegrationTests.Growth.CheckinFlowTests'));
    assert.ok(target.filter.endsWith('Name~' + (target.provider ?? 'MySql')));
  }
});

test('外部 SDK 与包夹具必须走独立安装入口，不能回退无关 Smoke', () => {
  const selection=classifyChangedPaths(['packages/integration-sdk/src/http.ts','tests/integration-sdk/consumer.ts',
    'scripts/openapi/generate-integration-sdk.mjs','scripts/testing/run-integration-sdk-package.mjs',
    'tests/Full.NET.IntegrationTests/Api/IntegrationSdkPackageTests.cs','tests/Full.NET.IntegrationTests/Api/IntegrationSdkPackageTests.BusinessConsumer.cs','tests/integration-sdk/receiver.mjs']);
  assert.deepEqual(selection.targets,[{kind:'tooling',name:'sdk-package'}]);
  assert.deepEqual(targetsForPhase(selection.targets,'inner'),selection.targets);
  assert.ok(selection.reasons.every(reason=>reason.startsWith('SDK 独立安装验收')));
  assert.deepEqual(classifyChangedPaths(['packages/integration-sdk/README.md','packages/integration-sdk/LICENSE']).targets,[]);
});

test('性能修复夹具必须同时覆盖两种数据库提供程序', () => {
  assert.deepEqual(classifyChangedPaths(['tests/Full.NET.IntegrationTests/Api/PerformanceApiTests.cs',
    'tests/Full.NET.IntegrationTests/Api/PerformanceFollowupAssertions.cs']).targets, [{
    kind: 'filter', name: 'performance-remediation',
    filter: 'FullyQualifiedName~PerformanceApiSqlServerTests|FullyQualifiedName~PerformanceApiMySqlTests'
  }]);
});

test('Data 目录使用完整命名空间，不能因 metadata 名称误选 Native AOT 或迁移测试', () => {
  const target = classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Data/OwnedTestDatabasesTests.cs'
  ]).targets.find(item => item.name === 'Data');
  assert.equal(target.filter, 'FullyQualifiedName~Full.NET.IntegrationTests.Data.');
});

test('数据库生命周期与 schema 共享夹具必须覆盖双库 Smoke 和完整迁移消费者', () => {
  for (const file of ['SharedDatabaseFixture.cs', 'OwnedTestDatabases.cs', 'ApiSchemaTemplate.cs']) {
    const targets = targetsForPhase(classifyChangedPaths([
      `tests/Full.NET.IntegrationTests/${file}`
    ]).targets, 'slice');
    assert.ok(targets.some(target => target.name === 'smoke'), file);
    assert.ok(targets.some(target => target.name === 'migrations'), file);
  }
});

test('受影响集成入口支持构建复用与校验式 no-build，互斥选项失败关闭', () => {
  assert.equal(parseArguments(['--base', 'HEAD', '--reuse-build']).reuseBuild, true);
  assert.equal(parseArguments(['--base', 'HEAD', '--no-build']).noBuild, true);
  assert.throws(() => parseArguments(['--base', 'HEAD', '--reuse-build', '--no-build']), /不能/);
});

test('挑战投递迁移 243 成对进入完整双库恢复目标并保留 Identity 验收', () => {
  for (const filePath of [
    'src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/SqlServer/363_IdentityChallengeDeliveryJournal.sql',
    'src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/MySql/363_IdentityChallengeDeliveryJournal.sql',
    'tests/Full.NET.IntegrationTests/Migrations/Migration243ChallengeDeliveryRecoveryTests.cs'
  ]) {
    const selection = classifyChangedPaths([filePath]);
    const target = selection.targets.find(item => item.name === 'migration-243');
    assert.ok(target, '新增迁移必须登记双库恢复目标，不能静默遗漏或手工缩小过滤器。');
    assert.match(target.filter, /Migration243ChallengeDeliveryRecoveryTests.SqlServer_/u);
    assert.match(target.filter, /Migration243ChallengeDeliveryRecoveryTests.MySql_/u);
    assert.ok(!selection.targets.some(item => item.kind === 'shard' && item.name === 'migrations'));
  }
  const bundled = classifyChangedPaths([
    'src/Modules/Full.NET.Modules.Identity/Persistence/AccountChallengeSql.cs',
    'src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/MySql/363_IdentityChallengeDeliveryJournal.sql'
  ]);
  assert.ok(bundled.targets.some(item => item.name === 'Identity'));
  const identity = bundled.targets.find(item => item.name === 'Identity');
  assert.match(identity.filter, /Full\.NET\.IntegrationTests\.Identity\.AccountChallengeDeliveryJournalTests/u);
  assert.match(identity.filter, /Full\.NET\.IntegrationTests\.Identity\.AccountChallengeReconciliationTests/u);
});

test('新增数据库的基线、修复和有序迁移按实际 Provider 定向选测', () => {
  const root = 'src/BuildingBlocks/Full.NET.Migrations.DbUp/';
  for (const [file, provider, testName] of [
    ['Baselines/PostgreSql.sql', 'PostgreSql', 'AdditionalDatabaseProviderTests'],
    ['BaselineRepairs/Oracle/001_ConditionalUniqueness.sql', 'Oracle', 'AdditionalDatabaseKeyTests'],
    ['BaselineRepairs/PostgreSql/002_ActiveNames.sql', 'PostgreSql', 'AdditionalDatabaseActiveNameTests'],
    ['Migrations/PostgreSql/385_RegionsTreeRevision.sql', 'PostgreSql', 'Migration385RegionsTreeRevisionTests'],
    ['Migrations/Oracle/386_CoarseActionPermissionSplit.sql', 'Oracle', 'Migration386CoarseActionPermissionSplitRecoveryTests'],
    // 387 已有专属恢复集。未登记脚本用独立的虚拟编号验证默认路径。
    ['Migrations/Oracle/9999_NewMigration.sql', 'Oracle', 'AdditionalDatabaseProviderTests'],
  ]) {
    const { targets } = classifyChangedPaths([root + file]);
    assert.equal(targets.length, 1, file);
    const [target] = targets;
    assert.equal(target.provider, provider, file);
    assert.ok(target.filter.includes(testName), file);
    assert.ok(target.filter.endsWith(`&Name~${provider}`), file);
    assert.deepEqual(targetsForPhase(targets, 'inner'), targets);
    assert.deepEqual(targetsForPhase(targets, 'merge'), targets);
    assert.deepEqual(affectedIntegration.targetsForExecutionGroup(targets, 'migrations-current'), targets);
    assert.deepEqual(affectedIntegration.targetsForExecutionGroup(targets, 'modules'), []);
  }
});

test('两种新库的同编号迁移保留各自选择和发现校验', () => {
  const { targets } = classifyChangedPaths(['PostgreSql', 'Oracle'].map(provider =>
    `src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/${provider}/386_CoarseActionPermissionSplit.sql`));
  assert.deepEqual(targets.map(target => target.provider).sort(), ['Oracle', 'PostgreSql']);
  const discoveries = new Map(targets.map(({ name, provider }) => [name, [{
    uid: provider, displayName: `Additional_provider_expands_legacy_role_and_api_key_grants(${provider})`,
  }]]));
  assert.equal(combineFilterTargets(targets, discoveries).discoveredCount, 2);
  discoveries.set(targets[0].name, discoveries.get(targets[1].name));
  assert.throws(() => combineFilterTargets(targets, discoveries), /之外的 Provider/u);
});

test('Notifications 默认聚焦排除外部凭据专项并保留 API 与模块范围', () => {
  const expected = '(FullyQualifiedName~NotificationsApi|FullyQualifiedName~Full.NET.IntegrationTests.Notifications.)'
    + '&TestCategory!=ExternalSmtp&TestCategory!=ExternalAliyunSms';
  for (const filePath of [
    'src/Modules/Full.NET.Modules.Notifications/Features/SendIdentityChallenge/IdentityChallengeDeliveryPort.cs',
    'src/Modules/Full.NET.Modules.Notifications.Contracts/IdentityChallengeDeliveryContracts.cs',
    'tests/Full.NET.IntegrationTests/Notifications/SmtpTlsBoundaryTests.cs'
  ]) {
    const selection = classifyChangedPaths([filePath]);
    const target = selection.targets.find(item => item.name === 'Notifications');
    assert.ok(target);
    const args = argumentsForFocused(target, 2);
    assert.equal(args[args.indexOf('--filter') + 1], expected);
  }
});

test('Document 改动同时选择 API 与双库预览队列持久化场景', () => {
  for (const filePath of [
    'src/Modules/Full.NET.Modules.Document/Persistence/DocumentPreviewTaskSql.cs',
    'src/Modules/Full.NET.Modules.Document.Contracts/DocumentContracts.cs',
    'tests/Full.NET.IntegrationTests/Document/DocumentPreviewQueuePersistenceTests.cs'
  ]) {
    const target = classifyChangedPaths([filePath]).targets.find(item => item.name === 'Document');
    assert.ok(target, filePath);
    assert.equal(target.filter,
      'FullyQualifiedName~DocumentApi|FullyQualifiedName~Full.NET.IntegrationTests.Document.', filePath);
    assert.deepEqual(targetsForPhase([target], 'slice'), [target]);
    assert.deepEqual(targetsForPhase([target], 'inner'), []);
  }
});

test('纯文档和客户端改动不启动 Integration', () => {
  const selection = classifyChangedPaths([
    'docs/development/getting-started.md',
    'ui/admin/src/views/home/index.vue'
  ]);

  assert.equal(selection.mode, 'none');
  assert.deepEqual(selection.targets, []);
});

test('ObservabilityAdmin 影响集包含 Elasticsearch 时间线命名空间', () => {
  for (const changed of [
    'src/Modules/Full.NET.Modules.ObservabilityAdmin/Endpoints.cs',
    'tests/Full.NET.IntegrationTests/ObservabilityAdmin/ElasticsearchTimelineIntegrationTests.cs'
  ]) {
    assert.deepEqual(classifyChangedPaths([changed]).targets, [{
      kind: 'filter', name: 'ObservabilityAdmin',
      filter: 'FullyQualifiedName~ObservabilityAdminApi|FullyQualifiedName~Full.NET.IntegrationTests.ObservabilityAdmin.'
    }]);
  }
});

test('日志 Kafka 请求基准测试选择自身真实 Broker 分片', () => {
  assert.deepEqual(classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Messaging/KafkaLogSecretBoundaryTests.cs'
  ]).targets, [{ kind: 'shard', name: 'logging-secret-boundary' }]);
  assert.deepEqual(classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Messaging/KafkaLogRouteComparisonTests.cs',
    'tests/Full.NET.IntegrationTests/Messaging/LoggingRequestCaseProcess.cs'
  ]).targets, [{ kind: 'shard', name: 'logging-route-comparison' }]);
  assert.deepEqual(classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Messaging/KafkaLogRequestLatencyTests.cs',
    'tests/Full.NET.IntegrationTests/Messaging/KafkaCollectorRequestReplayTests.cs'
  ]).targets, [{ kind: 'shard', name: 'logging-request-kafka' }]);
  assert.deepEqual(classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Messaging/LiveCollectorCriBridge.cs'
  ]).targets.map(target => target.name).sort(), ['logging-request-kafka', 'logging-route-comparison']);
  assert.deepEqual(classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Messaging/KafkaLogTlsFixture.cs'
  ]).targets, [{ kind: 'shard', name: 'logging-kafka' }]);
  for (const fixture of ['KafkaRequestElasticsearchFixture.cs', 'KafkaRequestConsumerProcess.cs', 'KafkaRequestCollectorFixture.cs']) {
    const targets = classifyChangedPaths([`tests/Full.NET.IntegrationTests/Messaging/${fixture}`]).targets;
    assert.deepEqual(targets.map(target => target.name).sort(), [
      'logging-request-kafka', 'logging-route-comparison', 'logging-secret-boundary'
    ]);
  }
});

test('纯 benchmarks 改动不启动 Integration', () => {
  const selection = classifyChangedPaths([
    'benchmarks/Full.NET.Benchmarks/Kafka/KafkaCapacityRunner.cs'
  ]);

  assert.equal(selection.mode, 'none');
  assert.deepEqual(selection.targets, []);
});

test('B1 真实指标场景选择独立告警分片，不重复 B2', () => {
  const targets = classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Observability/AuditB1MetricsPipelineTests.cs'
  ]).targets;
  assert.deepEqual(targets, [{ kind: 'shard', name: 'auditing-metrics' }]);
  assert.deepEqual(targetsForPhase(targets, 'inner'), targets);
});

test('B1 协调器故障用例选择双库整队列分片并进入当前批次', () => {
  const targets = classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Auditing/AuditingCoordinatorFaultTests.cs'
  ]).targets;
  assert.deepEqual(targets, [{ kind: 'shard', name: 'auditing-coordinator-faults' }]);
  assert.deepEqual(targetsForPhase(targets, 'inner'), targets);
});

test('Host 指标测试与 Collector 配置选择真实指标分片，核心注册保留 Smoke', () => {
  const b2 = classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Observability/HostLoggingMetricsPipelineTests.cs'
  ]).targets;
  assert.deepEqual(b2, [{ kind: 'shard', name: 'logging-metrics' }]);
  for (const changed of [
    'deploy/observability/otel-collector-values.yaml',
    'deploy/observability/prometheus-rules.yaml',
    'eng/testing/otel-collector-config-test.mjs'
  ]) {
    const targets = classifyChangedPaths([changed]).targets;
    assert.deepEqual(targets.map(target => target.name), ['auditing-metrics', 'logging-metrics']);
    assert.deepEqual(targetsForPhase(targets, 'inner'), targets);
  }
  for (const name of ['ServiceDefaultsExtensions', 'FullNetAsyncLogMonitor', 'FullNetLoggingMonitors',
    'LoggingResourceMetadata', 'FullNetBoundedAsyncSink', 'FullNetLoggingPipelineSink']) {
    assert.deepEqual(classifyChangedPaths([
      `src/BuildingBlocks/Full.NET.Hosting/Observability/${name}.cs`
    ]).targets.map(target => target.name).sort(),
    name === 'ServiceDefaultsExtensions' ? ['auditing-metrics', 'logging-metrics', 'smoke'] : ['logging-metrics', 'smoke']);
  }
});

test('B1 微批及 Meter 注册变化追加正式指标分片，普通查询不扩大到长时告警', () => {
  for (const changed of ['AuditingModule.cs', 'Features/WriteAuditBatch/AuditMicroBatchTelemetry.cs',
    'Features/WriteAuditBatch/AuditMicroBatchCoordinator.cs']) {
    assert.deepEqual(classifyChangedPaths([
      'src/Modules/Full.NET.Modules.Auditing/' + changed
    ]).targets.map(target => target.name), ['Auditing', 'auditing-metrics'].sort((a, b) => a.localeCompare(b)));
  }
  assert.deepEqual(classifyChangedPaths([
    'src/Modules/Full.NET.Modules.Auditing/Features/QueryHostOperationLogs/Endpoint.cs'
  ]).targets.map(target => target.name), ['Auditing']);
});

test('Kafka 部署模板选择 messaging-heavy 分片', () => {
  const selection = classifyChangedPaths([
    'deploy/messaging/connectors/mysql-outbox-capacity.json'
  ]);

  assert.equal(selection.mode, 'focused');
  assert.deepEqual(selection.targets, [
    { kind: 'shard', name: 'messaging-heavy' }
  ]);
});

test('Messaging.Kafka 基础设施同时选择 Outbox 与 messaging-heavy', () => {
  const selection = classifyChangedPaths([
    'src/BuildingBlocks/Full.NET.Messaging.Kafka/KafkaEnvelopeReader.cs'
  ]);

  assert.equal(selection.mode, 'focused');
  assert.deepEqual(
    selection.targets.map(target => target.name).sort(),
    ['Outbox', 'messaging-heavy']
  );
});

test('merge 默认排除 messaging-heavy，slice 仍保留', () => {
  const targets = classifyChangedPaths([
    'deploy/messaging/connectors/mysql-outbox-capacity.json'
  ]).targets;

  assert.deepEqual(
    targetsForPhase(targets, 'slice').map(target => target.name),
    ['messaging-heavy']
  );
  assert.deepEqual(
    targetsForPhase(targets, 'merge').map(target => target.name),
    []
  );
  assert.deepEqual(
    targetsForPhase(targets, 'merge', { includeHeavy: true })
      .map(target => target.name)
      .sort(),
    ['messaging-heavy', 'smoke']
  );
  assert.deepEqual(
    targetsForPhase(
      classifyChangedPaths([
        'src/Modules/Full.NET.Modules.Settings/Persistence/Queries.cs'
      ]).targets,
      'merge'
    ).map(target => target.name).sort(),
    ['Settings', 'smoke']
  );
});

test('Messaging 重测 Integration 路径选择 messaging-heavy 分片', () => {
  const selection = classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Messaging/KafkaOutboxCdcCapacityRunnerTests.cs'
  ]);

  assert.equal(selection.mode, 'focused');
  assert.deepEqual(selection.targets, [
    { kind: 'shard', name: 'messaging-heavy' }
  ]);
});

test('独立日志消费者及其集成用例选择日志 Kafka 分片', () => {
  for (const path of [
    'src/Hosts/Full.NET.Host.LogConsumer/Program.cs',
    'src/Platform/Full.NET.LogConsumer/ElasticsearchLogDocumentSink.cs',
    'tests/Full.NET.IntegrationTests/Messaging/KafkaLogConsumerElasticsearchReplayTests.cs'
  ]) {
    const selection = classifyChangedPaths([path]);
    assert.deepEqual(selection.targets, [
      { kind: 'shard', name: 'logging-kafka' }
    ]);
    assert.deepEqual(targetsForPhase(selection.targets, 'inner').map(target => target.name),
      ['logging-kafka']);
  }
});

test('宿主运行时 App_Data 不扩大 Integration 影响集', () => {
  const selection = classifyChangedPaths([
    'docs/development/getting-started.md',
    'src/Hosts/Full.NET.Host.Api/App_Data/files/runtime.bin'
  ]);

  assert.equal(selection.mode, 'none');
  assert.deepEqual(selection.targets, []);
});

test('Api assertion 支持文件映射到所属模块而不是 Smoke', () => {
  const selection = classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Api/OpenApiSettingsTenantDictTypesContractAssertions.cs'
  ]);

  assert.equal(selection.mode, 'focused');
  assert.deepEqual(
    selection.targets.map(target => target.name),
    ['Settings']
  );
});

test('客户端生成试点 OpenAPI 断言精确选择三个所属模块', () => {
  const identity = classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Api/OpenApiHostUsersContractAssertions.cs'
  ]);
  const shared = classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Api/OpenApiPilotContractAssertions.cs'
  ]);

  assert.deepEqual(identity.targets.map(target => target.name), ['Identity']);
  assert.deepEqual(shared.targets.map(target => target.name), [
    'Files',
    'Identity',
    'Settings'
  ]);
});

test('客户端规范快照测试精确选择双库文档契约', () => {
  const selection = classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Api/OpenApiClientSnapshotContractAssertions.cs',
    'tests/Full.NET.IntegrationTests/Api/OpenApiDocumentationApiMySqlTests.cs',
    'tests/Full.NET.IntegrationTests/Api/OpenApiDocumentationApiSqlServerTests.cs'
  ]);

  assert.deepEqual(selection.targets, [{
    kind: 'filter',
    name: 'client-openapi-snapshot',
    filter: 'FullyQualifiedName~OpenApiDocumentationApi'
  }]);
  assert.deepEqual(
    targetsForPhase(selection.targets, 'inner'),
    [{
      kind: 'filter',
      name: 'client-openapi-snapshot',
      filter: '(FullyQualifiedName~OpenApiDocumentationApi)&FullyQualifiedName~MySql'
    }]
  );
});

test('普通单模块改动选择双库聚焦测试', () => {
  for (const moduleName of [
    'Auditing',
    'Calendar',
    'Jobs',
    'Organization',
    'Regions',
    'SerialNumbers',
    'Settings'
  ]) {
    const selection = classifyChangedPaths([
      `src/Modules/Full.NET.Modules.${moduleName}/Persistence/Queries.cs`
    ]);

    assert.equal(selection.mode, 'focused');
    assert.equal(selection.targets.length, 1);
    assert.equal(selection.targets[0].name, moduleName);
    assert.equal(selection.targets[0].kind, 'filter');
    assert.equal(
      selection.targets[0].filter,
      `FullyQualifiedName~${moduleName}Api`
    );
  }
});

test('ImportExport、Ai、Reporting、Printing、Files、Notifications 改动选择含持久化夹具的双库聚焦集', () => {
  const cases = [
    [
      'src/Modules/Full.NET.Modules.ImportExport/Persistence/Queries.cs',
      'ImportExport',
      'FullyQualifiedName~ImportExportApi|FullyQualifiedName~ImportExportWorkerApi'
      + '|FullyQualifiedName~Full.NET.IntegrationTests.ImportExport.'
    ],
    [
      'src/Modules/Full.NET.Modules.Ai/Persistence/Queries.cs',
      'Ai',
      'FullyQualifiedName~Full.NET.IntegrationTests.Ai.'
    ],
    [
      'src/Modules/Full.NET.Modules.Reporting/Persistence/Queries.cs',
      'Reporting',
      'FullyQualifiedName~Full.NET.IntegrationTests.Reporting.'
    ],
    [
      'src/Modules/Full.NET.Modules.Printing/Persistence/Queries.cs',
      'Printing',
      'FullyQualifiedName~Full.NET.IntegrationTests.Printing.'
    ],
    [
      'src/Modules/Full.NET.Modules.Files/Persistence/Queries.cs',
      'Files',
      'FullyQualifiedName~FilesApi|FullyQualifiedName~Full.NET.IntegrationTests.Files.'
    ],
    [
      'src/Modules/Full.NET.Modules.Notifications/Persistence/Queries.cs',
      'Notifications',
      '(FullyQualifiedName~NotificationsApi|FullyQualifiedName~Full.NET.IntegrationTests.Notifications.)'
        + '&TestCategory!=ExternalSmtp&TestCategory!=ExternalAliyunSms'
    ]
  ];

  for (const [filePath, moduleName, filter] of cases) {
    const selection = classifyChangedPaths([filePath]);
    assert.equal(selection.mode, 'focused');
    assert.deepEqual(selection.targets, [
      { filter, kind: 'filter', name: moduleName }
    ]);
  }
});

test('未登记业务模块改动仍使用 Smoke', () => {
  const selection = classifyChangedPaths([
    'src/Modules/Full.NET.Modules.Payments/Persistence/Queries.cs'
  ]);

  assert.equal(selection.mode, 'focused');
  assert.deepEqual(selection.targets, [
    { kind: 'shard', name: 'smoke' }
  ]);
});

test('Enterprise 样例源码与双库夹具必须选择真实业务 API，不能退化为 Smoke', () => {
  for (const file of [
    'samples/enterprise-request/src/Full.NET.Modules.EnterpriseRequest/Features/SubmitForApproval/Endpoint.cs',
    'samples/enterprise-request/schema.json',
    'tests/Full.NET.IntegrationTests/Api/EnterpriseRequestApiMySqlTests.cs',
    'tests/Full.NET.IntegrationTests/EnterpriseRequest/EnterpriseRequestSubmitSecurityAssertions.cs'
  ]) {
    assert.deepEqual(classifyChangedPaths([file]).targets, [{ kind: 'filter', name: 'EnterpriseRequest',
      filter: 'FullyQualifiedName~Full.NET.IntegrationTests.Api.EnterpriseRequestApi' }], file);
  }
});

test('单模块 Integration 夹具改动仍选择对应双库聚焦测试', () => {
  const selection = classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Api/AuditingApiSqlServerTests.cs',
    'tests/Full.NET.IntegrationTests/Auditing/AuditingAccessLogAssertions.cs'
  ]);

  assert.equal(selection.mode, 'focused');
  assert.equal(selection.targets[0].name, 'Auditing');
});

test('CodeGeneration 元数据变化只选择对应双库专项测试', () => {
  for (const filePath of [
    'src/BuildingBlocks/Full.NET.Data.CodeGeneration/Schema/DatabaseCrudSchemaImporter.cs',
    'src/Tools/Full.NET.CodeGeneration.Cli/CodeGenerationCli.cs',
    'tests/Full.NET.IntegrationTests/CodeGeneration/DatabaseCrudSchemaImporterIntegrationTests.cs'
  ]) {
    const selection = classifyChangedPaths([filePath]);

    assert.equal(selection.mode, 'focused');
    assert.deepEqual(selection.targets, [
      {
        filter:
          'FullyQualifiedName~Full.NET.IntegrationTests.Api.CodeGenerationApi'
          + '|FullyQualifiedName~Full.NET.IntegrationTests.CodeGeneration.',
        kind: 'filter',
        name: 'CodeGeneration'
      }
    ]);
    assert.deepEqual(
      targetsForPhase(selection.targets, 'inner'),
      [
        {
          filter:
            '(FullyQualifiedName~Full.NET.IntegrationTests.Api.CodeGenerationApi'
            + '|FullyQualifiedName~Full.NET.IntegrationTests.CodeGeneration.)'
            + '&FullyQualifiedName~MySql',
          kind: 'filter',
          name: 'CodeGeneration'
        }
      ]
    );
  }
});

test('CodeGeneration 模块变化选择完整 CodeGeneration 聚焦集而不是 smoke', () => {
  const selection = classifyChangedPaths([
    'src/Modules/Full.NET.Modules.CodeGeneration/CodeGenerationModule.cs'
  ]);

  assert.equal(selection.mode, 'focused');
  assert.deepEqual(selection.targets, [
    {
      filter:
        'FullyQualifiedName~Full.NET.IntegrationTests.Api.CodeGenerationApi'
        + '|FullyQualifiedName~Full.NET.IntegrationTests.CodeGeneration.',
      kind: 'filter',
      name: 'CodeGeneration'
    }
  ]);
});

test('共享与安全关键改动选择对应影响集而不升级全量', () => {
  const cases = [
    [
      'src/Modules/Full.NET.Modules.Identity/Security/AccessSessionValidator.cs',
      'Identity',
      'filter'
    ],
    [
      'src/Modules/Full.NET.Modules.Tenancy/Persistence/TenantQueries.cs',
      'Tenancy',
      'filter'
    ],
    [
      'src/Hosts/Full.NET.Host.Api/Program.cs',
      'smoke',
      'shard'
    ],
    [
      'src/BuildingBlocks/Full.NET.Data.Dapper/Outbox/DapperOutboxStore.cs',
      'Outbox',
      'filter'
    ],
    [
      'tests/Full.NET.IntegrationTests/SharedDatabaseFixture.cs',
      'smoke',
      'shard'
    ],
    [
      'tests/Full.NET.IntegrationTests/ApiSchemaTemplate.cs',
      'smoke',
      'shard'
    ],
    [
      'tests/Full.NET.IntegrationTests/Migrations/MySqlMigrationTests.cs',
      'migrations',
      'shard'
    ],
    [
      'scripts/testing/run-integration-shard.mjs',
      'integration-tooling',
      'tooling'
    ],
    [
      'src/Unknown/Service.cs',
      'smoke',
      'shard'
    ]
  ];

  for (const [filePath, targetName, targetKind] of cases) {
    const selection = classifyChangedPaths([filePath]);
    assert.notEqual(selection.mode, 'full');
    const target = selection.targets.find(item => item.name === targetName);
    assert.ok(target, filePath);
    assert.equal(target.kind, targetKind);
  }
});

test('未登记迁移安全降级到迁移分片并追加受影响模块', () => {
  const selection = classifyChangedPaths([
    'src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/MySql/033_SettingsScope.sql',
    'src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/SqlServer/033_SettingsScope.sql'
  ]);

  assert.equal(selection.mode, 'focused');
  assert.deepEqual(selection.targets, [
    { kind: 'shard', name: 'migrations' },
    {
      filter: 'FullyQualifiedName~SettingsApi',
      kind: 'filter',
      name: 'Settings'
    }
  ]);
});

test('已登记迁移选择对应恢复测试并追加受影响模块', () => {
  const selection = classifyChangedPaths([
    'src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/MySql/011_NamingContract.sql',
    'src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/SqlServer/011_NamingContract.sql'
  ]);

  assert.equal(selection.mode, 'focused');
  assert.deepEqual(selection.targets, [
    {
      filter:
        'FullyQualifiedName~MySqlMigrationTests'
        + '|FullyQualifiedName~SqlServerMigrationTests'
        + '|FullyQualifiedName~NamingContractMigrationTests'
        + '|FullyQualifiedName~NamingContractPartialRecoveryTests'
        + '|FullyQualifiedName~NamingReleaseCandidateUpgradeDrillTests',
      kind: 'filter',
      name: 'migration-011'
    }
  ]);
  assert.deepEqual(
    targetsForPhase(selection.targets, 'inner').map(target => target.name),
    ['migration-011']
  );
});

test('已登记迁移的独立恢复夹具不会升级到完整迁移分片', () => {
  const selection = classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Migrations/Migration034OrganizationPositionUnitRecoveryTests.cs'
  ]);

  assert.equal(selection.mode, 'focused');
  assert.deepEqual(selection.targets, [
    {
      filter:
        'FullyQualifiedName~Migration034OrganizationPositionUnitRecoveryTests.MySql_'
        + '|FullyQualifiedName~Migration034OrganizationPositionUnitRecoveryTests.SqlServer_',
      kind: 'filter',
      name: 'migration-034'
    }
  ]);
});

test('多个普通模块改动组合对应聚焦目标', () => {
  const selection = classifyChangedPaths([
    'src/Modules/Full.NET.Modules.Auditing/Persistence/Queries.cs',
    'src/Modules/Full.NET.Modules.Settings/Persistence/Queries.cs'
  ]);

  assert.equal(selection.mode, 'focused');
  assert.deepEqual(
    selection.targets.map(target => target.name),
    ['Auditing', 'Settings']
  );
});

test('验证阶段只在切片边界运行普通模块并在合并阶段追加 Smoke', () => {
  const settings = classifyChangedPaths([
    'src/Modules/Full.NET.Modules.Settings/Persistence/Queries.cs'
  ]);
  const identity = classifyChangedPaths([
    'src/Modules/Full.NET.Modules.Identity/Security/AccessSessionValidator.cs'
  ]);

  assert.deepEqual(targetsForPhase(settings.targets, 'inner'), []);
  assert.deepEqual(
    targetsForPhase(identity.targets, 'inner').map(target => target.name),
    ['Identity']
  );
  assert.deepEqual(
    targetsForPhase(settings.targets, 'slice').map(target => target.name),
    ['Settings']
  );
  assert.deepEqual(
    targetsForPhase(settings.targets, 'merge'),
    [
      {
        filter: 'FullyQualifiedName~SettingsApi',
        kind: 'filter',
        name: 'Settings'
      },
      {
        filter:
          'FullyQualifiedName~SqlServer_migration_is_idempotent_and_creates_binary_outbox_schema'
          + '|FullyQualifiedName~MySql_migration_is_idempotent_and_creates_binary_outbox_schema'
          + '|FullyQualifiedName~Login_and_current_user_follow_secure_http_contract'
          + '|FullyQualifiedName~Anonymous_current_tenant_endpoint_returns_minimal_standard_http_contract'
          + '|FullyQualifiedName~SqlServer_provisioning_is_atomic_without_cache_outbox'
          + '|FullyQualifiedName~MySql_provisioning_is_atomic_without_cache_outbox',
        kind: 'filter',
        name: 'smoke'
      }
    ]
  );
});

test('多个聚焦目标按 UID 去重并合并为一次过滤执行', () => {
  const targets = classifyChangedPaths([
    'src/Modules/Full.NET.Modules.Auditing/Persistence/Queries.cs',
    'src/Modules/Full.NET.Modules.Settings/Persistence/Queries.cs'
  ]).targets;
  const sqlServer = {
    uid: 'sql',
    displayName: 'query_with_sql_server',
    type: { typeName: 'ApiSqlServerTests' }
  };
  const mySql = {
    uid: 'mysql',
    displayName: 'query_with_mysql',
    type: { typeName: 'ApiMySqlTests' }
  };
  const combined = combineFilterTargets(targets, new Map([
    ['Auditing', [sqlServer, mySql]],
    ['Settings', [sqlServer, mySql]]
  ]));

  assert.equal(
    combined.filter,
    'FullyQualifiedName~AuditingApi|FullyQualifiedName~SettingsApi'
  );
  assert.equal(combined.discoveredCount, 2);
  assert.deepEqual(combined.targetNames, ['Auditing', 'Settings']);
});

test('合并阶段将重叠 Smoke 与模块测试放入一次 UID 去重执行', () => {
  const targets = targetsForPhase(
    classifyChangedPaths([
      'src/Modules/Full.NET.Modules.Identity/Security/AccessSessionValidator.cs'
    ]).targets,
    'merge'
  );
  const sharedSqlServer = {
    uid: 'shared-sql',
    displayName: 'Login_and_current_user_follow_secure_http_contract',
    type: { typeName: 'IdentityApiSqlServerTests' }
  };
  const sharedMySql = {
    uid: 'shared-mysql',
    displayName: 'Login_and_current_user_follow_secure_http_contract',
    type: { typeName: 'IdentityApiMySqlTests' }
  };
  const combined = combineFilterTargets(targets, new Map([
    ['Identity', [sharedSqlServer, sharedMySql]],
    ['smoke', [sharedSqlServer, sharedMySql]]
  ]));

  assert.ok(targets.every(target => target.kind === 'filter'));
  assert.equal(combined.discoveredCount, 2);
  assert.deepEqual(combined.targetNames, ['Identity', 'smoke']);
});

test('Identity 与 Notifications 长套件预算不再沿用两分钟默认值', () => {
  const identity = estimateSelectionSeconds([{ kind: 'filter', name: 'Identity' }]);
  const notifications = estimateSelectionSeconds([{ kind: 'filter', name: 'Notifications' }]);
  assert.equal(identity.seconds, 3900);
  assert.equal(notifications.seconds, 1200);
  assert.equal(identity.exceedsSliceBudget, true);
  assert.equal(notifications.exceedsSliceBudget, true);
});

test('计划预算对重复目标只计算一次并标识超出切片预算', () => {
  const budget = estimateSelectionSeconds([
    { kind: 'filter', name: 'Settings' },
    { kind: 'filter', name: 'Settings' },
    { kind: 'shard', name: 'migrations' }
  ]);

  assert.equal(budget.seconds, 1920);
  assert.equal(budget.exceedsSliceBudget, true);
});

test('后台导入 API 用例归入 ImportExport 聚焦集并进入模块过滤器', () => {
  for (const provider of ['MySql', 'SqlServer']) {
    const selection = classifyChangedPaths([
      `tests/Full.NET.IntegrationTests/Api/ImportExportWorkerApi${provider}Tests.cs`
    ]);
    assert.equal(selection.targets[0].name, 'ImportExport');
    assert.ok(selection.targets[0].filter.includes('FullyQualifiedName~ImportExportWorkerApi'));
  }
});

test('测试工具与规则改动只运行工具契约', () => {
  const selection = classifyChangedPaths([
    'AGENTS.md',
    'README.md',
    'package.json',
    'rules/development-quality.md',
    'scripts/testing/run-affected-integration.mjs',
    'tests/testing/run-affected-integration.test.mjs',
    'tests/governance/integration-test-feedback.test.mjs'
  ]);

  assert.equal(selection.mode, 'tooling');
  assert.deepEqual(selection.targets, [
    { kind: 'tooling', name: 'integration-tooling' }
  ]);
});

test('测试矩阵改动进入工具链并追加分片和治理验证', () => {
  const paths = ['eng/testing/test-matrix.json'];
  const selection = classifyChangedPaths(paths);

  assert.equal(selection.mode, 'tooling');
  assert.deepEqual(selection.targets, [
    { kind: 'tooling', name: 'integration-matrix' }
  ]);
  assert.equal(
    typeof affectedIntegration.toolingVerificationScopes,
    'function'
  );
  assert.deepEqual(
    affectedIntegration.toolingVerificationScopes(selection.targets),
    ['tooling', 'partitions', 'governance']
  );
});

test('任务快照内容比较使用有界并发并保持结果顺序', async () => {
  assert.equal(typeof affectedIntegration.mapWithConcurrency, 'function');

  let active = 0;
  let maximumActive = 0;
  const results = await affectedIntegration.mapWithConcurrency(
    [1, 2, 3, 4, 5, 6],
    3,
    async value => {
      active += 1;
      maximumActive = Math.max(maximumActive, active);
      await new Promise(resolve => setTimeout(resolve, 10));
      active -= 1;
      return value * 2;
    }
  );

  assert.equal(maximumActive, 3);
  assert.deepEqual(results, [2, 4, 6, 8, 10, 12]);
});

test('Identity、Tenancy、Outbox 过滤器不得命中迁移恢复或 CDC 重测', () => {
  const identity = classifyChangedPaths([
    'src/Modules/Full.NET.Modules.Identity/Security/AccessSessionValidator.cs'
  ]).targets[0];
  const tenancy = classifyChangedPaths([
    'src/Modules/Full.NET.Modules.Tenancy/Persistence/TenantQueries.cs'
  ]).targets[0];
  const outbox = classifyChangedPaths([
    'src/BuildingBlocks/Full.NET.Data.Dapper/Outbox/DapperOutboxStore.cs'
  ]).targets[0];

  assert.equal(
    identity.filter,
    'FullyQualifiedName~Full.NET.IntegrationTests.Api.IdentityApi'
      + '|FullyQualifiedName~Full.NET.IntegrationTests.Identity.TotpStrongReauthTests'
      + '|FullyQualifiedName~Full.NET.IntegrationTests.Identity.AccountChallengeDeliveryJournalTests'
      + '|FullyQualifiedName~Full.NET.IntegrationTests.Identity.AccountChallengeReconciliationTests'
  );
  assert.equal(
    tenancy.filter,
    'FullyQualifiedName~Full.NET.IntegrationTests.Api.TenancyApi'
  );
  assert.equal(
    outbox.filter,
    'FullyQualifiedName~Full.NET.IntegrationTests.Messaging.MessagingOutbox'
      + '|FullyQualifiedName~Full.NET.IntegrationTests.Messaging.OutboxRecoveryTests'
  );
});

test('inner 把 Smoke 和聚焦过滤器收成 MySQL，且忽略 Messaging 非测试资产', () => {
  const smoke = targetsForPhase(
    classifyChangedPaths([
      'tests/Full.NET.IntegrationTests/SharedDatabaseFixture.cs'
    ]).targets,
    'inner'
  );
  const identity = targetsForPhase(
    classifyChangedPaths([
      'src/Modules/Full.NET.Modules.Identity/Security/AccessSessionValidator.cs'
    ]).targets,
    'inner'
  );
  const asset = classifyChangedPaths([
    'tests/Full.NET.IntegrationTests/Messaging/Assets/debezium-connect-java.security.override'
  ]);

  const smokeTarget = smoke.find(target => target.name === 'smoke');
  assert.equal(smokeTarget.kind, 'filter');
  assert.match(smokeTarget.filter, /^\(/);
  assert.match(smokeTarget.filter, /&FullyQualifiedName~MySql$/);
  assert.match(identity[0].filter, /&FullyQualifiedName~MySql$/);
  assert.equal(asset.mode, 'none');
});

test('inner 聚焦发现只强制 MySQL Provider', () => {
  const mySql = {
    displayName: 'query_with_mysql',
    type: { typeName: 'AuditingApiMySqlTests' }
  };

  assert.doesNotThrow(() =>
    verifyFocusedDiscovery([mySql], { phase: 'inner' })
  );
  assert.throws(
    () => verifyFocusedDiscovery([mySql], { phase: 'slice' }),
    /SQL Server/
  );
});

test('聚焦发现必须同时包含 SQL Server 与 MySQL', () => {
  const sqlServer = {
    displayName: 'query_with_sql_server',
    type: { typeName: 'AuditingApiSqlServerTests' }
  };
  const mySql = {
    displayName: 'query_with_mysql',
    type: { typeName: 'AuditingApiMySqlTests' }
  };

  assert.doesNotThrow(() => verifyFocusedDiscovery([sqlServer, mySql]));
  assert.throws(() => verifyFocusedDiscovery([]), /没有发现/);
  assert.throws(() => verifyFocusedDiscovery([sqlServer]), /MySQL/);
  assert.throws(() => verifyFocusedDiscovery([mySql]), /SQL Server/);
});

test('CI 执行分组保留全部模块、工具门禁和双库迁移目标且没有重叠', () => {
  const split = affectedIntegration.targetsForExecutionGroup;
  assert.equal(typeof split, 'function');
  const targets = [
    { kind: 'tooling', name: 'integration-matrix' },
    { kind: 'filter', name: 'Identity', filter: 'identity' },
    { kind: 'filter', name: 'smoke', filter: 'smoke' },
    { kind: 'shard', name: 'migrations' }
  ];
  assert.deepEqual(split(targets, 'all'), targets);
  assert.deepEqual(split(targets, 'modules'), targets.slice(0, 3));
  const legacy = split(targets, 'migrations-legacy');
  const current = split(targets, 'migrations-current');
  assert.equal(legacy.length, 1);
  assert.equal(current.length, 1);
  assert.equal(legacy[0].kind, 'filter');
  assert.equal(current[0].kind, 'filter');
  assert.equal(legacy[0].filter, 'FullyQualifiedName~Full.NET.IntegrationTests.Migrations.Migration0');
  assert.equal(current[0].filter,
    'FullyQualifiedName~Full.NET.IntegrationTests.Migrations&FullyQualifiedName!~Full.NET.IntegrationTests.Migrations.Migration0');
  assert.throws(() => split(targets, 'unknown'), /执行分组/);
});

test('模块 CI 排除独立发布验收的 Native 目标，完整本地选择仍保留', () => {
  const native = { kind: 'filter', name: 'native-aot', filter: 'native' };
  const module = { kind: 'filter', name: 'Workflow', filter: 'workflow' };
  assert.deepEqual(affectedIntegration.targetsForExecutionGroup([native, module], 'modules'), [module]);
  assert.deepEqual(affectedIntegration.targetsForExecutionGroup([native, module], 'all'), [native, module]);
});

test('登记过的精确恢复集只进入所属迁移分组，不混入模块分组', () => {
  const split = affectedIntegration.targetsForExecutionGroup;
  assert.equal(typeof split, 'function');
  const legacy = { kind: 'filter', name: 'migration-093', filter: 'legacy' };
  const current = { kind: 'filter', name: 'migration-238', filter: 'current' };
  assert.deepEqual(split([legacy, current], 'modules'), []);
  assert.deepEqual(split([legacy, current], 'migrations-legacy'), [legacy]);
  assert.deepEqual(split([legacy, current], 'migrations-current'), [current]);
});

test('CI 执行分组参数必须显式有效，未提供时保持原完整执行', () => {
  assert.equal(parseArguments(['--base', 'abc123', '--execution-group', 'modules']).executionGroup, 'modules');
  assert.equal(parseArguments(['--base', 'abc123']).executionGroup, 'all');
  assert.throws(() => parseArguments(['--base', 'abc123', '--execution-group', 'unknown']), /执行分组/);
  assert.throws(() => parseArguments(['--base', 'abc123', '--execution-group']), /执行分组/);
});

test('pnpm 参数分隔符不改变受影响集成验证的基线和阶段', () => {
  assert.deepEqual(parseArguments(['--', '--base', 'abc123', '--phase', 'merge']),
    parseArguments(['--base', 'abc123', '--phase', 'merge']));
  assert.throws(() => parseArguments(['--', '--unknown']), /未知参数/);
});

test('命令参数要求显式任务基线并支持只规划模式', () => {
  assert.deepEqual(
    parseArguments(['--base', 'abc123', '--plan']),
    {
      baseRef: 'abc123',
      phase: 'slice',
      planOnly: true,
      snapshotId: null,
      includeHeavy: false,
      executionGroup: 'all', reuseBuild: false, noBuild: false
    }
  );
  assert.deepEqual(
    parseArguments(['--snapshot', 'task-123', '--phase', 'inner']),
    {
      baseRef: null,
      phase: 'inner',
      planOnly: false,
      snapshotId: 'task-123',
      includeHeavy: false,
      executionGroup: 'all', reuseBuild: false, noBuild: false
    }
  );
  assert.deepEqual(
    parseArguments(['--base', 'abc123', '--include-heavy', '--phase', 'merge']),
    {
      baseRef: 'abc123',
      phase: 'merge',
      planOnly: false,
      snapshotId: null,
      includeHeavy: true,
      executionGroup: 'all', reuseBuild: false, noBuild: false
    }
  );
  assert.throws(() => parseArguments([]), /--base/);
  assert.throws(() => parseArguments(['--base']), /--base/);
  assert.throws(
    () => parseArguments(['--base', 'abc123', '--snapshot', 'task-123']),
    /只能选择一种/
  );
  assert.throws(
    () => parseArguments(['--base', 'abc123', '--phase', 'unknown']),
    /--phase/
  );
  assert.throws(() => parseArguments(['--unknown']), /未知参数/);
});

test('Git 任务基线收集提交、暂存、未暂存和未跟踪变更并排除本地噪声', async () => {
  const repository = await mkdtemp(path.join(os.tmpdir(), 'fullnet-affected-'));
  const runGit = async args =>
    execFileAsync('git', args, { cwd: repository, encoding: 'utf8' });

  try {
    await runGit(['init']);
    await runGit(['config', 'user.email', 'tests@fullnet.local']);
    await runGit(['config', 'user.name', 'Full.NET Tests']);
    await mkdir(path.join(repository, 'docs'), { recursive: true });
    await writeFile(path.join(repository, 'docs', 'base.md'), 'base\n');
    await runGit(['add', '.']);
    await runGit(['commit', '-m', 'base']);
    const { stdout: baseRef } = await runGit(['rev-parse', 'HEAD']);

    const sourceDirectory = path.join(
      repository,
      'src',
      'Modules',
      'Full.NET.Modules.Auditing'
    );
    await mkdir(sourceDirectory, { recursive: true });
    await writeFile(path.join(sourceDirectory, 'Queries.cs'), 'committed\n');
    await runGit(['add', '.']);
    await runGit(['commit', '-m', 'module change']);

    await mkdir(path.join(repository, 'rules'), { recursive: true });
    await writeFile(path.join(repository, 'rules', 'quality.md'), 'staged\n');
    await runGit(['add', 'rules/quality.md']);
    await writeFile(path.join(repository, 'docs', 'base.md'), 'unstaged\n');
    await mkdir(path.join(repository, 'ui', 'admin'), { recursive: true });
    await writeFile(path.join(repository, 'ui', 'admin', 'new.ts'), 'untracked\n');
    await mkdir(path.join(repository, '.tmp'), { recursive: true });
    await mkdir(path.join(repository, '.cache'), { recursive: true });
    await writeFile(path.join(repository, '.tmp', 'ignored.txt'), 'noise\n');
    await writeFile(path.join(repository, '.cache', 'ignored.txt'), 'noise\n');

    const paths = await collectChangedPaths({
      baseRef: baseRef.trim(),
      cwd: repository
    });

    assert.deepEqual(paths, [
      'docs/base.md',
      'rules/quality.md',
      'src/Modules/Full.NET.Modules.Auditing/Queries.cs',
      'ui/admin/new.ts'
    ]);
  } finally {
    await rm(repository, { recursive: true, force: true });
  }
});

test('任务快照排除开始前未变化的脏文件并保留任务新增改动', async () => {
  const repository = await mkdtemp(path.join(os.tmpdir(), 'fullnet-snapshot-'));
  const runGit = async args =>
    execFileAsync('git', args, { cwd: repository, encoding: 'utf8' });

  try {
    await runGit(['init']);
    await runGit(['config', 'user.email', 'tests@fullnet.local']);
    await runGit(['config', 'user.name', 'Full.NET Tests']);
    await mkdir(path.join(repository, 'src'), { recursive: true });
    await writeFile(path.join(repository, 'src', 'existing.cs'), 'base\n');
    await runGit(['add', '.']);
    await runGit(['commit', '-m', 'base']);

    await writeFile(path.join(repository, 'src', 'existing.cs'), 'user work\n');
    const snapshot = await createTaskSnapshot({
      cwd: repository,
      id: 'feature-slice'
    });

    await mkdir(
      path.join(
        repository,
        'src',
        'Modules',
        'Full.NET.Modules.Settings'
      ),
      { recursive: true }
    );
    await writeFile(
      path.join(
        repository,
        'src',
        'Modules',
        'Full.NET.Modules.Settings',
        'Queries.cs'
      ),
      'task work\n'
    );

    assert.equal(snapshot.id, 'feature-slice');
    await assert.rejects(
      createTaskSnapshot({
        cwd: repository,
        id: 'feature-slice'
      }),
      /已存在/
    );
    assert.deepEqual(
      await collectChangedPaths({
        snapshotId: snapshot.id,
        cwd: repository
      }),
      ['src/Modules/Full.NET.Modules.Settings/Queries.cs']
    );

    await writeFile(
      path.join(repository, 'src', 'existing.cs'),
      'task content staged only\n'
    );
    await runGit(['add', 'src/existing.cs']);
    await writeFile(path.join(repository, 'src', 'existing.cs'), 'user work\n');
    assert.deepEqual(
      await collectChangedPaths({
        snapshotId: snapshot.id,
        cwd: repository
      }),
      [
        'src/Modules/Full.NET.Modules.Settings/Queries.cs',
        'src/existing.cs'
      ]
    );

    await writeFile(
      path.join(repository, 'src', 'existing.cs'),
      'user work changed by task\n'
    );
    assert.deepEqual(
      await collectChangedPaths({
        snapshotId: snapshot.id,
        cwd: repository
      }),
      [
        'src/Modules/Full.NET.Modules.Settings/Queries.cs',
        'src/existing.cs'
      ]
    );
  } finally {
    await rm(repository, { recursive: true, force: true });
  }
});

test('聚焦执行参数使用发现数门槛、双库过滤器和独立 TRX', () => {
  const args = argumentsForFocused(
    classifyChangedPaths([
      'src/Modules/Full.NET.Modules.Auditing/Persistence/Queries.cs'
    ]).targets[0],
    6
  );

  assert.ok(args[0].endsWith('Full.NET.IntegrationTests.dll'));
  assert.deepEqual(
    args.slice(args.indexOf('--filter'), args.indexOf('--filter') + 2),
    ['--filter', 'FullyQualifiedName~AuditingApi']
  );
  assert.deepEqual(
    args.slice(
      args.indexOf('--minimum-expected-tests'),
      args.indexOf('--minimum-expected-tests') + 2
    ),
    ['--minimum-expected-tests', '6']
  );
  assert.ok(args.includes('--report-trx'));
  assert.ok(args.includes('Full.NET.IntegrationTests-affected-auditing.trx'));
  assert.deepEqual(
    args.slice(args.indexOf('--timeout'), args.indexOf('--timeout') + 2),
    ['--timeout', '30m']
  );
  const large = argumentsForFocused(
    {
      kind: 'filter',
      name: 'Identity',
      filter: 'FullyQualifiedName~Identity'
    },
    103
  );
  assert.deepEqual(
    large.slice(large.indexOf('--timeout'), large.indexOf('--timeout') + 2),
    ['--timeout', '52m']
  );
  assert.throws(
    () => argumentsForFocused({ kind: 'shard' }, 6),
    /filter/
  );
  assert.throws(
    () => argumentsForFocused(
      {
        kind: 'filter',
        name: 'Auditing',
        filter: 'FullyQualifiedName~AuditingApi'
      },
      0
    ),
    /发现数/
  );
});


test('任务快照 CLI 接受 pnpm 分隔符并拒绝多个任务标识', async () => {
  const repository = await mkdtemp(path.join(os.tmpdir(), 'fullnet-snapshot-cli-'));
  const script = path.resolve('scripts/testing/create-task-snapshot.mjs');
  try {
    await execFileAsync('git', ['init'], { cwd: repository });
    await execFileAsync('git', ['-c', 'user.email=tests@fullnet.local', '-c', 'user.name=Full.NET Tests',
      'commit', '--allow-empty', '-m', 'base'], { cwd: repository });
    for (const [id, args] of [['with-separator', ['--', 'with-separator']], ['direct-id', ['direct-id']]]) {
      const result = await execFileAsync(process.execPath, [script, ...args], { cwd: repository, encoding: 'utf8' });
      assert.ok(result.stdout.includes(id));
      assert.deepEqual(await collectChangedPaths({ cwd: repository, snapshotId: id }), []);
    }
    await assert.rejects(execFileAsync(process.execPath, [script, '--', 'first', 'second'],
      { cwd: repository, encoding: 'utf8' }), error => error.code === 1 && /用法/u.test(error.stderr));
  } finally {
    await rm(repository, { recursive: true, force: true });
  }
});
