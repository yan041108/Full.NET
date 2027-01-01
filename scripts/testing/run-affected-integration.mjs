import { execFile, spawn } from 'node:child_process';
import {
  mkdir,
  readFile,
  readdir,
  writeFile
} from 'node:fs/promises';
import path from 'node:path';
import { promisify } from 'node:util';
import { pathToFileURL } from 'node:url';

import { argumentsFor } from './run-integration-shard.mjs';
import { loadTestMatrix } from './run-dotnet-test-suite.mjs';
import { prepareTestBuild } from './test-build-reuse.mjs';
import { enterHeavyTestPhase, testRunEnvironment, withTestRun } from './test-run-context.mjs';
import { prepareMessagingShardHosts } from './messaging-shard-hosts.mjs';

const execFileAsync = promisify(execFile);
const testMatrix = loadTestMatrix();
const assembly = testMatrix.integration.assembly;
const migrationSelections = testMatrix.integration.migrationSelections ?? {};
const additionalMigrationSelections = testMatrix.integration.additionalMigrationSelections;
const additionalMigrationProviders = ['PostgreSql', 'Oracle'];
const smokeFilter = testMatrix.integration.shards.smoke.filter;
const nativeAotIntegrationFilter =
  testMatrix.nativeAotIntegration?.filter
  ?? 'FullyQualifiedName~Full.NET.IntegrationTests.NativeAot';
const identityFilter =
  'FullyQualifiedName~Full.NET.IntegrationTests.Api.IdentityApi'
  + '|FullyQualifiedName~Full.NET.IntegrationTests.Identity.TotpStrongReauthTests'
  + '|FullyQualifiedName~Full.NET.IntegrationTests.Identity.AccountChallengeDeliveryJournalTests'
  + '|FullyQualifiedName~Full.NET.IntegrationTests.Identity.AccountChallengeReconciliationTests';
const tenancyFilter =
  'FullyQualifiedName~Full.NET.IntegrationTests.Api.TenancyApi';
const codeGenerationFilter =
  'FullyQualifiedName~Full.NET.IntegrationTests.Api.CodeGenerationApi'
  + '|FullyQualifiedName~Full.NET.IntegrationTests.CodeGeneration.';
const importExportFilter =
  'FullyQualifiedName~ImportExportApi|FullyQualifiedName~ImportExportWorkerApi'
  + '|FullyQualifiedName~Full.NET.IntegrationTests.ImportExport.';
const aiFilter = 'FullyQualifiedName~Full.NET.IntegrationTests.Ai.';
const reportingFilter = 'FullyQualifiedName~Full.NET.IntegrationTests.Reporting.';
const printingFilter = 'FullyQualifiedName~Full.NET.IntegrationTests.Printing.';
const filesFilter =
  'FullyQualifiedName~FilesApi|FullyQualifiedName~Full.NET.IntegrationTests.Files.';
// 预览领取与租约由模块持久化夹具验证，不能仅选择 HTTP API。
const documentFilter =
  'FullyQualifiedName~DocumentApi|FullyQualifiedName~Full.NET.IntegrationTests.Document.';
const notificationsFilter =
  // 外部凭据专项与正式完整分片保持一致；本机受控 SMTP 用例仍属于默认模块验收。
  '(FullyQualifiedName~NotificationsApi|FullyQualifiedName~Full.NET.IntegrationTests.Notifications.)'
  + '&TestCategory!=ExternalSmtp&TestCategory!=ExternalAliyunSms';
const outboxFilter =
  'FullyQualifiedName~Full.NET.IntegrationTests.Messaging.MessagingOutbox'
  + '|FullyQualifiedName~Full.NET.IntegrationTests.Messaging.OutboxRecoveryTests';
const mergeDeferredShardNames = new Set(['messaging-heavy']);

const focusedModules = new Set([
  'EnterpriseRequest',
  'Ai',
  'Auditing',
  'Calendar',
  'CodeGeneration',
  'DataApproval',
  'Document',
  'Files',
  'Growth',
  'Mall',
  'Points',
  'ImportExport',
  'Jobs',
  'Notifications',
  'ObservabilityAdmin',
  'Organization',
  'Regions',
  'Reporting',
  'Printing',
  'SerialNumbers',
  'Settings',
  'Workflow'
]);

const integrationModules = [
  ...focusedModules,
  'Identity',
  'Tenancy',
  'CodeGeneration',
  'Caching',
  'Realtime',
  'Seeding',
  'Data'
].sort((left, right) => right.length - left.length);

const noIntegrationPrefixes = [
  '.agents/',
  '.github/',
  'benchmarks/',
  'docs/',
  'rules/',
  'ui/',
  'apps/',
  'clients/',
  'tests/Full.NET.ArchitectureTests/',
  'tests/Full.NET.CompatibilityTests/',
  'tests/Full.NET.UnitTests/'
];

const noIntegrationFiles = new Set([
  'AGENTS.md',
  'README.md'
]);

const localNoisePrefixes = [
  '.cache/',
  '.tmp/',
  'BenchmarkDotNet.Artifacts/'
];

const phases = new Set(['inner', 'slice', 'merge']);
const immediateTargetNames = new Set([
  'Caching',
  'CodeGeneration',
  'Data',
  'Growth',
  'Mall',
  'Points',
  'Identity',
  'Outbox',
  'logging-kafka',
  'logging-request-kafka',
  'logging-route-comparison',
  'logging-secret-boundary',
  'logging-metrics',
  'auditing-coordinator-faults',
  'auditing-metrics',
  'Realtime',
  'Seeding',
  'Tenancy',
  'native-aot',
  'client-openapi-snapshot',
  'integration-matrix',
  'integration-tooling',
  'sdk-package',
  'migrations',
  'smoke'
]);
const estimatedTargetSeconds =
  testMatrix.integration.feedback.targetEstimatedSeconds;
const defaultFocusedEstimateSeconds =
  testMatrix.integration.feedback.defaultFocusedEstimateSeconds;
const sliceBudgetSeconds =
  testMatrix.integration.feedback.sliceBudgetSeconds;
const snapshotHashConcurrency = 8;

function normalizePath(filePath) {
  return filePath.replaceAll('\\', '/').replace(/^\.\/+/, '');
}

function isLocalNoise(filePath) {
  return localNoisePrefixes.some(prefix => filePath.startsWith(prefix))
    || /^src\/Hosts\/[^/]+\/App_Data(?:\/|$)/.test(filePath);
}

function moduleFromSourcePath(filePath) {
  const match = /^src\/Modules\/Full\.NET\.Modules\.([^/]+)/.exec(filePath);
  return match?.[1]?.split('.')[0] ?? null;
}

