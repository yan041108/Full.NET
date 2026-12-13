import { describe, expect, it, vi } from 'vitest';
import { request } from './http';
import { getLatestAdministrativeRegionDatasetManifest, getAdministrativeRegion, listAdministrativeRegionChildren, previewAdministrativeRegionImport,
  updateAdministrativeRegion, createAdministrativeRegion } from './administrative-regions';

vi.mock('./http', () => ({ request: vi.fn() }));

const id = '01912345-6789-7abc-8def-0123456789ab';
const other = '01912345-6789-7abc-8def-0123456789ac';
const row = { id, parentId: null, name: '区域', code: '100000', level: 1, displayOrder: 1, version: 1, hasChildren: true,
  createdAtUtc: '2026-12-01T00:00:00Z', shortName: '区', mergerName: '中国,区域', zipCode: '012345', cityCode: '010',
  pinYin: 'quyu', longitude: 0, latitude: 40.123456, regionType: null, remark: null };

describe('行政区域响应归属', () => {
  it('校验导入预览各类明细的归属、有效层级、变更字段及替换模式', async () => {
    const input = { datasetKey: 'test.regions', datasetVersion: '1', sourceDigest: 'fixture',
      mergeMode: 'merge' as const, items: [row] };
    const update = { code: row.code, name: row.name, changedFields: ['name', 'zipCode'] };
    const preview = { added: [], updated: [update], removed: [], skippedCount: 0, previewToken: 'A'.repeat(64) };
    for (const change of [
      { previewToken: undefined }, { previewToken: 'invalid' },
      { added: [null], updated: [] }, { added: [{ ...row, level: 6 }], updated: [] },
      { updated: [{ ...update, code: '900000' }] }, { updated: [{ ...update, changedFields: [] }] },
      { updated: [{ ...update, changedFields: ['name', 'name'] }] },
      { removed: [{ code: '900000', name: '其他' }] }, { skippedCount: -1 }
    ]) {
      vi.mocked(request).mockResolvedValueOnce({ ...preview, ...change });
      await expect(previewAdministrativeRegionImport(input)).rejects.toThrow('invalid_administrative_region_import_preview');
    }
    vi.mocked(request).mockResolvedValueOnce(preview);
    await expect(previewAdministrativeRegionImport(input)).resolves.toEqual(preview);
    vi.mocked(request).mockResolvedValueOnce({ ...preview, removed: [row] });
    await expect(previewAdministrativeRegionImport({ ...input, mergeMode: 'replace' }))
      .rejects.toThrow('invalid_administrative_region_import_preview');
  });

  it.each([{ id: other }, { longitude: undefined }, { shortName: undefined }, { latitude: Infinity }, { version: 0 }])(
    '拒绝错误目标或残缺详情 %j', async change => {
      vi.mocked(request).mockResolvedValueOnce({ ...row, ...change });
      await expect(getAdministrativeRegion(id)).rejects.toThrow('invalid_administrative_region');
    });
  it('接受大小写等价标识与零坐标，保留完整信息', async () => {
    vi.mocked(request).mockResolvedValueOnce(row);
    await expect(getAdministrativeRegion(id.toUpperCase())).resolves.toEqual(row);
  });
  it('创建与修改回执必须匹配原目标、父节点与修订', async () => {
    vi.mocked(request).mockResolvedValueOnce({ ...row, code: '200000' });
    await expect(createAdministrativeRegion(row)).rejects.toThrow('invalid_administrative_region');
    for (const change of [{ id: other }, { version: 1 }, { parentId: other }]) {
      vi.mocked(request).mockResolvedValueOnce({ ...row, version: 2, ...change });
      await expect(updateAdministrativeRegion(id, row)).rejects.toThrow('invalid_administrative_region');
    }
    vi.mocked(request).mockResolvedValueOnce({ ...row, version: 2 });
    await expect(updateAdministrativeRegion(id, row)).resolves.toMatchObject({ version: 2 });
  });
  it('拒绝跨父级、重复和自引用的下级列表', async () => {
    for (const children of [[row], [{ ...row, parentId: other }, { ...row, id: id.toUpperCase(), parentId: other }], [{ ...row, id: other, parentId: other }]]) {
      vi.mocked(request).mockResolvedValueOnce(children);
      await expect(listAdministrativeRegionChildren(other)).rejects.toThrow('invalid_administrative_region_children');
    }
  });
  it('不能将其他数据集的清单显示为目标清单', async () => {
    vi.mocked(request).mockResolvedValueOnce({ id, datasetKey: 'other', datasetVersion: '1.0', sourceDigest: 'digest', recordCount: 1,
      appliedAtUtc: row.createdAtUtc, appliedByUserId: other });
    await expect(getLatestAdministrativeRegionDatasetManifest()).rejects.toThrow('invalid_administrative_region_manifest');
  });
});

describe('行政区域数据集版本', () => {
  it('只将清单不存在的业务响应识别为空状态', async () => {
    const missing = { status: 404, code: 'regions.administrative_region_not_found' };
    vi.mocked(request).mockRejectedValueOnce(missing);
    expect(await getLatestAdministrativeRegionDatasetManifest()).toBeNull();
    for (const error of [{ status: 404, code: 'http.unexpected_response' }, { ...missing, status: 403 }]) {
      vi.mocked(request).mockRejectedValueOnce(error);
      await expect(getLatestAdministrativeRegionDatasetManifest()).rejects.toBe(error);
    }
  });
});
