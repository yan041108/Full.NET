import { beforeEach, describe, expect, it, vi } from 'vitest';
import { http } from './http';
import {
  createDocumentItem,
  changeDocumentStatus,
  openDocumentBlob,
  safeDocumentPreviewBlob,
  downloadDocumentContent,
  listDocumentItems,
  previewDocumentContent,
  updateDocumentItem,
  uploadDocumentVersion
} from './host-document-items';

vi.mock('./http', () => ({
  http: {
    request: vi.fn(),
    requestBlob: vi.fn()
  }
}));
const requestMock = vi.mocked(http.request);
const requestBlobMock = vi.mocked(http.requestBlob);

const item = {
  visibilityMode: 'host' as const,
  id: '01912345-6789-7abc-8def-0123456789ab',
  documentNo: 'DOC-000001',
  title: 'Spec',
  description: 'integration',
  categoryId: null,
  categoryName: null,
  categoryColor: null,
  documentType: 1,
  sizeKb: 0,
  thumbnail: null,
  status: 1,
  accessCount: 0,
  sort: 0,
  lastAccessTime: null,
  currentVersion: {
    id: '01912345-6789-7abc-8def-0123456789ac',
    versionNumber: 1,
    fileId: '01912345-6789-7abc-8def-0123456789ad',
    contentHash: 'a'.repeat(64),
    sizeBytes: 12,
    changeDescription: null,
    createdAtUtc: '2026-08-02T00:00:00Z',
    uploadedByUserId: '01912345-6789-7abc-8def-0123456789ae'
  },
  tags: [],
  createdAtUtc: '2026-08-02T00:00:00Z',
  createdByUserId: '01912345-6789-7abc-8def-0123456789af',
  updatedAtUtc: null,
  updatedByUserId: null,
  deletedAtUtc: null,
  deletedByUserId: null,
  version: 2
};