function moduleFromIntegrationPath(filePath) {
  if (filePath ===
      'tests/Full.NET.IntegrationTests/Api/OpenApiHostUsersContractAssertions.cs') {
    return 'Identity';
  }

  const apiMatch =
    /^tests\/Full\.NET\.IntegrationTests\/Api\/([A-Za-z]+)Api(?:MySql|SqlServer)Tests\.cs$/
      .exec(filePath);
  if (apiMatch) {
    // Worker 是导入模块的运行角色，不能被误判为未登记的新模块后回退到 Smoke。
    return apiMatch[1] === 'ImportExportWorker' ? 'ImportExport' : apiMatch[1];
  }

  if (filePath.startsWith('tests/Full.NET.IntegrationTests/Api/')) {
    const fileName = path.posix.basename(filePath);
    const moduleName = integrationModules.find(name =>
      fileName.includes(name)
    );
    if (moduleName) {
      return moduleName;
    }
  }

  const assertionMatch =
    /^tests\/Full\.NET\.IntegrationTests\/([A-Za-z]+)\//.exec(filePath);
  return assertionMatch?.[1] ?? null;
}

function filterTarget(name, filter = `FullyQualifiedName~${name}Api`) {
  return { kind: 'filter', name, filter };
}

function addMessagingHeavyTarget(targets) {
  addTarget(targets, { kind: 'shard', name: 'messaging-heavy' });
}

function addLoggingKafkaTarget(targets) {
  addTarget(targets, { kind: 'shard', name: 'logging-kafka' });
}

function isMessagingHeavyIntegrationPath(filePath) {
  return /KafkaCapacity|KafkaOutbox|CdcDebezium|EventDelivery|KafkaReplay|KafkaFailure|KafkaSubscription|BinlogShadow|CdcShadow|CdcCrash/i
    .test(path.posix.basename(filePath));
}

function classifyMessagingPath(filePath, targets) {
  if (filePath.startsWith('deploy/messaging/')) {
    addMessagingHeavyTarget(targets);
    return 'Messaging 部署模板';
  }
  if (filePath.startsWith('tests/performance/kafka-capacity')) {
    addMessagingHeavyTarget(targets);
    return 'Kafka 容量 workflow 契约';
  }
  return null;
}

function addTarget(targets, target) {
  targets.set(`${target.kind}:${target.name}`, target);
}

function addModuleTarget(targets, moduleName) {
  if (moduleName === 'Mall') {
    addTarget(targets, filterTarget('Mall', 'FullyQualifiedName~Full.NET.IntegrationTests.Mall.'));
    return;
  }
  if (moduleName === 'Growth' || moduleName === 'Points') {
    // 组合的宿主权限与 OpenAPI 用例在 PointsApiTests，跨模块投递由 Growth 数据夹具覆盖。
    const filter = moduleName === 'Growth'
      ? 'FullyQualifiedName~Full.NET.IntegrationTests.Growth.|FullyQualifiedName~Full.NET.IntegrationTests.Points.PointsApiTests'
      : 'FullyQualifiedName~Full.NET.IntegrationTests.Points.|FullyQualifiedName~Full.NET.IntegrationTests.Growth.CheckinFlowTests'
        + '|FullyQualifiedName~Full.NET.IntegrationTests.Growth.ReferralInstallmentTests';
    addTarget(targets, filterTarget(moduleName, filter));
    return;
  }
  if (moduleName === 'EnterpriseRequest') {
    addTarget(targets, filterTarget(moduleName, testMatrix.integration.shards['enterprise-sample'].filter));
    return;
  }
  if (moduleName === 'DataApproval') {
    addTarget(targets, { kind: 'shard', name: 'smoke' });
    return;
  }
  if (moduleName === 'Identity') {
    addTarget(targets, filterTarget('Identity', identityFilter));
    return;
  }
  if (moduleName === 'Tenancy') {
    addTarget(targets, filterTarget('Tenancy', tenancyFilter));
    return;
  }
  if (moduleName === 'CodeGeneration') {
    addTarget(targets, filterTarget('CodeGeneration', codeGenerationFilter));
    return;
  }
  if (moduleName === 'ImportExport') {
    addTarget(targets, filterTarget('ImportExport', importExportFilter));
    return;
  }
  if (moduleName === 'Ai') {
    addTarget(targets, filterTarget('Ai', aiFilter));
    return;
  }
  if (moduleName === 'Reporting') {
    addTarget(targets, filterTarget('Reporting', reportingFilter));
    return;
  }
  if (moduleName === 'Printing') {
    addTarget(targets, filterTarget('Printing', printingFilter));
    return;
  }
  if (moduleName === 'Files') {
    addTarget(targets, filterTarget('Files', filesFilter));
    return;
  }
  if (moduleName === 'Document') {
    addTarget(targets, filterTarget('Document', documentFilter));
    return;
  }
  if (moduleName === 'Notifications') {
    addTarget(targets, filterTarget('Notifications', notificationsFilter));
    return;
  }
  if (moduleName === 'ObservabilityAdmin') {
    // 时间线的真实 ES 用例位于模块目录，不遵循历史 Api 夹具类名。
    addTarget(targets, filterTarget('ObservabilityAdmin',
      'FullyQualifiedName~ObservabilityAdminApi|FullyQualifiedName~Full.NET.IntegrationTests.ObservabilityAdmin.'));
    return;
  }
  addTarget(targets, filterTarget(moduleName));
}

function applyInnerProviderFilter(filter) {
  return `(${filter})&FullyQualifiedName~MySql`;
}

function narrowToInnerProvider(target) {
  if (target.provider) return target;
  // 这些测试的提供程序来自 MSTest DataRow，显示名含提供程序，方法全名不含。
  if (['Growth', 'Points', 'migration-400', 'migration-401', 'migration-402', 'migration-403', 'migration-404', 'migration-405', 'migration-406', 'migration-407', 'migration-408', 'migration-409', 'migration-410', 'migration-411', 'migration-412', 'migration-413', 'migration-414', 'migration-415', 'migration-416', 'migration-418', 'migration-419', 'migration-420', 'migration-421', 'migration-422', 'migration-423', 'migration-424', 'migration-425', 'migration-426', 'migration-427', 'migration-428', 'migration-429', 'migration-430', 'migration-431', 'migration-432', 'migration-433', 'migration-434', 'migration-436', 'migration-437', 'migration-438', 'Mall'].includes(target.name)) {
    return { ...target, filter: `(${target.filter})&Name~MySql` };
  }

  if (target.kind === 'shard' && target.name === 'smoke') {
    return filterTarget('smoke', applyInnerProviderFilter(smokeFilter));
  }

  if (target.kind === 'filter' && target.filter) {
    return {
      ...target,
      filter: applyInnerProviderFilter(target.filter)
    };
  }

  return target;
}

