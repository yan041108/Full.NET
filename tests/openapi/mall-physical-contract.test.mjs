import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';

const read = file => readFile(new URL('../../' + file, import.meta.url), 'utf8');

test('实物商城契约登记所有路径、权限与响应类型', async () => {
  const [content, endpoints, authorization] = await Promise.all([
    read('contracts/openapi/mall-physical-v1.json'),
    read('src/Modules/Full.NET.Modules.Mall/Features/PhysicalEndpoint.cs'),
    read('src/Modules/Full.NET.Modules.Mall/MallAuthorizationContributor.cs')
  ]);
  const contract = JSON.parse(content);
  const permissions = Object.fromEntries([...authorization.matchAll(/const string (\w+) = "([^"]+)";/g)]
    .map(([, name, permission]) => [name, permission]));
  const root = endpoints.match(/MapGroup\("([^"]+)"\)/)?.[1];
  const actual = [...endpoints.matchAll(/group\.Map(Get|Post)\("([^"]+)"[\s\S]*?\.WithName\("([^"]+)"\)\.Produces<([^>]+)>\(\)\s*\.RequireAuthorization\(([^;]+)\);/g)]
    .map(([, method, path, operationId, responseSchema, policies]) => ({
      method: method.toUpperCase(),
      path: root + path.replace(/:guid/g, ''),
      operationId,
      responseSchema,
      permissions: [...policies.matchAll(/Policy\((?:MallAuthorizationContributor\.(\w+)|"([^"]+)")\)/g)]
        .map(([, property, literal]) => literal ?? permissions[property]).sort()
    }));
  const expected = contract.paths.flatMap(route => route.operations.map(operation => ({
    method: operation.method,
    path: route.path,
    operationId: operation.operationId,
    responseSchema: operation.responseSchema,
    permissions: [operation.permission, ...(operation.additionalPermissions ?? [])].sort()
  })));
  assert.equal(actual.length, 24);
  assert.deepEqual(actual.sort(byOperation), expected.sort(byOperation));
  assert.deepEqual(actual.filter(route => route.responseSchema === 'DeliveryAddress').map(route => [route.method, route.permissions]),
    [['POST', ['mall.addresses.reveal']]]);
  assert.match(endpoints, /Headers\.CacheControl = "private, no-store"/);
  assert.match(endpoints, /WithHttpLogging\(HttpLoggingFields\.None\)/);
});

function byOperation(a, b) { return a.operationId.localeCompare(b.operationId); }
