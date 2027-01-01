import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';

const read = file => readFile(new URL('../../' + file, import.meta.url), 'utf8');

test('归并工单列表、详情与核查按权限和静态序列化契约一一对应', async () => {
  const fixture = JSON.parse(await read('contracts/openapi/growth-merge-cases-v1.json'));
  const root = 'src/Modules/Full.NET.Modules.Growth/';
  const catalog = await read(root + 'GrowthModule.cs');
  const endpoint = await read(root + 'Features/MergeCaseEndpoint.cs');
  const context = await read(root + 'Serialization/GrowthJsonContext.cs');
  const routes = endpoint.split('group.Map').slice(1);
  assert.equal(routes.length, 3);
  const permissions = new Set();
  for (const { path, operations } of fixture.paths) {
    for (const op of operations) {
      const route = routes.find(x => x.includes('.WithName("' + op.operationId + '")'));
      assert.ok(route.startsWith((op.method === 'GET' ? 'Get' : 'Post') + '("' + path.slice('/api/v1/growth/merge-cases'.length) + '"'));
      const name = route.match(/For\(GrowthAuthorizationContributor\.(\w+)\)/u)?.[1];
      assert.ok(catalog.includes('const string ' + name + ' = "' + op.permission + '"'));
      permissions.add(op.permission);
      assert.ok(route.includes('.Produces<' + op.responseSchema + '>()'));
      for (const type of [op.responseSchema, op.requestSchema].filter(Boolean))
        assert.ok(context.includes('typeof(' + type + ')'));
    }
  }
  assert.equal(permissions.size, 2);
  assert.ok(endpoint.split('group.Map')[0].includes('For(GrowthAuthorizationContributor.CaseRead)'));
});