function migrationDetails(filePath) {
  const match =
    /^src\/BuildingBlocks\/Full\.NET\.Migrations\.DbUp\/Migrations\/(MySql|SqlServer|PostgreSql|Oracle)\/(\d+)_([A-Za-z0-9]+)\.sql$/i
      .exec(filePath);
  if (!match) {
    return null;
  }

  const [, provider, number, name] = match;
  return {
    provider: additionalMigrationProviders.find(value => value.toLowerCase() === provider.toLowerCase()),
    moduleName: integrationModules.find(module => name.startsWith(module))
      ?? null,
    number
  };
}

function additionalMigrationTarget(filePath, migration) {
  const baseline = /^src\/BuildingBlocks\/Full\.NET\.Migrations\.DbUp\/(?:Baselines\/(PostgreSql|Oracle)\.sql|BaselineRepairs\/(PostgreSql|Oracle)\/(\d+)_\w+\.sql)$/u.exec(filePath);
  const provider = migration?.provider ?? baseline?.[1] ?? baseline?.[2];
  if (!provider) return null;

  const key = migration?.number ?? (baseline[3] ? `${provider}/${baseline[3]}` : 'baseline');
  // 新库从冻结基线启动。未登记专项时，完整初始化用例负责执行当前增量并检查重跑。
  const filter = migrationSelections[key]?.filter ?? additionalMigrationSelections[key] ?? additionalMigrationSelections.baseline;
  return { ...filterTarget(`migration-${key.replace(`${provider}/`, 'repair-')}-${provider}`, `(${filter})&Name~${provider}`), provider };
}

function classifyBuildingBlock(filePath, targets) {
  if (/^src\/BuildingBlocks\/Full\.NET\.Hosting\/Observability\/(?:ServiceDefaultsExtensions|FullNetAsyncLogMonitor|FullNetLoggingMonitors|LoggingResourceMetadata|FullNetBoundedAsyncSink|FullNetLoggingPipelineSink)\.cs$/u.test(filePath)) {
    addTarget(targets, { kind: 'shard', name: 'logging-metrics' });
    if (filePath.endsWith('/ServiceDefaultsExtensions.cs'))
      addTarget(targets, { kind: 'shard', name: 'auditing-metrics' });
    addTarget(targets, { kind: 'shard', name: 'smoke' });
    return '宿主日志指标与共享注册';
  }
  const migration = migrationDetails(filePath);
  const additionalTarget = additionalMigrationTarget(filePath, migration);
  if (additionalTarget) {
    addTarget(targets, additionalTarget);
    return `新增数据库提供程序迁移 ${additionalTarget.name}`;
  }
  if (migration) {
    const registered = migrationSelections[migration.number];
    if (registered?.filter) {
      addTarget(
        targets,
        filterTarget(`migration-${migration.number}`, registered.filter)
      );
    } else {
      addTarget(targets, { kind: 'shard', name: 'migrations' });
    }
    if (migration.moduleName) {
      addModuleTarget(targets, migration.moduleName);
    }
    return registered
      ? `已登记迁移恢复集 ${migration.number}`
      : `未登记迁移 ${migration.number} 安全降级`;
  }
  if (/Full\.NET\.Migrations|\/Migrations\./.test(filePath)) {
    addTarget(targets, { kind: 'shard', name: 'migrations' });
    return '迁移基础设施';
  }
  if (/Outbox/i.test(filePath)) {
    addTarget(
      targets,
      filterTarget('Outbox', outboxFilter)
    );
    return 'Outbox 基础设施';
  }
  if (/Full\.NET\.Messaging\.Kafka/.test(filePath)) {
    addTarget(
      targets,
      filterTarget('Outbox', outboxFilter)
    );
    addMessagingHeavyTarget(targets);
    return 'Kafka 消息基础设施';
  }
  if (/Full\.NET\.Caching/.test(filePath)) {
    addTarget(
      targets,
      filterTarget('Caching', 'FullyQualifiedName~Caching')
    );
    return '缓存基础设施';
  }
  if (/Full\.NET\.Realtime/.test(filePath)) {
    addTarget(
      targets,
      filterTarget('Realtime', 'FullyQualifiedName~Realtime')
    );
    return '实时基础设施';
  }
  if (/Full\.NET\.Seeding/.test(filePath)) {
    addTarget(
      targets,
      filterTarget('Seeding', 'FullyQualifiedName~Seeding')
    );
    return '播种基础设施';
  }
  if (/Full\.NET\.Data\.CodeGeneration/.test(filePath)) {
    addTarget(
      targets,
      filterTarget('CodeGeneration', codeGenerationFilter)
    );
    return '代码生成基础设施';
  }
  addTarget(targets, { kind: 'shard', name: 'smoke' });
  return '共享 BuildingBlock';
}

