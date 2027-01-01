import { beforeEach, describe, expect, it, vi } from 'vitest';
import { http } from './http';
import {
  createHostTenantPackage,
  createPackageRequestIds,
  disableHostTenantPackage,
  listHostTenantPackages,
  updateHostTenantPackage
} from './tenant-packages';

vi.mock('./http', () => ({
  http: {
    request: vi.fn(),
    requestBlob: vi.fn()
  }
}));
const requestMock = vi.mocked(http.request);

const samplePackage = {
  id: '019bc2b1-2a40-7cc3-8992-a80de51bf296',
  code: 'standard',
  name: '标准版',
  description: '默认套餐',
  isActive: true,
  version: 1,
  assignedTenantCount: 0
};

describe('Vue Host 租户套餐 API', () => {
  beforeEach(() => requestMock.mockReset());

  it('同一编辑重发复用标识，改动内容、版本或重开编辑会重新分配', async () => {
    const idFor = createPackageRequestIds();
    const id = idFor('standard', '标准版', '', null);
    expect(idFor('standard', '标准版', '', null)).toBe(id);
    expect(createPackageRequestIds()('standard', '标准版', '', null)).not.toBe(id);
    const updateId = idFor('standard', '标准版', '', samplePackage);
    expect(updateId).not.toBe(id);
    expect(idFor('standard', '标准版', '', samplePackage)).toBe(updateId);
    expect(idFor('standard', '标准版', '', { ...samplePackage, version: 2 })).not.toBe(updateId);
    expect(idFor('standard', '专业版', '', null)).not.toBe(id);
    requestMock.mockResolvedValue(samplePackage);
    await createHostTenantPackage('standard', '标准版', null, id);
    await updateHostTenantPackage(samplePackage.id, '标准版', null, 1, updateId);
    expect(JSON.parse(String(requestMock.mock.calls[0]?.[1]?.body)).requestId).toBe(id);
    expect(JSON.parse(String(requestMock.mock.calls[1]?.[1]?.body)).requestId).toBe(updateId);
  });

  it('校验分页列表响应', async () => {
    requestMock.mockResolvedValueOnce({
      items: [samplePackage],
      page: 1,
      pageSize: 20,
      total: 1
    });

    await expect(listHostTenantPackages()).resolves.toMatchObject({ total: 1 });
    expect(requestMock).toHaveBeenCalledWith(
      '/api/v1/tenancy/tenant-packages?page=1&pageSize=20',
      { method: 'GET' },
      undefined
    );
  });

  it('通过 JSON 正文创建并禁用套餐', async () => {
    requestMock
      .mockResolvedValueOnce(samplePackage)
      .mockResolvedValueOnce({ ...samplePackage, isActive: false, version: 2 });

    await expect(
      createHostTenantPackage('standard', '标准版', '默认套餐')
    ).resolves.toMatchObject({ code: 'standard' });
    expect(requestMock).toHaveBeenNthCalledWith(
      1,
      '/api/v1/tenancy/tenant-packages',
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({
          code: 'standard',
          name: '标准版',
          description: '默认套餐'
        })
      }),
      undefined
    );

    await expect(disableHostTenantPackage(samplePackage.id))
      .resolves.toMatchObject({ isActive: false });
    expect(requestMock).toHaveBeenNthCalledWith(
      2,
      `/api/v1/tenancy/tenant-packages/${samplePackage.id}/disable`,
      { method: 'POST' },
      undefined
    );
  });

  it('通过 JSON 正文更新套餐', async () => {
    requestMock.mockResolvedValueOnce({ ...samplePackage, name: '专业版', version: 2 });

    await expect(
      updateHostTenantPackage(samplePackage.id, '专业版', '说明', 1)
    ).resolves.toMatchObject({ name: '专业版' });
    expect(requestMock).toHaveBeenCalledWith(
      `/api/v1/tenancy/tenant-packages/${samplePackage.id}`,
      expect.objectContaining({
        method: 'PUT',
        body: JSON.stringify({
          name: '专业版',
          description: '说明',
          version: 1
        })
      }),
      undefined
    );
  });
});
