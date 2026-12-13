import { beforeEach, describe, expect, it, vi } from 'vitest';
import { http } from './http';
import { createDocumentPreviewTask, getDocumentPreviewTask } from './document-preview-tasks';
import { getDocumentSharePreviewTaskByCode } from './document-shares';
import { documentPreviewTask as task, publicDocumentPreviewTask } from '../test/task-lifecycle-fixtures';
import { deferred } from '../test/data-output-fixtures';
vi.mock('./http', () => ({ http: { request: vi.fn(), requestBlob: vi.fn() } }));
const request = vi.mocked(http.request);
const other = '019bc2b1-2a40-7cc3-8992-a80de51bf298';
beforeEach(() => vi.resetAllMocks());
describe('文档预览任务响应归属', () => {
  it.each([['后台', (signal: AbortSignal) => getDocumentPreviewTask(task.id, signal)],
    ['公开分享', (signal: AbortSignal) => getDocumentSharePreviewTaskByCode('SHARE', task.id, { password: 'secret' }, signal)]])(
    '%s详情拒绝结构合法的其他任务', async (source, read) => {
      request.mockResolvedValue({ ...(source === '公开分享' ? publicDocumentPreviewTask : task), id: other });
      await expect(read(new AbortController().signal)).rejects.toThrow(/^client\.invalid_document_preview_task_identity$/u);
    });
  it.each([['后台', (signal: AbortSignal) => getDocumentPreviewTask(task.id, signal)],
    ['公开分享', (signal: AbortSignal) => getDocumentSharePreviewTaskByCode('SHARE', task.id, {}, signal)]])(
    '%s详情接受UUID大小写等价并保持信号', async (source, read) => {
      request.mockResolvedValue({ ...(source === '公开分享' ? publicDocumentPreviewTask : task), id: task.id.toUpperCase() }); const signal = new AbortController().signal;
      await expect(read(signal)).resolves.toMatchObject({ id: task.id.toUpperCase() });
      expect(request.mock.calls[0]?.[2]).toBe(signal);
    });
  it.each([{ documentItemId: other }, { versionId: null }, { versionId: '00000000-0000-0000-0000-000000000000' },
    { sourceFileId: '00000000-0000-0000-0000-000000000000' }])('当前版本创建拒绝文档错配或缺失具体文件版本 %j', async change => {
    request.mockResolvedValue({ ...task, versionId: other, ...change });
    await expect(createDocumentPreviewTask({ documentItemId: task.documentItemId })).rejects.toThrow(/^client\.invalid_document_preview_task_identity$/u);
  });
  it('指定版本也必须精确匹配，UUID大小写兼容', async () => {
    request.mockResolvedValueOnce({ ...task, versionId: null }).mockResolvedValueOnce({ ...task, documentItemId: task.documentItemId.toUpperCase(), versionId: other.toUpperCase() });
    await expect(createDocumentPreviewTask({ documentItemId: task.documentItemId, versionId: other })).rejects.toThrow(/^client\.invalid_document_preview_task_identity$/u);
    const signal = new AbortController().signal;
    await expect(createDocumentPreviewTask({ documentItemId: task.documentItemId, versionId: other }, signal)).resolves.toMatchObject({ versionId: other.toUpperCase() });
    expect(request.mock.calls[1]?.[2]).toBe(signal);
  });
  it('当前版本由服务端锁定后返回非空版本，显式 null 与省略等价', async () => {
    const created = { ...task, versionId: other };
    request.mockResolvedValue(created);
    await expect(createDocumentPreviewTask({ documentItemId: task.documentItemId })).resolves.toEqual(created);
    await expect(createDocumentPreviewTask({ documentItemId: task.documentItemId, versionId: null })).resolves.toEqual(created);
  });
  it.each(['documentItemId', 'versionId'] as const)('调用方在途修改%s不改变原创建回包归属', async field => {
    const pending = deferred<typeof task>(); request.mockReturnValueOnce(pending.promise);
    const body = { documentItemId: task.documentItemId, versionId: task.id };
    const result = createDocumentPreviewTask(body); body[field] = other; pending.resolve({ ...task, versionId: task.id });
    await expect(result).resolves.toEqual({ ...task, versionId: task.id });
    expect(JSON.parse(request.mock.calls[0]?.[1]?.body as string)).toEqual({ documentItemId: task.documentItemId, versionId: task.id });
  });
  it.each(['documentItemId', 'versionId'] as const)('不能用在途修改后的%s为其他创建结果背书', async field => {
    const pending = deferred<typeof task>(); request.mockReturnValueOnce(pending.promise);
    const body = { documentItemId: task.documentItemId, versionId: task.id };
    const result = createDocumentPreviewTask(body); body[field] = other; pending.resolve({ ...task, versionId: task.id, [field]: other });
    await expect(result).rejects.toThrow(/^client\.invalid_document_preview_task_identity$/u);
  });
});