function classifyIntegrationPath(filePath, targets) {
  if (filePath === 'tests/Full.NET.IntegrationTests/Api/PerformanceApiTests.cs'
    || filePath === 'tests/Full.NET.IntegrationTests/Api/PerformanceFollowupAssertions.cs') {
    addTarget(targets, filterTarget('performance-remediation',
      'FullyQualifiedName~PerformanceApiSqlServerTests|FullyQualifiedName~PerformanceApiMySqlTests'));
    return '性能修复同场景双库 Integration';
  }
  if (filePath === 'tests/Full.NET.IntegrationTests/Observability/AuditB1MetricsPipelineTests.cs') {
    addTarget(targets, { kind: 'shard', name: 'auditing-metrics' });
    return 'B1 真实指标导出与正式告警 Integration';
  }
  if (filePath === 'tests/Full.NET.IntegrationTests/Auditing/AuditingCoordinatorFaultTests.cs') {
    addTarget(targets, { kind: 'shard', name: 'auditing-coordinator-faults' });
    return 'B1 协调器双库整队列故障 Integration';
  }
  if (filePath === 'tests/Full.NET.IntegrationTests/Observability/HostLoggingMetricsPipelineTests.cs') {
    addTarget(targets, { kind: 'shard', name: 'logging-metrics' });
    return '宿主真实指标与告警 Integration';
  }
  const migrationRecovery = filePath.match(
    /^tests\/Full\.NET\.IntegrationTests\/Migrations\/Migration(\d{3})[A-Za-z0-9]*Tests\.cs$/i
  );
  if (migrationRecovery) {
    const number = migrationRecovery[1];
    const registered = migrationSelections[number];
    if (registered?.filter) {
      addTarget(
        targets,
        filterTarget(`migration-${number}`, registered.filter)
      );
      return `迁移 ${number} 聚焦恢复 Integration`;
    }
  }
  if (filePath.startsWith('tests/Full.NET.IntegrationTests/Migrations/')) {
    addTarget(targets, { kind: 'shard', name: 'migrations' });
    return '迁移 Integration';
  }
  if (
    filePath === 'tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj'
    || filePath === 'tests/Full.NET.IntegrationTests/MSTestSettings.cs'
    || filePath === 'tests/Full.NET.IntegrationTests/SharedDatabaseFixture.cs'
    || filePath === 'tests/Full.NET.IntegrationTests/OwnedTestDatabases.cs'
    || filePath === 'tests/Full.NET.IntegrationTests/ApiSchemaTemplate.cs'
    || filePath === 'tests/Full.NET.IntegrationTests/Api/FullNetApiFactory.cs'
  ) {
    addTarget(targets, { kind: 'shard', name: 'smoke' });
    if (['SharedDatabaseFixture.cs', 'OwnedTestDatabases.cs', 'ApiSchemaTemplate.cs']
      .some(name => filePath === `tests/Full.NET.IntegrationTests/${name}`)) {
      addTarget(targets, { kind: 'shard', name: 'migrations' });
    }
    return 'Integration 共享夹具';
  }

  if (filePath.startsWith('tests/Full.NET.IntegrationTests/NativeAot/')) {
    addTarget(
      targets,
      filterTarget('native-aot', nativeAotIntegrationFilter)
    );
    return 'Native AOT 外部进程 Integration';
  }

  if (filePath ===
      'tests/Full.NET.IntegrationTests/Api/OpenApiPilotContractAssertions.cs') {
    for (const moduleName of ['Identity', 'Files', 'Settings']) {
      addModuleTarget(targets, moduleName);
    }
    return '客户端生成试点共享 OpenAPI 断言';
  }

  if (/^tests\/Full\.NET\.IntegrationTests\/Api\/OpenApi(?:ClientSnapshotContractAssertions|DocumentationApi(?:MySql|SqlServer)Tests)\.cs$/u
    .test(filePath)) {
    addTarget(
      targets,
      filterTarget(
        'client-openapi-snapshot',
        'FullyQualifiedName~OpenApiDocumentationApi'
      )
    );
    return '客户端规范快照 OpenAPI 契约';
  }

  const moduleName = moduleFromIntegrationPath(filePath);
  if (moduleName === 'Messaging') {
    if (path.posix.basename(filePath) === 'KafkaLogSecretBoundaryTests.cs') {
      addTarget(targets, { kind: 'shard', name: 'logging-secret-boundary' });
      return '日志秘密跨出口 Integration';
    }
    if (path.posix.basename(filePath) === 'KafkaLogTlsFixture.cs') {
      addLoggingKafkaTarget(targets);
      return '日志 TLS 共享夹具 Integration';
    }
    if (path.posix.basename(filePath) === 'LiveCollectorCriBridge.cs') {
      for (const name of ['logging-request-kafka', 'logging-route-comparison']) {
        addTarget(targets, { kind: 'shard', name });
      }
      return '日志实时 CRI 共享夹具 Integration';
    }
    if (['KafkaLogRouteComparisonTests.cs', 'LoggingRequestCaseProcess.cs'].includes(path.posix.basename(filePath))) {
      addTarget(targets, { kind: 'shard', name: 'logging-route-comparison' });
      return '日志路线隔离比较 Integration';
    }
    if (['KafkaRequestElasticsearchFixture.cs', 'KafkaRequestConsumerProcess.cs', 'KafkaRequestCollectorFixture.cs'].includes(path.posix.basename(filePath))) {
      for (const name of ['logging-request-kafka', 'logging-route-comparison', 'logging-secret-boundary']) {
        addTarget(targets, { kind: 'shard', name });
      }
      return '日志链路共享夹具 Integration';
    }
    if (['KafkaLogRequestLatencyTests.cs', 'KafkaCollectorRequestReplayTests.cs'].includes(path.posix.basename(filePath))) {
      addTarget(targets, { kind: 'shard', name: 'logging-request-kafka' });
      return '日志 Kafka 请求基准 Integration';
    }
    if (/^KafkaLog(?:Consumer|Delivery)/u.test(path.posix.basename(filePath))) {
      addLoggingKafkaTarget(targets);
      return '日志 Kafka Integration';
    }
    if (isMessagingHeavyIntegrationPath(filePath)) {
      addMessagingHeavyTarget(targets);
      return 'Messaging 重测 Integration';
    }
    if (!filePath.endsWith('.cs')) {
      return 'Messaging 非测试资产';
    }
    addTarget(
      targets,
      filterTarget('Outbox', outboxFilter)
    );
    return 'Outbox Integration';
  }
  if (
    focusedModules.has(moduleName)
    || moduleName === 'Identity'
    || moduleName === 'Tenancy'
  ) {
    addModuleTarget(targets, moduleName);
    return `模块 Integration：${moduleName}`;
  }
  if (
    ['Caching', 'CodeGeneration', 'Realtime', 'Seeding', 'Data']
      .includes(moduleName)
  ) {
    if (moduleName === 'CodeGeneration') {
      addModuleTarget(targets, moduleName);
    } else if (moduleName === 'Data') {
      // 使用目录对应的完整命名空间，避免 metadata 等方法名误选 Native 进程用例。
      addTarget(targets, filterTarget('Data', 'FullyQualifiedName~Full.NET.IntegrationTests.Data.'));
    } else {
      addTarget(
        targets,
        filterTarget(moduleName, `FullyQualifiedName~${moduleName}`)
      );
    }
    return `基础设施 Integration：${moduleName}`;
  }

  addTarget(targets, { kind: 'shard', name: 'smoke' });
  return '未登记 Integration 路径';
}

