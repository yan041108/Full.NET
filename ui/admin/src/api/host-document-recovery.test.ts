import { beforeEach, describe, expect, it, vi } from 'vitest';
import { http } from './http';
import { restoreDocumentItem, rollbackDocumentVersion, deleteDocumentVersion, listDocumentVersions } from './host-document-items';
import { shareDocument as doc, otherShareId as other } from '../test/document-share-fixtures';

vi.mock('./http', () => ({ http: { request: vi.fn(), requestBlob: vi.fn() } }));
beforeEach(() => vi.resetAllMocks());
function invoke(kind: string, signal: AbortSignal) {
  if (kind === 'restore') return restoreDocumentItem(doc.id, doc.version, signal);
  if (kind === 'rollback') return rollbackDocumentVersion(doc.id, other, doc.version, signal);
  return deleteDocumentVersion(doc.id, other, doc.version, signal);
}
describe('文档恢复与版本操作响应身份', () => {
  it.each(['restore', 'rollback', 'delete'])('%s拒绝结构合法的其他文档回包', async kind => {
    vi.mocked(http.request).mockResolvedValue({ ...doc, id: other });
    await expect(invoke(kind, new AbortController().signal)).rejects.toThrow(/^client\.invalid_document_item_identity$/u);
  });
  it.each(['restore', 'rollback', 'delete'])('%s接受UUID大小写等价并保留取消信号', async kind => {
    vi.mocked(http.request).mockResolvedValue({ ...doc, id: doc.id.toUpperCase(), version: doc.version + 1,
      currentVersion: kind === 'rollback' ? { ...doc.currentVersion, id: other.toUpperCase() } : doc.currentVersion });
    const signal = new AbortController().signal;
    await expect(invoke(kind, signal)).resolves.toMatchObject({ id: doc.id.toUpperCase() }); expect(vi.mocked(http.request).mock.calls[0]?.[2]).toBe(signal);
    if (kind !== 'restore') expect(vi.mocked(http.request).mock.calls[0]?.[3]).toEqual({ retryUnauthorized: false });
  });
  it.each(['rollback', 'delete'])('%s 拒绝旧修订和与操作相反的当前指针', async kind => {
    vi.mocked(http.request).mockResolvedValueOnce(doc).mockResolvedValueOnce({ ...doc, version: doc.version + 1,
      currentVersion: kind === 'rollback' ? doc.currentVersion : { ...doc.currentVersion, id: other } });
    for (let i = 0; i < 2; i++) await expect(invoke(kind, new AbortController().signal)).rejects.toThrow('client.invalid_document_item_identity');
  });
  it.each([{ page: 2 }, { pageSize: 50 }, { total: 0 }, { items: [doc.currentVersion, { ...doc.currentVersion, id: other }] },
    { items: [doc.currentVersion, { ...doc.currentVersion, id: doc.currentVersion.id.toUpperCase(), versionNumber: 2 }] }
  ])('拒绝历史分页或版本身份冲突 %j', async change => {
    vi.mocked(http.request).mockResolvedValue({ items: [doc.currentVersion], page: 1, pageSize: 20, total: 2, ...change });
    await expect(listDocumentVersions(doc.id)).rejects.toThrow('client.invalid_document_version_list');
  });
});
