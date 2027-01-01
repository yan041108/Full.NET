import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';

const read = file => readFile(new URL('../../' + file, import.meta.url), 'utf8');

test('奖励核查读写操作按权限和静态序列化契约一一对应', async () => {
  const fixture = JSON.parse(await read('contracts/openapi/growth-rewards-v1.json'));
  const root = 'src/Modules/Full.NET.Modules.Growth/';
  const catalog = await read(root + 'GrowthModule.cs');
  const endpoint = await read(root + 'Features/RecoveryEndpoint.cs');
  const context = await read(root + 'Serialization/GrowthJsonContext.cs');
  const routes = endpoint.split('group.Map').slice(1);
  assert.equal(routes.length, 3);
  const permissions = new Set();
  for (const { path, operations } of fixture.paths) {
    for (const op of operations) {
      const route = routes.find(x => x.includes('.WithName("' + op.operationId + '")'));
      assert.ok(route.startsWith((op.method === 'GET' ? 'Get' : 'Post') + '("' + path.slice('/api/v1/growth/rewards'.length) + '"'));
      const name = route.match(/For\(GrowthAuthorizationContributor\.(\w+)\)/u)?.[1];
      assert.ok(catalog.includes('const string ' + name + ' = "' + op.permission + '"'));
      permissions.add(op.permission);
      assert.ok(route.includes('.Produces<' + op.responseSchema + '>()'));
      for (const type of [op.responseSchema, op.requestSchema].filter(Boolean))
        assert.ok(context.includes('typeof(' + type + ')'));
    }
  }
  assert.equal(permissions.size, 2);
  const detail = fixture.paths[1].operations[0];
  assert.equal(detail.history.cursor, 'beforeAttempt');
  assert.ok(endpoint.includes('int? beforeAttempt'));
  assert.equal(detail.history.pageSize, 20);
  const service = await read(root + 'Features/RewardRecovery.cs');
  assert.ok(service.includes('RecoveryRecord[] History, int? NextBefore'));
  assert.ok(service.includes('RewardProgramScope.Current'));
  assert.ok(service.includes('RewardProgramScope.Historical'));
});