export function classifyChangedPaths(paths) {
  const normalizedPaths = [...new Set(paths.map(normalizePath))]
    .filter(Boolean);
  const targets = new Map();
  const reasons = [];

  for (const filePath of normalizedPaths) {
    if (isLocalNoise(filePath)) {
      continue;
    }
    if (/^packages\/integration-sdk\/(?:src\/|package\.json$|tsconfig\.json$)/u.test(filePath) || filePath.startsWith('tests/integration-sdk/')
      || filePath === 'tests/integration-sdk.test.mjs' || filePath === 'contracts/webhooks/workflow-instance-completed-v1.schema.json'
      || filePath === 'scripts/openapi/generate-integration-sdk.mjs' || filePath === 'scripts/testing/run-integration-sdk-package.mjs'
      || /^tests\/Full\.NET\.IntegrationTests\/Api\/IntegrationSdkPackageTests(?:\.[A-Za-z]+)?\.cs$/u.test(filePath)) {
      addTarget(targets, { kind: 'tooling', name: 'sdk-package' });
      reasons.push(`SDK 独立安装验收：${filePath}`);
      continue;
    }
    if (filePath === 'deploy/observability/otel-collector-values.yaml'
      || filePath === 'deploy/observability/prometheus-rules.yaml'
      || filePath === 'eng/testing/otel-collector-config-test.mjs') {
      addTarget(targets, { kind: 'shard', name: 'logging-metrics' });
      addTarget(targets, { kind: 'shard', name: 'auditing-metrics' });
      reasons.push(`Collector 指标配置：${filePath}`);
      continue;
    }

    // 样例是生成应用的真实消费者，目录不在 src/Modules 下仍必须验证业务影响。
    if (/^samples\/enterprise-request\/(?:src\/|schema\.json$|integration-target\.json$)/u.test(filePath)) {
      addModuleTarget(targets, 'EnterpriseRequest');
      reasons.push(`Enterprise 业务样例：${filePath}`);
      continue;
    }

    const messagingReason = classifyMessagingPath(filePath, targets);
    if (messagingReason) {
      reasons.push(`${messagingReason}：${filePath}`);
      continue;
    }

    if (
      filePath === 'package.json'
      || filePath === 'eng/testing/test-matrix.json'
      || filePath.startsWith('scripts/testing/')
      || filePath.startsWith('tests/testing/')
      || filePath === 'tests/governance/integration-test-feedback.test.mjs'
    ) {
      addTarget(targets, {
        kind: 'tooling',
        name: filePath === 'eng/testing/test-matrix.json'
          ? 'integration-matrix'
          : 'integration-tooling'
      });
      reasons.push(`Integration 工具链：${filePath}`);
      continue;
    }

    if (
      noIntegrationFiles.has(filePath)
      || noIntegrationPrefixes.some(prefix => filePath.startsWith(prefix))
    ) {
      continue;
    }

    const sourceModule = moduleFromSourcePath(filePath);
    if (sourceModule) {
      if (sourceModule === 'Auditing'
        && (filePath.endsWith('/AuditingModule.cs') || filePath.includes('/Features/WriteAuditBatch/')))
        addTarget(targets, { kind: 'shard', name: 'auditing-metrics' });
      if (
        focusedModules.has(sourceModule)
        || sourceModule === 'Identity'
        || sourceModule === 'Tenancy'
      ) {
        addModuleTarget(targets, sourceModule);
        reasons.push(`后端模块：${sourceModule}`);
      } else {
        addTarget(targets, { kind: 'shard', name: 'smoke' });
        reasons.push(`未登记后端模块使用 Smoke：${sourceModule}`);
      }
      continue;
    }

    if (filePath.startsWith('src/BuildingBlocks/')) {
      reasons.push(`${classifyBuildingBlock(filePath, targets)}：${filePath}`);
      continue;
    }

    if (filePath.startsWith('src/Hosts/Full.NET.Host.LogConsumer/')
      || filePath.startsWith('src/Platform/Full.NET.LogConsumer/')) {
      addLoggingKafkaTarget(targets);
      reasons.push(`日志消费者：${filePath}`);
      continue;
    }

    if (filePath.startsWith('src/Tools/Full.NET.CodeGeneration.Cli/')) {
      addTarget(
        targets,
        filterTarget('CodeGeneration', codeGenerationFilter)
      );
      reasons.push(`代码生成 CLI：${filePath}`);
      continue;
    }

    if (
      filePath.startsWith('src/Hosts/')
      || filePath.startsWith('src/Composition/')
    ) {
      if (/Outbox/i.test(filePath)) {
        addTarget(
          targets,
          filterTarget('Outbox', outboxFilter)
        );
        reasons.push(`Outbox 宿主：${filePath}`);
      } else {
        addTarget(targets, { kind: 'shard', name: 'smoke' });
        reasons.push(`共享宿主使用 Smoke：${filePath}`);
      }
      continue;
    }

    if (filePath.startsWith('tests/Full.NET.IntegrationTests/')) {
      reasons.push(`${classifyIntegrationPath(filePath, targets)}：${filePath}`);
      continue;
    }

    if (filePath.startsWith('src/')) {
      addTarget(targets, { kind: 'shard', name: 'smoke' });
      reasons.push(`未知服务端路径使用 Smoke：${filePath}`);
    }
  }

  const selectedTargets = [...targets.values()].sort((left, right) =>
    left.name.localeCompare(right.name)
  );
  if (selectedTargets.length === 0) {
    return {
      mode: 'none',
      targets: [],
      reasons: ['变更不影响 Integration']
    };
  }

  return {
    mode: selectedTargets.every(target => target.kind === 'tooling')
      ? 'tooling'
      : 'focused',
    targets: selectedTargets,
    reasons
  };
}

export function verifyFocusedDiscovery(tests, { phase = 'slice', provider } = {}) {
  if (tests.length === 0) {
    throw new Error('聚焦过滤器没有发现任何 Integration 测试。');
  }

  const identities = tests.map(test =>
    `${test.type?.typeName ?? ''} ${test.displayName ?? ''}`
  );
  if (provider) {
    if (identities.some(identity => !identity.toLowerCase().includes(provider.toLowerCase()))) {
      throw new Error(`聚焦测试发现了目标 ${provider} 之外的 Provider 用例。`);
    }
    return;
  }
  const requireSqlServer = phase !== 'inner';
  if (
    requireSqlServer
    && !identities.some(identity => /sqlserver|sql_server/i.test(identity))
  ) {
    throw new Error('聚焦测试缺少 SQL Server Provider 覆盖。');
  }
  if (!identities.some(identity => /mysql|my_sql/i.test(identity))) {
    throw new Error('聚焦测试缺少 MySQL Provider 覆盖。');
  }
}

function shouldRunNativeAotIntegrationTarget() {
  return process.platform === 'linux';
}

export function targetsForPhase(
  targets,
  phase,
  { includeHeavy = false } = {}
) {
  if (!phases.has(phase)) {
    throw new Error('验证阶段只支持 inner、slice 或 merge。');
  }

  if (phase === 'slice') {
    return [...targets];
  }
  if (phase === 'inner') {
    return targets
      .filter(target =>
        (immediateTargetNames.has(target.name)
          || target.name.startsWith('migration-'))
        && (target.name !== 'native-aot' || shouldRunNativeAotIntegrationTarget()))
      .map(narrowToInnerProvider);
  }

  const selected = new Map();
  for (const target of targets) {
    if (target.name === 'native-aot' && !shouldRunNativeAotIntegrationTarget()) {
      continue;
    }
    if (
      !includeHeavy
      && target.kind === 'shard'
      && mergeDeferredShardNames.has(target.name)
    ) {
      continue;
    }
    const mergeTarget = target.kind === 'shard' && target.name === 'smoke'
      ? filterTarget('smoke', smokeFilter)
      : target;
    addTarget(selected, mergeTarget);
  }
  if ([...selected.values()].some(target => target.kind !== 'tooling' && !target.provider)) {
    addTarget(selected, filterTarget('smoke', smokeFilter));
  }
  return [...selected.values()];
}

export function estimateSelectionSeconds(targets) {
  const names = [...new Set(targets.map(target => target.name))];
  const seconds = names.reduce(
    (total, name) =>
      total
      + (estimatedTargetSeconds[name] ?? defaultFocusedEstimateSeconds),
    0
  );
  return {
    seconds,
    exceedsSliceBudget: seconds > sliceBudgetSeconds
  };
}

