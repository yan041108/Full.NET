import { physicalMallPath } from '@fullnet/client-contracts';
import { request } from './http';

const root = physicalMallPath satisfies '/api/v1/mall/physical';

/** 实物商城在统一 HTTP 客户端内发送请求，响应按各操作的共享契约分别校验。 */
export function requestPhysicalMall(path: string, data?: object, signal?: AbortSignal): Promise<unknown> {
  if (!/^\/(?:warehouses|my-warehouses|review-warehouses|inventory)(?:\/[a-zA-Z0-9-]+)*(?:\?page=[1-9]\d*)?$/.test(path)) {
    throw new TypeError('mall.physical.invalid_path');
  }
  return request<unknown>(root + path, data === undefined
    ? { method: 'GET' }
    : { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(data) }, signal);
}
