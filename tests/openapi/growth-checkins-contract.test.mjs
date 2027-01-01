import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';

const read = file => readFile(new URL('../../' + file, import.meta.url), 'utf8');

test('签到只允许本人读取或提交，提交载荷不包含用户、分值和时区', async () => {
  const fixture = JSON.parse(await read('contracts/openapi/growth-checkins-v1.json'));
  const root = 'src/Modules/Full.NET.Modules.Growth/';
  const endpoint = await read(root + 'Features/Endpoint.cs');
  const contracts = await read(root + 'Features/CheckinService.cs');
  const catalog = await read(root + 'GrowthModule.cs');
  const context = await read(root + 'Serialization/GrowthJsonContext.cs');
  const client = await read('clients/uniapp/src/pages/points/CheckinPanel.vue');
  assert.equal(fixture.paths.length, 1);
  assert.ok(client.includes(fixture.paths[0].path));
  assert.ok(contracts.includes('record CheckinInput(Guid RequestId, Guid ProgramId, int ActivityDate)'));
  const routes = endpoint.split('group.Map').slice(1);
  assert.equal(routes.length, 2);
  for (const op of fixture.paths[0].operations) {
    const route = routes.find(x => x.includes('.WithName("' + op.operationId + '")'));
    assert.ok(route);
    assert.ok(route.startsWith((op.method === 'GET' ? 'Get' : 'Post') + '("/checkins"'));
    const permission = op.method === 'GET' ? 'Read' : 'Create';
    assert.ok(catalog.includes('const string ' + permission + ' = "' + op.permission + '"'));
    assert.ok(route.includes('For(GrowthAuthorizationContributor.' + permission + ')'));
    assert.ok(route.includes('.Produces<' + op.responseSchema + '>()'));
    for (const type of [op.responseSchema, op.requestSchema].filter(Boolean)) {
      assert.ok(context.includes('typeof(' + type + ')'));
    }
  }
});

test('每日任务读取、自动登记与手动确认各自授权，提交不能指定受益人、金额或事实来源', async () => {
  const fixture = JSON.parse(await read('contracts/openapi/growth-tasks-v1.json'));
  const root = 'src/Modules/Full.NET.Modules.Growth/';
  const catalog = await read(root + 'GrowthModule.cs');
  const endpoint = await read(root + 'Features/DailyTaskEndpoint.cs');
  const contracts = await read(root + 'Features/DailyTasks.cs');
  const context = await read(root + 'Serialization/GrowthJsonContext.cs');
  const client = await read('clients/uniapp/src/pages/points/DailyTasks.vue');
  assert.ok(contracts.includes('record LoginConfirmation(Guid ProgramId, int RuleVersion, int ActivityDate)'));
  assert.ok(client.includes(fixture.paths[0].path));
  assert.equal(fixture.paths.length, 3);
  const reporter = await read('clients/uniapp/src/features/growth/login-entry.ts');
  assert.ok(reporter.includes(fixture.paths[2].path));
  assert.equal(fixture.paths[2].operations[0].requestSchema, undefined);
  const routes = endpoint.split('group.Map').slice(1);
  assert.equal(routes.length, 3);
  for (const { path, operations: [op] } of fixture.paths) {
    const route = routes.find(x => x.includes('.WithName("' + op.operationId + '")'));
    const permission = op.method === 'GET' ? 'ReadTasks' : path.endsWith('/login-entry') ? 'EnterProduct' : 'ConfirmLogin';
    assert.ok(route.startsWith((op.method === 'GET' ? 'Get' : 'Post') + '("' + path.slice('/api/v1/growth/me'.length) + '"'));
    assert.ok(catalog.includes('const string ' + permission + ' = "' + op.permission + '"'));
    assert.ok(route.includes('For(GrowthAuthorizationContributor.' + permission + ')'));
    assert.ok(route.includes('.Produces<' + op.responseSchema + '>()'));
    for (const type of [op.responseSchema, op.requestSchema].filter(Boolean))
      assert.ok(context.includes('typeof(' + type + ')'));
  }
});

test('个人产品激活仅允许读取状态，不提供客户端激活或指定受益人入口', async () => {
  const fixture = JSON.parse(await read('contracts/openapi/growth-activation-v1.json'));
  const root = 'src/Modules/Full.NET.Modules.Growth/';
  const endpoint = await read(root + 'Features/ActivationEndpoint.cs');
  const op = fixture.paths[0].operations[0];
  assert.equal(op.method, 'GET');
  assert.ok(endpoint.includes('MapGet("' + fixture.paths[0].path + '"'));
  assert.ok(endpoint.includes('WithName("' + op.operationId + '")'));
  assert.ok(endpoint.includes('For(GrowthAuthorizationContributor.ReadActivation)'));
  assert.ok((await read(root + 'GrowthModule.cs')).includes('ReadActivation = "' + op.permission + '"'));
  assert.ok((await read(root + 'Serialization/GrowthJsonContext.cs')).includes('typeof(' + op.responseSchema + ')'));
  assert.ok((await read('clients/uniapp/src/pages/points/ActivationReward.vue')).includes(fixture.paths[0].path));
  assert.doesNotMatch(endpoint, /Map(Post|Patch|Put|Delete)/);
});