// CI 将迁移恢复与模块验收分开运行；两个互补迁移分组覆盖原集合，保留每组双库发现门禁。
export function targetsForExecutionGroup(targets, group = 'all') {
  const isMigration = target => target.provider || target.name === 'migrations' || /^migration-\d+$/.test(target.name);
  if (group === 'all') return targets;
  // 普通模块 CI 没有原生产物；Native 由 API/Worker 专用发布工作流验收，不能混入后以跳过冒充通过。
  if (group === 'modules') return targets.filter(target => !isMigration(target) && target.name !== 'native-aot');
  if (group !== 'migrations-legacy' && group !== 'migrations-current') {
    throw new Error(`未知执行分组：${group}`);
  }
  const isLegacy = group === 'migrations-legacy';
  return targets.filter(isMigration).flatMap(target => {
    if (target.provider) return isLegacy ? [] : [target];
    if (target.name === 'migrations') {
      return [{
        kind: 'filter',
        name: group,
        filter: isLegacy
          ? 'FullyQualifiedName~Full.NET.IntegrationTests.Migrations.Migration0'
          : 'FullyQualifiedName~Full.NET.IntegrationTests.Migrations&FullyQualifiedName!~Full.NET.IntegrationTests.Migrations.Migration0'
      }];
    }
    return (Number(target.name.slice('migration-'.length)) < 100) === isLegacy ? [target] : [];
  });
}

function focusedTimeoutMinutes(discoveredCount) {
  // 双 worker 下按每用例约一分钟估算；30 分钟下限会截断 Identity 这类 100+ 聚焦集。
  return Math.max(30, Math.ceil(discoveredCount / 2));
}

function testIdentity(test) {
  return test.uid
    ?? [
      test.type?.namespace,
      test.type?.typeName,
      test.type?.methodName,
      test.displayName
    ].filter(Boolean).join('.');
}

export function combineFilterTargets(targets, discoveries, { phase = 'slice' } = {}) {
  const filterTargets = targets.filter(target => target.kind === 'filter');
  if (filterTargets.length === 0) {
    throw new Error('合并执行至少需要一个 filter 目标。');
  }

  const uniqueTests = new Map();
  for (const target of filterTargets) {
    const tests = discoveries.get(target.name) ?? [];
    verifyFocusedDiscovery(tests, { phase, provider: target.provider });
    for (const test of tests) {
      uniqueTests.set(testIdentity(test), test);
    }
  }

  return {
    filter: filterTargets.map(target => target.filter).join('|'),
    discoveredCount: uniqueTests.size,
    targetNames: filterTargets.map(target => target.name),
    tests: [...uniqueTests.values()]
  };
}

export function toolingVerificationScopes(targets) {
  const targetNames = new Set(targets.map(target => target.name));
  return targetNames.has('integration-matrix')
    ? ['tooling', 'partitions', 'governance']
    : ['tooling'];
}

export function parseArguments(args) {
  let baseRef = null;
  let snapshotId = null;
  let phase = 'slice';
  let planOnly = false;
  let includeHeavy = false;
  let executionGroup = 'all';
  let reuseBuild = false;
  let noBuild = false;

  for (let index = 0; index < args.length; index += 1) {
    const argument = args[index];
    // pnpm 传递脚本参数时保留分隔符，不应将其当作未知业务选项。
    if (argument === '--') {
      continue;
    }
    if (argument === '--plan') {
      planOnly = true;
      continue;
    }
    if (argument === '--reuse-build') { reuseBuild = true; continue; }
    if (argument === '--no-build') { noBuild = true; continue; }
    if (argument === '--include-heavy') {
      includeHeavy = true;
      continue;
    }
    if (argument === '--execution-group') {
      executionGroup = args[index + 1] ?? '';
      index += 1;
      continue;
    }
    if (argument === '--base') {
      baseRef = args[index + 1] ?? null;
      index += 1;
      continue;
    }
    if (argument.startsWith('--base=')) {
      baseRef = argument.slice('--base='.length);
      continue;
    }
    if (argument === '--snapshot') {
      snapshotId = args[index + 1] ?? null;
      index += 1;
      continue;
    }
    if (argument.startsWith('--snapshot=')) {
      snapshotId = argument.slice('--snapshot='.length);
      continue;
    }
    if (argument === '--phase') {
      phase = args[index + 1] ?? '';
      index += 1;
      continue;
    }
    if (argument.startsWith('--phase=')) {
      phase = argument.slice('--phase='.length);
      continue;
    }
    throw new Error(`未知参数：${argument}`);
  }

  if (baseRef && snapshotId) {
    throw new Error('--base 与 --snapshot 只能选择一种任务边界。');
  }
  if (!baseRef && !snapshotId) {
    throw new Error(
      '缺少 --base <task-base-sha> 或 --snapshot <task-id>；任务开始时先记录任务边界。'
    );
  }
  if (!phases.has(phase)) {
    throw new Error('--phase 只支持 inner、slice 或 merge。');
  }

  targetsForExecutionGroup([], executionGroup);
  if (reuseBuild && noBuild) throw new Error('--reuse-build 与 --no-build 不能同时使用。');
  return { baseRef, phase, planOnly, snapshotId, includeHeavy, executionGroup, reuseBuild, noBuild };
}

function lines(value) {
  return value
    .split(/\r?\n/)
    .map(item => normalizePath(item.trim()))
    .filter(Boolean);
}

async function git(args, cwd) {
  const { stdout } = await execFileAsync('git', args, {
    cwd,
    encoding: 'utf8',
    maxBuffer: 10 * 1024 * 1024
  });
  return stdout;
}

async function collectDirtyPaths(cwd) {
  const outputs = await Promise.all([
    git(['diff', '--cached', '--name-only', '--diff-filter=ACMRD'], cwd),
    git(['diff', '--name-only', '--diff-filter=ACMRD'], cwd),
    git(['ls-files', '--others', '--exclude-standard'], cwd)
  ]);
  return [...new Set(outputs.flatMap(lines))]
    .filter(filePath => !isLocalNoise(filePath))
    .sort();
}

async function worktreeHash(cwd, filePath) {
  try {
    return (
      await git(['hash-object', '--', filePath], cwd)
    ).trim() || null;
  } catch (error) {
    if (
      error.code === 'ENOENT'
      || /could not open|does not exist|outside repository/i.test(
        `${error.stderr ?? ''} ${error.message}`
      )
    ) {
      return null;
    }
    throw error;
  }
}

async function indexHashes(cwd, filePath) {
  const output = await git(['ls-files', '--stage', '--', filePath], cwd);
  return [...new Set(
    output
      .split(/\r?\n/)
      .filter(Boolean)
      .map(line => line.split(/\s+/)[1])
      .filter(Boolean)
  )].sort();
}

