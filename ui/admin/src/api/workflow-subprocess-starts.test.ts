import { beforeEach, describe, expect, it, vi } from 'vitest';
import { confirmPendingStart, listPendingStarts } from './workflow-subprocess-starts';
import { http } from './http';

vi.mock('./http', () => ({ http: { request: vi.fn() } }));
const id = '01912345-6789-7abc-8def-0123456789ab';
const item = {
  itemId: id, callId: '01912345-6789-7abc-8def-0123456789ac', parentInstanceId: '01912345-6789-7abc-8def-0123456789ad',
  definitionVersionId: '01912345-6789-7abc-8def-0123456789ae', nodeKey: 'work', nodeName: '测试',
  sequenceNo: 1, revision: 2, createdAtUtc: '2026-12-01T00:00:00Z'
};
const child = {
  id, activeTodoId: null, businessId: id, businessTitle: null, businessType: 'workflow.child', definitionVersionId: item.definitionVersionId,
  formVersionId: id, revision: 1, startedAtUtc: item.createdAtUtc, statusKey: 'active'
};
const signal = new AbortController().signal;
beforeEach(() => vi.clearAllMocks());

describe('待发起子流程的请求与回执', () => {
  it('仅提交绑定信息和选人，不透传列表附加属性', async () => {
    vi.mocked(http.request).mockResolvedValueOnce(child);
    const row = { ...item, starterUserId: id, initialValues: { fake: true } };
    await confirmPendingStart(row, { reviewer: [id] }, signal);
    const [path, init, sent] = vi.mocked(http.request).mock.calls[0]!;
    expect(path).toBe('/api/v1/workflow/subprocess-starts/' + id + '/confirm');
    expect(sent).toBe(signal);
    expect(JSON.parse(String(init?.body))).toEqual({ parentInstanceId: item.parentInstanceId, callId: item.callId,
      definitionVersionId: item.definitionVersionId, expectedRevision: 2, assigneeSelections: { reviewer: [id] } });
  });
  it('允许过滤后为空的页，拒绝错页和重复项', async () => {
    const empty = { page: 1, hasMore: true, items: [] };
    vi.mocked(http.request).mockResolvedValueOnce(empty).mockResolvedValueOnce(empty).mockResolvedValueOnce({ ...empty, items: [item, item] });
    expect(await listPendingStarts(1, signal)).toEqual(empty);
    await expect(listPendingStarts(2, signal)).rejects.toThrow();
    await expect(listPendingStarts(1, signal)).rejects.toThrow();
  });
  it('拒绝过期修订、其他子项和错误版本的回执', async () => {
    await expect(confirmPendingStart({ ...item, revision: 0 }, {}, signal)).rejects.toThrow();
    expect(http.request).not.toHaveBeenCalled();
    vi.mocked(http.request).mockResolvedValueOnce({ ...child, businessId: item.parentInstanceId })
      .mockResolvedValueOnce({ ...child, definitionVersionId: item.parentInstanceId });
    await expect(confirmPendingStart(item, {}, signal)).rejects.toThrow();
    await expect(confirmPendingStart(item, {}, signal)).rejects.toThrow();
  });
});
