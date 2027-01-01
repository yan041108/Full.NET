import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const repositoryRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const contractPath = path.join(
  repositoryRoot,
  'contracts/openapi/jobs-host-definitions-v1.json'
);
const contractsSourcePath = path.join(
  repositoryRoot,
  'src/Modules/Full.NET.Modules.Jobs/Contracts/JobContracts.cs'
);
const definitionsEndpointPath = path.join(
  repositoryRoot,
  'src/Modules/Full.NET.Modules.Jobs/Features/ManageHostJobDefinitions/Endpoint.cs'
);
const executionsEndpointPath = path.join(
  repositoryRoot,
  'src/Modules/Full.NET.Modules.Jobs/Features/ManageHostJobExecutions/Endpoint.cs'
);
const schedulesEndpointPath = path.join(
  repositoryRoot,
  'src/Modules/Full.NET.Modules.Jobs/Features/ManageHostJobSchedules/Endpoint.cs'
);
const scheduleBatchContractsSourcePath = path.join(
  repositoryRoot,
  'src/Modules/Full.NET.Modules.Jobs/Contracts/HostJobScheduleBatchContracts.cs'
);
const healthEndpointPath = path.join(
  repositoryRoot,
  'src/Modules/Full.NET.Modules.Jobs/Features/ManageHostJobHealth/Endpoint.cs'
);

async function loadContract() {
  return JSON.parse(await readFile(contractPath, 'utf8'));
}

function isValidJobsPermission(permission) {
  if (/^jobs\.definitions\.(read|create|update|disable|enable|delete|trigger)$/u.test(permission)) {
    return true;
  }
  if (/^jobs\.executions\.(read|clear|cancel)$/u.test(permission) || permission === 'jobs.health.read' || permission === 'jobs.health.control') {
    return true;
  }
  return /^jobs\.schedules\.(read|create|update|delete|pause|resume|reset)$/u.test(permission);
}