async function contentState(cwd, filePath) {
  const [worktreeHashValue, indexHashValues] = await Promise.all([
    worktreeHash(cwd, filePath),
    indexHashes(cwd, filePath)
  ]);
  return {
    worktreeHash: worktreeHashValue,
    indexHashes: indexHashValues
  };
}

export async function mapWithConcurrency(items, concurrency, mapper) {
  if (!Number.isInteger(concurrency) || concurrency <= 0) {
    throw new Error('并发数必须是正整数。');
  }

  const results = new Array(items.length);
  let nextIndex = 0;
  async function runWorker() {
    while (nextIndex < items.length) {
      const index = nextIndex;
      nextIndex += 1;
      results[index] = await mapper(items[index], index);
    }
  }

  const workerCount = Math.min(concurrency, items.length);
  await Promise.all(
    Array.from({ length: workerCount }, () => runWorker())
  );
  return results;
}

async function taskSnapshotDirectory(cwd) {
  const gitDirectory = (
    await git(['rev-parse', '--path-format=absolute', '--git-dir'], cwd)
  ).trim();
  return path.join(gitDirectory, 'fullnet-task-snapshots');
}

function validateSnapshotId(id) {
  if (!id || !/^[A-Za-z0-9._-]+$/.test(id)) {
    throw new Error('任务快照 ID 只能包含字母、数字、点、下划线和连字符。');
  }
  return id;
}

async function readTaskSnapshot({ cwd, id }) {
  const snapshotId = validateSnapshotId(id);
  const directory = await taskSnapshotDirectory(cwd);
  const content = await readFile(
    path.join(directory, `${snapshotId}.json`),
    'utf8'
  );
  return JSON.parse(content);
}

export async function createTaskSnapshot({
  cwd = process.cwd(),
  id = `task-${Date.now()}-${process.pid}`
} = {}) {
  const snapshotId = validateSnapshotId(id);
  const baseRef = (await git(['rev-parse', 'HEAD'], cwd)).trim();
  const dirtyPaths = await collectDirtyPaths(cwd);
  const files = Object.fromEntries(
    await mapWithConcurrency(
      dirtyPaths,
      snapshotHashConcurrency,
      async filePath => [
        filePath,
        await contentState(cwd, filePath)
      ]
    )
  );
  const snapshot = {
    schemaVersion: 2,
    id: snapshotId,
    baseRef,
    createdAt: new Date().toISOString(),
    files
  };
  const directory = await taskSnapshotDirectory(cwd);
  await mkdir(directory, { recursive: true });
  try {
    await writeFile(
      path.join(directory, `${snapshotId}.json`),
      `${JSON.stringify(snapshot, null, 2)}\n`,
      { encoding: 'utf8', flag: 'wx' }
    );
  } catch (error) {
    if (error.code === 'EEXIST') {
      throw new Error(
        `任务快照“${snapshotId}”已存在；请复用原边界或选择新 ID。`
      );
    }
    throw error;
  }
  return snapshot;
}

export async function collectChangedPaths({
  baseRef,
  snapshotId,
  cwd = process.cwd()
}) {
  let snapshot = null;
  if (snapshotId) {
    snapshot = await readTaskSnapshot({ cwd, id: snapshotId });
    if (snapshot.schemaVersion !== 2) {
      throw new Error(
        `任务快照“${snapshotId}”版本过旧；请使用新 ID 重新创建。`
      );
    }
    baseRef = snapshot.baseRef;
  }
  if (!baseRef) {
    throw new Error('收集变更时必须提供 baseRef 或 snapshotId。');
  }

  await git(['rev-parse', '--verify', `${baseRef}^{commit}`], cwd);
  const mergeBase = (
    await git(['merge-base', baseRef, 'HEAD'], cwd)
  ).trim();
  const outputs = await Promise.all([
    git(
      ['diff', '--name-only', '--diff-filter=ACMRD', `${mergeBase}...HEAD`],
      cwd
    ),
    git(['diff', '--cached', '--name-only', '--diff-filter=ACMRD'], cwd),
    git(['diff', '--name-only', '--diff-filter=ACMRD'], cwd),
    git(['ls-files', '--others', '--exclude-standard'], cwd)
  ]);

  const candidates = [...new Set(outputs.flatMap(lines))]
    .filter(filePath => !isLocalNoise(filePath))
    .sort();
  if (!snapshot) {
    return candidates;
  }

  const changed = await mapWithConcurrency(
    candidates,
    snapshotHashConcurrency,
    async filePath => {
      if (!Object.hasOwn(snapshot.files, filePath)) {
        return filePath;
      }
      const current = await contentState(cwd, filePath);
      const original = snapshot.files[filePath];
      const knownHashes = new Set([
        original.worktreeHash,
        ...original.indexHashes
      ]);
      const worktreeChanged =
        current.worktreeHash !== original.worktreeHash;
      const indexIntroducedNewContent = current.indexHashes.some(
        hash => !knownHashes.has(hash)
      );
      return worktreeChanged || indexIntroducedNewContent
        ? filePath
        : null;
    }
  );
  return changed.filter(Boolean);
}

export function argumentsForFocused(target, discoveredCount) {
  if (target.kind !== 'filter' || !target.name || !target.filter) {
    throw new Error('argumentsForFocused 只接受完整的 filter 目标。');
  }
  if (!Number.isInteger(discoveredCount) || discoveredCount <= 0) {
    throw new Error('聚焦测试发现数必须是正整数。');
  }

  return [
    assembly,
    '--no-ansi',
    '--progress',
    'off',
    '--filter',
    target.filter,
    '--minimum-expected-tests',
    String(discoveredCount),
    '--timeout',
    `${focusedTimeoutMinutes(discoveredCount)}m`,
    '--report-trx',
    '--report-trx-filename',
    `Full.NET.IntegrationTests-affected-${target.name.toLowerCase()}.trx`
  ];
}

function runProcess(command, args, cwd, env = testRunEnvironment()) {
  return new Promise((resolve, reject) => {
    const child = spawn(command, args, {
      cwd,
      env,
      stdio: 'inherit',
      shell: false
    });
    child.on('error', reject);
    child.on('exit', (code, signal) => {
      if (signal) {
        reject(new Error(`${command} 被信号 ${signal} 终止。`));
        return;
      }
      if (code !== 0) {
        reject(new Error(`${command} 退出码为 ${code ?? 'unknown'}。`));
        return;
      }
      resolve();
    });
  });
}

async function runIntegrationWithHosts(args, cwd, required) {
  const hosts = required ? await prepareMessagingShardHosts(cwd, testRunEnvironment()) : null;
  try { await runProcess('dotnet', args, cwd, hosts?.env ?? testRunEnvironment()); }
  finally { await hosts?.verify(); }
}

