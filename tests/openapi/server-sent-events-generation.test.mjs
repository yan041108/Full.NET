import assert from 'node:assert/strict';
import test from 'node:test';
import { renderGeneratedFiles } from '../../scripts/openapi/generate-fullnet-client.mjs';

test('OpenAPI 3.2 itemSchema 生成事件联合与载荷守卫，不生成普通 JSON 请求', () => {
  const files = renderGeneratedFiles({
    openapi: '3.2.0', components: { schemas: { Delta: {
      type: 'object', required: ['delta'], properties: { delta: { type: 'string' } }
    } } },
    paths: { '/events': { get: { operationId: 'streamEvents', responses: { '200': { content: {
      'text/event-stream': { itemSchema: { oneOf: [{ type: 'object', required: ['event', 'data'], properties: {
        event: { type: 'string', enum: ['delta'] }, data: { $ref: '#/components/schemas/Delta' }
      } }] } }
    } } } } } }
  });
  assert.match(files['guards.generated.ts'], /export type StreamEventsEvent/);
  assert.match(files['guards.generated.ts'], /export function readStreamEventsEvent/);
  assert.match(files['guards.generated.ts'], /readonly event: "delta"/);
  assert.match(files['guards.generated.ts'], /isDelta\(/);
  assert.doesNotMatch(files['operations.generated.ts'], /function streamEvents/);
});