test('Host 任务 OpenAPI 夹具结构完整且路径唯一', async () => {
  const contract = await loadContract();
  assert.equal(contract.id, 'jobs-host-definitions-v1');
  assert.ok(
    contract.schemas.HostJobExecutionResponse.properties.includes('nextAttemptAtUtc'),
    'HostJobExecutionResponse 应暴露下一次重试时间'
  );

  const seen = new Set();
  for (const entry of contract.paths) {
    assert.match(entry.path, /^\/api\/v1\/jobs\//u);
    for (const operation of entry.operations) {
      const key = `${operation.method} ${entry.path}`;
      assert.ok(!seen.has(key), `重复操作：${key}`);
      seen.add(key);
      assert.ok(isValidJobsPermission(operation.permission), `非法权限码：${operation.permission}`);
      if (operation.requestSchema) {
        assert.ok(contract.schemas[operation.requestSchema]);
      }
      if (operation.successStatus === 204) {
        assert.equal(operation.responseSchema, undefined);
      } else {
        assert.ok(contract.schemas[operation.responseSchema]);
      }
    }
  }
});

test('Host 任务 OpenAPI 夹具与 C# 契约和端点源码一致', async () => {
  const contract = await loadContract();
  const contractsSource = await readFile(contractsSourcePath, 'utf8');
  const definitionsEndpoint = await readFile(definitionsEndpointPath, 'utf8');
  const executionsEndpoint = await readFile(executionsEndpointPath, 'utf8');
  const schedulesEndpoint = await readFile(schedulesEndpointPath, 'utf8');
  const scheduleBatchContractsSource = await readFile(scheduleBatchContractsSourcePath, 'utf8');
  const healthEndpoint = await readFile(healthEndpointPath, 'utf8');
  const endpointSources =
    `${definitionsEndpoint}\n${executionsEndpoint}\n${schedulesEndpoint}\n${healthEndpoint}`;
  const contractsSources =
    `${contractsSource}\n${scheduleBatchContractsSource}`;

  for (const permission of [
    'jobs.definitions.read',
    'jobs.definitions.create',
    'jobs.definitions.update',
    'jobs.definitions.disable',
    'jobs.definitions.enable',
    'jobs.definitions.delete',
    'jobs.definitions.trigger',
    'jobs.executions.read',
    'jobs.executions.clear',
    'jobs.executions.cancel',
    'jobs.health.read',
    'jobs.health.control',
    'jobs.schedules.read',
    'jobs.schedules.create',
    'jobs.schedules.update',
    'jobs.schedules.delete',
    'jobs.schedules.pause',
    'jobs.schedules.resume',
    'jobs.schedules.reset'
  ]) {
    assert.ok(contractsSource.includes(permission), `C# 契约缺少权限码：${permission}`);
  }
  assert.match(definitionsEndpoint, /MapGroup\("\/api\/v1\/jobs\/host-definitions"\)/u);
  assert.match(definitionsEndpoint, /WithTags\("JobsHostJobDefinitions"\)/u);
  assert.match(definitionsEndpoint, /WithName\("jobsListHostJobDefinitions"\)/u);
  assert.match(definitionsEndpoint, /WithName\("jobsGetHostJobDefinition"\)/u);
  assert.match(definitionsEndpoint, /WithName\("jobsCreateHostJobDefinition"\)/u);
  assert.match(definitionsEndpoint, /WithName\("jobsUpdateHostJobDefinition"\)/u);
  assert.match(definitionsEndpoint, /WithName\("jobsDisableHostJobDefinition"\)/u);
  assert.match(definitionsEndpoint, /WithName\("jobsEnableHostJobDefinition"\)/u);
  assert.match(definitionsEndpoint, /WithName\("jobsDeleteHostJobDefinition"\)/u);
  assert.match(definitionsEndpoint, /WithName\("jobsListHostJobGroups"\)/u);
  assert.match(definitionsEndpoint, /WithName\("jobsTriggerHostJobDefinition"\)/u);
  assert.match(definitionsEndpoint, /WithName\("jobsTriggerHostJobChain"\)/u);
  assert.match(executionsEndpoint, /MapGroup\("\/api\/v1\/jobs\/host-executions"\)/u);
  assert.match(executionsEndpoint, /WithTags\("JobsHostJobExecutions"\)/u);
  assert.match(executionsEndpoint, /WithName\("jobsListHostJobExecutions"\)/u);
  assert.match(executionsEndpoint, /WithName\("jobsGetHostJobExecution"\)/u);
  assert.match(executionsEndpoint, /WithName\("jobsCancelHostJobExecution"\)/u);
  assert.match(executionsEndpoint, /WithName\("jobsClearHostJobExecutions"\)/u);
  assert.match(schedulesEndpoint, /MapGroup\("\/api\/v1\/jobs\/host-schedules"\)/u);
  assert.match(schedulesEndpoint, /WithTags\("JobsHostJobSchedules"\)/u);
  assert.match(schedulesEndpoint, /WithName\("jobsListHostJobSchedules"\)/u);
  assert.match(schedulesEndpoint, /WithName\("jobsGetHostJobSchedule"\)/u);
  assert.match(schedulesEndpoint, /WithName\("jobsListHostJobScheduleDefinitionOptions"\)/u);
  assert.match(schedulesEndpoint, /WithName\("jobsPreviewHostJobScheduleCron"\)/u);
  assert.match(schedulesEndpoint, /WithName\("jobsCreateHostJobSchedule"\)/u);
  assert.match(schedulesEndpoint, /WithName\("jobsResetHostJobScheduleCounters"\)/u);
  assert.match(schedulesEndpoint, /WithName\("jobsUpdateHostJobSchedule"\)/u);
  assert.match(schedulesEndpoint, /WithName\("jobsBatchPauseHostJobSchedules"\)/u);
  assert.match(schedulesEndpoint, /WithName\("jobsBatchResumeHostJobSchedules"\)/u);
  assert.match(
    schedulesEndpoint,
    /WithName\(enable \? "jobsResumeHostJobSchedule" : "jobsPauseHostJobSchedule"\)/u
  );
  assert.match(schedulesEndpoint, /WithName\("jobsDeleteHostJobSchedule"\)/u);
  assert.match(healthEndpoint, /MapGet\(\s*"\/api\/v1\/jobs\/host-health"/u);
  assert.match(healthEndpoint, /WithTags\("JobsHostJobHealth"\)/u);
  assert.match(healthEndpoint, /WithName\("jobsGetHostJobHealth"\)/u);
  assert.match(healthEndpoint, /WithName\("jobsChangeHostJobControl"\)/u);

  const routeMarkers = new Map([
    ['GET /api/v1/jobs/host-definitions', 'MapGet("/",'],
    ['POST /api/v1/jobs/host-definitions', 'MapPost("/",'],
    ['GET /api/v1/jobs/host-definitions/{definitionId}', 'MapGet("/{definitionId:guid}",'],
    ['PUT /api/v1/jobs/host-definitions/{definitionId}', 'MapPut("/{definitionId:guid}",'],
    [
      'POST /api/v1/jobs/host-definitions/{definitionId}/disable',
      'MapPost("/{definitionId:guid}/disable",'
    ],
    [
      'POST /api/v1/jobs/host-definitions/{definitionId}/enable',
      'MapPost("/{definitionId:guid}/enable",'
    ],
    [
      'POST /api/v1/jobs/host-definitions/{definitionId}/trigger',
      'MapPost("/{definitionId:guid}/trigger",'
    ],
    [
      'POST /api/v1/jobs/host-definitions/{definitionId}/trigger-chain',
      'MapPost("/{definitionId:guid}/trigger-chain",'
    ],
    [
      'POST /api/v1/jobs/host-definitions/{definitionId}/delete',
      'MapPost("/{definitionId:guid}/delete",'
    ],
    ['GET /api/v1/jobs/host-definitions/groups', 'MapGet("/groups",'],
    ['GET /api/v1/jobs/host-executions', 'MapGet("/",'],
    ['GET /api/v1/jobs/host-executions/{executionId}', 'MapGet("/{executionId:guid}",'],
    [
      'POST /api/v1/jobs/host-executions/{executionId}/restart',
      'MapPost("/{executionId:guid}/restart",'
    ],
    [
      'POST /api/v1/jobs/host-executions/{executionId}/cancel',
      'MapPost("/{executionId:guid}/cancel",'
    ],
    ['POST /api/v1/jobs/host-executions/clear', 'MapPost("/clear",'],
    ['GET /api/v1/jobs/host-health', '"/api/v1/jobs/host-health"'],
    ['PUT /api/v1/jobs/host-health/control', '"/api/v1/jobs/host-health/control"'],
    ['GET /api/v1/jobs/host-schedules', 'MapGet("/",'],
    ['GET /api/v1/jobs/host-schedules/definition-options', 'MapGet("/definition-options",'],
    ['GET /api/v1/jobs/host-schedules/cron-preview', 'MapGet("/cron-preview",'],
    ['POST /api/v1/jobs/host-schedules', 'MapPost("/",'],
    ['GET /api/v1/jobs/host-schedules/{scheduleId}', 'MapGet("/{scheduleId:guid}",'],
    ['PUT /api/v1/jobs/host-schedules/{scheduleId}', 'MapPut("/{scheduleId:guid}",'],
    [
      'POST /api/v1/jobs/host-schedules/batch-pause',
      'MapPost("/batch-pause",'
    ],
    [
      'POST /api/v1/jobs/host-schedules/batch-resume',
      'MapPost("/batch-resume",'
    ],
    [
      'POST /api/v1/jobs/host-schedules/{scheduleId}/pause',
      'MapStateChange(group, "pause", enable: false)'
    ],
    [
      'POST /api/v1/jobs/host-schedules/{scheduleId}/trigger',
      'MapPost("/{scheduleId:guid}/trigger",'
    ],
    [
      'POST /api/v1/jobs/host-schedules/{scheduleId}/reset-counters',
      'MapPost("/{scheduleId:guid}/reset-counters",'
    ],
    [
      'POST /api/v1/jobs/host-schedules/{scheduleId}/resume',
      'MapStateChange(group, "resume", enable: true)'
    ],
    [
      'POST /api/v1/jobs/host-schedules/{scheduleId}/delete',
      'MapPost("/{scheduleId:guid}/delete",'
    ]
  ]);

  for (const entry of contract.paths) {
    for (const operation of entry.operations) {
      const key = `${operation.method} ${entry.path}`;
      const marker = routeMarkers.get(key);
      assert.ok(marker, `未登记的路由操作：${key}`);
      assert.ok(endpointSources.includes(marker), `端点源码缺少：${key}`);
    }
  }

  for (const [schemaName, schema] of Object.entries(contract.schemas)) {
    if (schemaName.endsWith('Page') || schemaName.endsWith('List')) {
      continue;
    }
    assert.match(contractsSources, new RegExp(`record ${schemaName}\\b`, 'u'));
    for (const property of schema.properties) {
      const pascal = property.charAt(0).toUpperCase() + property.slice(1);
      assert.match(
        contractsSources,
        new RegExp(`\\b${pascal}\\b`, 'u'),
        `${schemaName}.${property} 未在 C# 契约中找到`
      );
    }
  }
});