async function discover(filter, cwd) {
  const { stdout } = await execFileAsync(
    'dotnet',
    [
      assembly,
      '--list-tests',
      'json',
      '--filter',
      filter,
      '--no-ansi',
      '--progress',
      'off'
    ],
    {
      cwd,
      env: testRunEnvironment(),
      encoding: 'utf8',
      maxBuffer: 20 * 1024 * 1024
    }
  );
  return JSON.parse(stdout.trim()).tests;
}

function renderSelection(paths, selection, taskBoundary, phase, targets) {
  const estimate = estimateSelectionSeconds(targets);
  const output = [
    `Integration 任务边界：${taskBoundary}`,
    `变更文件：${paths.length}`,
    `本地模式：${selection.mode}`,
    `验证阶段：${phase}`,
    `受影响目标：${selection.targets.map(target => target.name).join(', ') || 'none'}`,
    `本阶段执行：${targets.map(target => target.name).join(', ') || 'none'}`,
    `预计耗时：约 ${Math.ceil(estimate.seconds / 60)} 分钟`
  ];
  if (estimate.exceedsSliceBudget) {
    output.push(
      `预算提示：预计超过 ${Math.ceil(sliceBudgetSeconds / 60)} 分钟，`
      + '请拆分切片或交给合并门禁执行。'
    );
  }
  for (const reason of selection.reasons) {
    output.push(`- ${reason}`);
  }
  output.push('本地通过即可验收；完整集合可按测试矩阵分批执行，CI 为可选回归。');
  return `${output.join('\n')}\n`;
}

async function runToolingTests(cwd) {
  const toolingDirectory = path.join(cwd, 'tests', 'testing');
  const toolingTests = (await readdir(toolingDirectory))
    .filter(fileName => fileName.endsWith('.test.mjs'))
    .map(fileName => path.join('tests', 'testing', fileName));
  await runProcess(
    process.execPath,
    [
      '--test',
      ...toolingTests,
      path.join('tests', 'governance', 'integration-test-feedback.test.mjs')
    ],
    cwd
  );
}

async function runMatrixVerification(cwd) {
  await runProcess(
    process.execPath,
    [path.join('scripts', 'testing', 'verify-integration-shards.mjs')],
    cwd
  );
  const governanceDirectory = path.join(cwd, 'tests', 'governance');
  const governanceTests = (await readdir(governanceDirectory))
    .filter(fileName => fileName.endsWith('.test.mjs'))
    .map(fileName => path.join('tests', 'governance', fileName));
  await runProcess(
    process.execPath,
    ['--test', ...governanceTests],
    cwd
  );
}

async function runCli(args, cwd = process.cwd()) {
  const {
    baseRef,
    phase,
    planOnly,
    snapshotId,
    includeHeavy,
    executionGroup,
    reuseBuild,
    noBuild
  } = parseArguments(args);
  const paths = await collectChangedPaths({ baseRef, snapshotId, cwd });
  if (paths.length === 0) {
    throw new Error(
      `任务边界 ${snapshotId ?? baseRef} 到当前工作区没有可验证变更。`
    );
  }

  const selection = classifyChangedPaths(paths);
  let executionTargets = targetsForExecutionGroup(targetsForPhase(selection.targets, phase, {
    includeHeavy
  }), executionGroup);
  process.stdout.write(
    renderSelection(
      paths,
      selection,
      snapshotId ?? baseRef,
      phase,
      executionTargets
    )
  );
  if (planOnly || selection.mode === 'none') {
    return;
  }

  // 独立 SDK 入口自行准备安装项目和资源准入，必须在通用测试上下文外执行，避免嵌套重型锁。
  if (executionTargets.some(target => target.kind === 'tooling' && target.name === 'sdk-package')) {
    await runProcess(process.execPath, ['scripts/testing/run-integration-sdk-package.mjs'], cwd, process.env);
    executionTargets = executionTargets.filter(target => target.name !== 'sdk-package');
    if (executionTargets.length === 0) return;
  }

  return withTestRun({ cwd }, async () => {
  const toolingTargets = executionTargets.filter(
    target => target.kind === 'tooling'
  );
  const toolingScopes = toolingVerificationScopes(toolingTargets);
  if (toolingTargets.length > 0) {
    await runToolingTests(cwd);
  }

  const integrationTargets = executionTargets.filter(
    target => target.kind !== 'tooling'
  );
  const requiresFreshIntegrationAssembly =
    integrationTargets.length > 0 || toolingScopes.includes('partitions');
  if (!requiresFreshIntegrationAssembly) {
    return;
  }

  const buildArgs = [
      'build',
      'tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj',
      '--configuration',
      'Release',
      '--no-restore',
      '--nologo'
    ];
  const buildResult = await prepareTestBuild({
    cwd, project: buildArgs[1], assembly, args: buildArgs,
    mode: noBuild ? 'verify' : reuseBuild ? 'reuse' : 'fresh',
    build: env => runProcess('dotnet', buildArgs, cwd, env)
  });
  process.stdout.write(buildResult.reused ? '构建输入和产物一致，复用 Integration Release。\n' : '已登记 Integration Release 构建。\n');

  if (toolingScopes.includes('partitions')) {
    await runMatrixVerification(cwd);
  }
  if (integrationTargets.length === 0) {
    return;
  }

  // 编译先使用可并行名额；实际访问共享数据库前转为重型独占，工作区锁始终保留。
  await enterHeavyTestPhase();

  const shardTargets = integrationTargets.filter(
    target => target.kind === 'shard'
  );
  for (const target of shardTargets) {
    if (target.kind === 'shard') {
      await runIntegrationWithHosts(argumentsFor(target.name), cwd, ['full', 'messaging-heavy'].includes(target.name));
    }
  }

  const filterTargets = integrationTargets.filter(
    target => target.kind === 'filter'
  );
  if (filterTargets.length > 0) {
    const discoveredEntries = await Promise.all(
      filterTargets.map(async target => [
        target.name,
        await discover(target.filter, cwd)
      ])
    );
    const combined = combineFilterTargets(
      filterTargets,
      new Map(discoveredEntries),
      { phase }
    );
    const providerNote = '已确认各目标要求的 Provider。';
    process.stdout.write(
      `${combined.targetNames.join(', ')} 聚焦发现：`
      + `${combined.discoveredCount} 项（UID 去重），${providerNote}\n`
    );
    await runIntegrationWithHosts(
      argumentsForFocused(
        {
          kind: 'filter',
          name: combined.targetNames.length === 1
            ? combined.targetNames[0]
            : 'combined',
          filter: combined.filter
        },
        combined.discoveredCount
      ),
      cwd,
      combined.filter.includes('MessagingMultiProcessRecoveryTests')
    );
  }
  });
}

if (
  process.argv[1]
  && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href
) {
  runCli(process.argv.slice(2)).catch(error => {
    process.stderr.write(`${error.message}\n`);
    process.exitCode = 1;
  });
}
