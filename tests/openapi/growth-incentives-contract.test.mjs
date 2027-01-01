import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';

const read = file => readFile(new URL('../../' + file, import.meta.url), 'utf8');

test('进阶激励由服务端公开本人范围与独立复核权限', async () => {
  const [raw, routes, auth, json] = await Promise.all([
    read('contracts/openapi/growth-incentives-v1.json'),
    read('src/Modules/Full.NET.Modules.Growth/Features/IncentiveEndpoint.cs'),
    read('src/Modules/Full.NET.Modules.Growth/GrowthModule.cs'),
    read('src/Modules/Full.NET.Modules.Growth/Serialization/GrowthJsonContext.cs')
  ]);
  const contract = JSON.parse(raw);
  assert.ok(routes.includes(`WithTags("${contract.tag}")`));
  assert.equal(new Set(contract.operations.map(item => item.operationId)).size, 5);
  for (const operation of contract.operations) {
    const route = operation.path.slice('/api/v1/growth'.length).replace('{id}', '{id:guid}');
    const verb = operation.method === 'POST' ? 'Post' : 'Get';
    const endpoint = routes.split(`group.Map${verb}("${route}"`)[1]?.split('group.Map')[0];
    assert.ok(endpoint?.includes(`.WithName("${operation.operationId}")`));
    assert.ok(endpoint?.includes(`.Produces<${operation.response}>()`));
    for (const permission of operation.permissions) {
      const constant = /const string (\w+) = "([^"]+)"/g;
      const entry = [...auth.matchAll(constant)].find(match => match[2] === permission);
      assert.ok(entry && endpoint.includes(`Policy(GrowthAuthorizationContributor.${entry[1]})`), permission);
    }
    if (operation.request) assert.ok(json.includes(`typeof(${operation.request})`));
    assert.ok(json.includes(`typeof(${operation.response})`));
  }
});
