import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';

const read = file => readFile(new URL('../../' + file, import.meta.url), 'utf8');

test('本人奖励记录固定分类、按类别授权，静态序列化与客户端路径一致', async () => {
  const fixture = JSON.parse(await read('contracts/openapi/growth-history-v1.json'));
  const root = 'src/Modules/Full.NET.Modules.Growth/';
  const catalog = await read(root + 'GrowthModule.cs');
  const endpoint = await read(root + 'Features/MyRewardEndpoint.cs');
  const client = await read('clients/uniapp/src/features/growth/reward-history.ts');
  const context = await read(root + 'Serialization/GrowthJsonContext.cs');
  const routes = endpoint.split('group.Map').slice(1);
  assert.equal(routes.length, 5);
  assert.equal(fixture.paths.length, 5);
  assert.doesNotMatch(endpoint, /Guid (user|tenant|participant)Id|Map(Post|Put|Delete|Patch)/);
  for (const { path, operations: [op] } of fixture.paths) {
    const route = routes.find(x => x.includes('.WithName("' + op.operationId + '")'));
    assert.equal(op.method, 'GET');
    assert.ok(route.startsWith('Get("' + path.slice('/api/v1/growth/me/history'.length) + '"'));
    assert.ok(route.includes('ReadAsync("' + op.kind + '"'));
    const name = route.match(/For\(GrowthAuthorizationContributor\.(\w+)\)/u)?.[1];
    assert.ok(catalog.includes('const string ' + name + ' = "' + op.permission + '"'));
    assert.ok(route.includes('.Produces<' + op.responseSchema + '>()'));
    assert.ok(context.includes('typeof(' + op.responseSchema + ')'));
    assert.ok(client.includes(op.kind + ": ['" + op.permission + "', '" + path + "']"));
  }
});
