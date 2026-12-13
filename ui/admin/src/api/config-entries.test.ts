import { beforeEach, describe, expect, it, vi } from 'vitest';
import { http } from './http';
import {
  batchDeleteSettingsConfigEntries,
  createSettingsConfigEntry,
  deleteSettingsConfigEntry,
  disableSettingsConfigEntry,
  listAllSettingsConfigEntries,
  listSettingsConfigEntries,
  updateSettingsConfigEntry
} from './config-entries';

vi.mock('./http', () => ({
  http: {
    request: vi.fn(),
    requestBlob: vi.fn()
  }
}));
const requestMock = vi.mocked(http.request);

const sampleEntry = {
  id: '019bc2b1-2a40-7cc3-8992-a80de51bf298',
  configKey: 'system.title',
  displayName: '系统标题',
  description: '管理端标题',
  groupName: null,
  valueKind: 'string' as const,
  value: 'Full.NET',
  hasValue: true,
  displayOrder: 10,
  isActive: true,
  createdAtUtc: '2026-01-01T00:00:00+00:00',
  updatedAtUtc: null,
  version: 1
};

describe('Vue Settings 系统配置 API', () => {
  beforeEach(() => requestMock.mockReset());

  it('校验分页列表响应', async () => {
    requestMock.mockResolvedValueOnce({
      items: [sampleEntry],
      page: 1,
      pageSize: 20,
      total: 1
    });

    await expect(listSettingsConfigEntries()).resolves.toMatchObject({ total: 1 });
    expect(requestMock).toHaveBeenCalledWith(
      '/api/v1/settings/config-entries?page=1&pageSize=20',
      { method: 'GET' },
      undefined
    );
  });

  it('通过 JSON 正文创建并禁用配置项', async () => {
    requestMock
      .mockResolvedValueOnce(sampleEntry)
      .mockResolvedValueOnce({ ...sampleEntry, isActive: false, version: 2 });

    await expect(
      createSettingsConfigEntry(
        'system.title',
        '系统标题',
        '管理端标题',
        'string',
        'Full.NET',
        10
      )
    ).resolves.toMatchObject({ configKey: 'system.title' });
    expect(requestMock).toHaveBeenNthCalledWith(
      1,
      '/api/v1/settings/config-entries',
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({
          configKey: 'system.title',
          displayName: '系统标题',
          description: '管理端标题',
          groupName: null,
          valueKind: 'string',
          value: 'Full.NET',
          displayOrder: 10
        })
      }),
      undefined
    );

    await expect(disableSettingsConfigEntry(sampleEntry.id))
      .resolves.toMatchObject({ isActive: false });
  });

  it('通过 JSON 正文更新配置项', async () => {
    requestMock.mockResolvedValueOnce({
      ...sampleEntry,
      displayName: '新标题',
      description: '说明',
      value: 'Admin',
      version: 2
    });

    await expect(
      updateSettingsConfigEntry(sampleEntry, '新标题', '说明', 'Admin', 10)
    ).resolves.toMatchObject({ displayName: '新标题' });
    expect(requestMock).toHaveBeenCalledWith(
      `/api/v1/settings/config-entries/${sampleEntry.id}`,
      expect.objectContaining({
        method: 'PUT',
        body: JSON.stringify({
          displayName: '新标题',
          description: '说明',
          groupName: null,
          value: 'Admin',
          displayOrder: 10,
          version: 1
        })
      }),
      undefined
    );
  });

  const secret = { ...sampleEntry, valueKind: 'secret' as const, value: '' };
  const page = { items: [sampleEntry], page: 1, pageSize: 20, total: 1 };

  it('分页和全量目录均拒绝未脱敏的密钥，允许已设置但不回显的密钥', async () => {
    const exposed = { ...secret, value: 'fixture-only' };
    requestMock.mockResolvedValueOnce({ ...page, items: [exposed] })
      .mockResolvedValueOnce([exposed]).mockResolvedValueOnce([secret]);
    await expect(listSettingsConfigEntries()).rejects.toThrow('client.invalid_config_directory');
    await expect(listAllSettingsConfigEntries()).rejects.toThrow('client.invalid_config_directory');
    await expect(listAllSettingsConfigEntries()).resolves.toEqual([secret]);
  });

  it.each([{ ...page, items: [sampleEntry, sampleEntry] }, { ...page, page: 2 },
    { ...page, items: [{ ...sampleEntry, hasValue: false }] }])('拒绝错页、重复或值标记矛盾的目录 %#', async result => {
    requestMock.mockResolvedValueOnce(result);
    await expect(listSettingsConfigEntries()).rejects.toThrow('client.invalid_config_directory');
  });

  it('创建核对规范化键和密钥存在标志，禁用允许幂等回读', async () => {
    const create = () => createSettingsConfigEntry(' System.Title ', '系统标题', ' 管理端标题 ', 'secret', 'fixture-only', 10);
    requestMock.mockResolvedValueOnce(secret).mockResolvedValueOnce({ ...secret, hasValue: false })
      .mockResolvedValueOnce({ ...secret, configKey: 'system.other' })
      .mockResolvedValueOnce({ ...secret, isActive: false }).mockResolvedValueOnce(secret);
    await expect(create()).resolves.toEqual(secret);
    await expect(create()).rejects.toThrow('client.invalid_config_write_result');
    await expect(create()).rejects.toThrow('client.invalid_config_write_result');
    await expect(disableSettingsConfigEntry(secret.id)).resolves.toMatchObject({ isActive: false });
    await expect(disableSettingsConfigEntry(secret.id)).rejects.toThrow('client.invalid_config_write_result');
  });

  it.each([{ version: 1 }, { version: 3 }, { configKey: 'sys.other' }, { valueKind: 'string', value: 'fixture-only' },
    { id: '019bc2b1-2a40-7cc3-8992-a80de51bf999' }, { value: 'fixture-only' }, { groupName: '其他' },
    { description: null }, { isActive: false }])('拒绝无法确认的密钥更新回执 %#', async patch => {
    requestMock.mockResolvedValueOnce({ ...secret, version: 2, ...patch });
    await expect(updateSettingsConfigEntry(secret, '系统标题', '管理端标题', 'fixture-only', 10))
      .rejects.toThrow('client.invalid_config_write_result');
  });

  it('拒绝未知枚举并让 204 Operation 返回 void', async () => {
    requestMock
      .mockResolvedValueOnce({
        items: [{ ...sampleEntry, valueKind: 'xml' }],
        page: 1,
        pageSize: 20,
        total: 1
      })
      .mockResolvedValueOnce(undefined)
      .mockResolvedValueOnce(undefined);

    await expect(listSettingsConfigEntries())
      .rejects.toThrow('client.invalid_paged_result_of_config_entry_response');
    await expect(deleteSettingsConfigEntry(sampleEntry.id, 1)).resolves.toBeUndefined();
    await expect(batchDeleteSettingsConfigEntries([sampleEntry.id]))
      .resolves.toBeUndefined();
  });
});