describe('host-document-items api', () => {
  beforeEach(() => {
    requestMock.mockReset();
    requestBlobMock.mockReset();
  });

  it.each([['publish', 0, 1], ['archive', 1, 2], ['unarchive', 2, 0]] as const)('%s 只发送原修订一次并按发送时的文件核对回执', async (action, source, target) => {
    const current = { ...item, status: source, currentVersion: { ...item.currentVersion } };
    requestMock.mockResolvedValueOnce({ ...item, id: item.id.toUpperCase(), status: target, version: 3 });
    const signal = new AbortController().signal;
    const result = changeDocumentStatus(current, action, signal);
    current.version = 10; current.currentVersion.fileId = item.id;
    await expect(result).resolves.toMatchObject({ status: target, version: 3 });
    expect(requestMock).toHaveBeenCalledExactlyOnceWith(`/api/v1/document/host/items/${item.id}/${action}`,
      expect.objectContaining({ method: 'POST', body: JSON.stringify({ version: 2 }) }), signal, { retryUnauthorized: false });
  });
  it.each([{ id: item.currentVersion.id }, { version: 2 }, { version: 4 }, { status: 0 }, { currentVersion: null },
    { currentVersion: { ...item.currentVersion, fileId: item.id } }, { deletedAtUtc: item.createdAtUtc }])('拒绝错误归档回执 %j', async patch => {
    requestMock.mockResolvedValueOnce({ ...item, status: 2, version: 3, ...patch });
    await expect(changeDocumentStatus(item, 'archive')).rejects.toThrow('client.invalid_document_status_change');
  });
  it('非法来源状态、无文件发布和无效版本不能发请求', async () => {
    await expect(changeDocumentStatus(item, 'publish')).rejects.toThrow();
    await expect(changeDocumentStatus({ ...item, currentVersion: null, status: 0 }, 'publish')).rejects.toThrow();
    await expect(changeDocumentStatus({ ...item, version: 0 }, 'archive')).rejects.toThrow();
    expect(requestMock).not.toHaveBeenCalled();
  });
  it('lists document items', async () => {
    requestMock.mockResolvedValueOnce({
      items: [item],
      page: 1,
      pageSize: 20,
      total: 1
    });

    await expect(listDocumentItems(1, 20)).resolves.toMatchObject({ total: 1 });
    expect(requestMock).toHaveBeenCalledWith(
      '/api/v1/document/host/items?page=1&pageSize=20',
      { method: 'GET' },
      undefined
    );
  });

  it('creates and uploads document versions', async () => {
    requestMock.mockResolvedValueOnce(item);

    await expect(createDocumentItem('Spec', 'integration'))
      .resolves.toMatchObject({ title: 'Spec' });
    expect(requestMock).toHaveBeenNthCalledWith(
      1,
      '/api/v1/document/host/items',
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({
          title: 'Spec',
          description: 'integration',
          categoryId: null,
          documentType: 1,
          sort: 0,
          status: 0,
          tagIds: null,
          thumbnail: null
        })
      }),
      undefined
    );

    requestMock.mockResolvedValueOnce({ ...item, version: 3, appliedVersionId: item.currentVersion.id,
      currentVersion: { ...item.currentVersion, sizeBytes: 5 } });
    const file = new File(['hello'], 'hello.txt', { type: 'text/plain' });
    await expect(uploadDocumentVersion(item.id, file))
      .resolves.toMatchObject({ version: 3 });
    expect(requestMock).toHaveBeenNthCalledWith(
      2,
      `/api/v1/document/host/items/${item.id}/versions/upload`,
      expect.objectContaining({ method: 'POST' }),
      undefined, { retryUnauthorized: false }
    );
  });

  it('downloads and previews document content as blobs', async () => {
    const blob = new Blob(['content'], { type: 'application/pdf' });
    requestBlobMock.mockResolvedValueOnce(blob).mockResolvedValueOnce(blob);

    await expect(downloadDocumentContent(item.id)).resolves.toBe(blob);
    expect(requestBlobMock).toHaveBeenNthCalledWith(
      1,
      expect.stringMatching(new RegExp(`/api/v1/document/host/items/${item.id}/content\\?requestKey=[0-9a-f-]+$`)),
      {
        method: 'GET',
        headers: { accept: 'application/octet-stream' }
      },
      undefined
    );

    await expect(previewDocumentContent(item.id)).resolves.toBe(blob);
    expect(requestBlobMock).toHaveBeenNthCalledWith(
      2,
      expect.stringMatching(new RegExp(`/api/v1/document/host/items/${item.id}/preview\\?requestKey=[0-9a-f-]+$`)),
      {
        method: 'GET',
        headers: { accept: 'application/octet-stream' }
      },
      undefined
    );
  });

  it('标题编辑提交完整元数据并保留排序、缩略图和标签', async () => {
    requestMock.mockResolvedValueOnce(item);
    await updateDocumentItem({ ...item, visibilityMode: 'host' as const, sort: 7, thumbnail: '/cover.png',
      tags: [{ tagId: item.id, tagName: 'Important' }] }, 'Renamed', null);
    const init = requestMock.mock.calls[0]![1]!;
    expect(JSON.parse(String(init.body))).toEqual({ title: 'Renamed', description: null,
      categoryId: null, thumbnail: '/cover.png', sort: 7, tagIds: [item.id], version: item.version });
  });

  it.each([{ id: item.createdByUserId }, { appliedVersionId: null }, { appliedVersionId: undefined },
    { appliedVersionId: '00000000-0000-0000-0000-000000000000' }, { appliedVersionId: item.createdByUserId },
    { currentVersion: null }, { currentVersion: { ...item.currentVersion, sizeBytes: 1 } },
    { deletedAtUtc: item.createdAtUtc }])('首次上传拒绝文档或版本错配 %j', async change => {
    requestMock.mockResolvedValueOnce({ ...item, appliedVersionId: item.currentVersion.id, ...change });
    await expect(uploadDocumentVersion(item.id, new File(['123456789012'], 'doc.txt'))).rejects.toThrow();
  });
  it('空文件不能发起上传', async () => {
    await expect(uploadDocumentVersion(item.id, new File([], 'empty.txt'))).rejects.toThrow();
    expect(requestMock).not.toHaveBeenCalled();
  });
  it('同一文件上传重试保留请求键，重放允许文档已有更新的当前版本', async () => {
    requestMock.mockRejectedValueOnce(new Error('lost')).mockResolvedValueOnce({ ...item, appliedVersionId: item.createdByUserId });
    const file = new File(['same'], 'same.txt', { type: 'text/plain' });
    await expect(uploadDocumentVersion(item.id.toUpperCase(), file)).rejects.toThrow('lost');
    await expect(uploadDocumentVersion(item.id, file)).resolves.toMatchObject({ appliedVersionId: item.createdByUserId });
    const first = requestMock.mock.calls[0]![1]!.body as FormData;
    const second = requestMock.mock.calls[1]![1]!.body as FormData;
    expect(first.get('requestKey')).toEqual(expect.any(String));
    expect(second.get('requestKey')).toBe(first.get('requestKey'));
    requestMock.mockResolvedValueOnce({ ...item, id: item.createdByUserId, appliedVersionId: item.currentVersion.id,
      currentVersion: { ...item.currentVersion, sizeBytes: file.size } });
    await uploadDocumentVersion(item.createdByUserId, file);
    expect((requestMock.mock.calls[2]![1]!.body as FormData).get('requestKey')).not.toBe(first.get('requestKey'));
  });
  it('分页组合条件包含零值状态，并将清空值与未修改值区分', async () => {
    requestMock.mockResolvedValueOnce({ items: [], page: 3, pageSize: 10, total: 100 });
    await listDocumentItems(3, 10, { keyword: '第101条', categoryId: item.id, status: 0, documentType: 2, tagId: item.id });
    const url = new URL(String(requestMock.mock.calls[0]![0]), 'http://localhost');
    expect(Object.fromEntries(url.searchParams)).toMatchObject({ page: '3', pageSize: '10', keyword: '第101条', status: '0', documentType: '2', categoryId: item.id, tagId: item.id });
    requestMock.mockResolvedValueOnce(item);
    await updateDocumentItem({ ...item, categoryId: item.id, thumbnail: '/cover.png' }, 'Spec', null,
      { categoryId: null, thumbnail: null, tagIds: [], sort: 0 });
    expect(JSON.parse(String(requestMock.mock.calls[1]![1]!.body))).toMatchObject({ categoryId: null, thumbnail: null, tagIds: [], sort: 0 });
  });

  it.each(['text/html', 'image/svg+xml', 'application/xhtml+xml'])('活动格式 %s 按原始字节纯文本展示', mime => {
    const source = new Blob(['<script>localStorage.clear()</script>'], { type: mime });
    expect(safeDocumentPreviewBlob(source)).toMatchObject({ type: 'text/plain', size: source.size });
  });

  it('安全预览与普通下载不依赖 noopener 窗口句柄，延迟回收 URL', () => {
    vi.useFakeTimers();
    const create = vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:document');
    const revoke = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => undefined);
    const open = vi.spyOn(window, 'open').mockReturnValue(null);
    const clicked: HTMLAnchorElement[] = [];
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) { clicked.push(this); });
    try {
      openDocumentBlob(new Blob(['pdf'], { type: 'application/pdf' }));
      openDocumentBlob(new Blob(['zip'], { type: 'application/zip' }));
      openDocumentBlob(new Blob(['pdf'], { type: 'application/pdf' }), 'manual.pdf', 'download');
      expect(open).toHaveBeenCalledExactlyOnceWith('blob:document', '_blank', 'noopener,noreferrer');
      expect(clicked.map(link => link.download)).toEqual(['document.zip', 'manual.pdf']);
      expect(create.mock.calls.map(([blob]) => (blob as Blob).type)).toEqual(['application/pdf', 'application/octet-stream', 'application/octet-stream']);
      expect(revoke).not.toHaveBeenCalled();
      vi.advanceTimersByTime(60_000);
      expect(revoke).toHaveBeenCalledTimes(3);
    } finally { create.mockRestore(); revoke.mockRestore(); click.mockRestore(); open.mockRestore(); vi.useRealTimers(); }
  });

});
