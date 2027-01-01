import { beforeEach, describe, expect, it, vi } from 'vitest';
import { request } from './http';
import { requestPhysicalMall } from './mall-physical';

vi.mock('./http', () => ({ request: vi.fn() }));

describe('实物商城请求边界', () => {
  beforeEach(() => { vi.resetAllMocks(); });

  it('保留仓库、页码、取消与操作请求体', async () => {
    const signal = new AbortController().signal;
    const warehouse = '01912345-6789-7abc-8def-0123456789ab';
    const path = '/warehouses/' + warehouse + '/orders?page=2';
    await requestPhysicalMall(path, undefined, signal);
    expect(request).toHaveBeenCalledWith('/api/v1/mall/physical' + path, { method: 'GET' }, signal);
    await requestPhysicalMall('/inventory', { warehouseId: warehouse });
    expect(request).toHaveBeenCalledWith('/api/v1/mall/physical/inventory', {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ warehouseId: warehouse })
    }, undefined);
  });

  it.each(['/warehouses?page=0', '/other', '/inventory?page=1&page=2'])('请求前拒绝错误的目录或页码 %s', path => {
    expect(() => requestPhysicalMall(path)).toThrow('mall.physical.invalid_path');
    expect(request).not.toHaveBeenCalled();
  });
});
