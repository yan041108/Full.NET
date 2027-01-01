import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';

const read = file => readFile(new URL('../../' + file, import.meta.url), 'utf8');

test('积分运营与个人钱包的路由、精确权限及静态请求响应类型逐项对应', async () => {
  const fixture = JSON.parse(await read('contracts/openapi/points-programs-v1.json'));
  const root = 'src/Modules/Full.NET.Modules.Points/';
  const endpoint = await read(root + 'Features/Endpoint.cs');
  const catalog = await read(root + 'PointsAuthorizationContributor.cs');
  const context = await read(root + 'Serialization/PointsJsonContext.cs');
  const permissions = new Map();
  for (const [, key, value] of catalog.matchAll(/const string (\w+) = "?([\w.]+)"?;/gu)) {
    permissions.set(key, permissions.get(value) ?? value);
  }
  const routes = endpoint.split('group.Map').slice(1);
  const ids = new Set();
  for (const { path, operations } of fixture.paths) {
    for (const op of operations) {
      const entry = routes.find(item => item.includes('.WithName("' + op.operationId + '")'));
      assert.ok(entry, op.operationId);
      assert.ok(!ids.has(op.operationId));
      ids.add(op.operationId);
      const [, verb, url] = entry.match(/^(\w+)\("([^"]+)"/u);
      assert.equal(verb.toUpperCase(), op.method);
      assert.equal('/api/v1/points' + url.replaceAll(':guid', ''), path);
      assert.equal(op.successStatus, 200);
      if (['pointsSwitchProgram', 'pointsClearProgram', 'pointsArchiveProgram'].includes(op.operationId)) {
        assert.deepEqual(op.settlementConflict, { status: 409, code: 'points.growth.unsettled' });
        assert.ok(entry.includes('.ProducesProblem(409)'));
      }
      assert.ok(entry.includes('.Produces<' + op.responseSchema + '>()'));
      if (op.requestSchema) assert.ok(entry.includes(op.requestSchema + ' input'));
      for (const type of [op.responseSchema, op.requestSchema].filter(Boolean)) {
        assert.ok(context.includes('typeof(' + type + ')'), type);
      }
      const policies = Array.from(entry.matchAll(/For\(PointsPermissions\.(\w+)\)/gu), m => permissions.get(m[1]));
      assert.deepEqual(policies, [op.permission, op.additionalPermission].filter(Boolean), op.operationId);
    }
  }
  assert.equal(ids.size, 17);
  assert.equal(routes.length, ids.size);
});
