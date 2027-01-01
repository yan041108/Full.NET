import { beforeEach, describe, expect, it, vi } from 'vitest';
import { getSubprocessAsset, listSubprocessDefinitions, listSubprocessVersions } from './workflow-subprocesses';
import { http } from './http';
vi.mock('./http', () => ({ http: { request: vi.fn() } }));
const id = '11111111-1111-4111-8111-111111111111'; const now = '2026-10-26T00:00:00Z';
const field = { fieldKey: 'title', fieldTypeKey: 'text', required: false, constraints: {} };
const schema = { schemaVersion: 1, adapterVersion: 1, sections: [{ sectionKey: 'main', fields: [field] }] };
const draft = { schemaVersion: 1, workflowKindKey: 'automation', nodes: [{ nodeKey: 'start', nodeTypeKey: 'start', nodeSchemaVersion: 1, config: {} }] };
const definition = { id, definitionKey: 'child', draft, draftRevision: 1, latestPublishedVersionId: id, businessTitleTemplate: null, statusKey: 'active', version: 1, createdAtUtc: now, updatedAtUtc: null };
const version = { id, definitionId: id, formVersionId: id, versionNumber: 1, schemaVersion: 1, canonicalJson: JSON.stringify(draft), contentHash: 'a'.repeat(64), businessTitleTemplate: null, publishedById: id, publishedAtUtc: now };
const form = { id, formDefinitionId: id, versionNumber: 1, schemaVersion: 1, adapterVersion: 1, componentCatalogVersion: 1, formSchemaJson: JSON.stringify(schema), webRenderSchemaJson: '{}', contentHash: 'a'.repeat(64), publishedById: id, publishedAtUtc: now };
const parent = 'abcdef01-abcd-4abc-8abc-111111111111';
const versionId = (index: number) => `00000000-0000-4000-8000-${String(index).padStart(12, '0')}`;
const linked = (key: string, children: string[], definitionId = id) => ({
  ...version, id: key, definitionId,
  canonicalJson: JSON.stringify({ ...draft, nodes: children.map((value, index) => ({
    nodeKey: 'child' + index, nodeTypeKey: 'process.subprocess', config: { subprocessPolicy: { definitionVersionId: value } }
  })) })
});
beforeEach(() => vi.resetAllMocks());
describe('子流程真实发布资产客户端', () => {
  it('只保留活动且已发布定义，版本请求保留取消信号', async () => {
    vi.mocked(http.request).mockResolvedValueOnce([definition, { ...definition, statusKey: 'disabled' }, { ...definition, latestPublishedVersionId: null }]);
    expect(await listSubprocessDefinitions()).toEqual([definition]);
    const controller = new AbortController(); vi.mocked(http.request).mockResolvedValueOnce([version]);
    expect(await listSubprocessVersions(id, controller.signal)).toEqual([version]);
    expect(http.request).toHaveBeenLastCalledWith(`/api/v1/workflow/definitions/${id}/versions`, expect.objectContaining({ method: 'GET' }), controller.signal);
  });
  it('按固定版本读取真实表单，返回最小字段投影', async () => {
    vi.mocked(http.request).mockResolvedValueOnce(version).mockResolvedValueOnce(form);
    expect(await getSubprocessAsset(id)).toEqual({ definitionId: id, versionId: id, fields: [field] });
    expect(http.request).toHaveBeenNthCalledWith(1, `/api/v1/workflow/definition-versions/${id}`, expect.objectContaining({ method: 'GET' }), undefined);
    expect(http.request).toHaveBeenNthCalledWith(2, `/api/v1/workflow/form-versions/${id}`, expect.objectContaining({ method: 'GET' }), undefined);
  });
  it.each(['business.command', 'process.collaboration'])('仅根流程可用的 %s 节点禁止作为子流程，不读取表单', async nodeTypeKey => {
    const invalid = { ...draft, nodes: [{ ...draft.nodes[0], nodeTypeKey }] };
    vi.mocked(http.request).mockResolvedValueOnce({ ...version, canonicalJson: JSON.stringify(invalid) });
    expect(await getSubprocessAsset(id)).toMatchObject({ referenceIssue: 'rootOnly', fields: [] });
    expect(http.request).toHaveBeenCalledTimes(1);
  });
  const selection = { sources: [{ resolverKindKey: 'starter_selected_users' }] };
  it.each([
    ['human.approval', { assigneePolicy: selection }],
    ['human.group_approval', { groups: [{}, { assigneePolicy: selection }] }],
    ['notify.cc', { recipientPolicy: selection }]
  ] as const)('识别 %s 的发起人选人要求', async (nodeTypeKey, config) => {
    const canonicalJson = JSON.stringify({ ...draft, nodes: [{ nodeTypeKey, config }] });
    vi.mocked(http.request).mockResolvedValueOnce({ ...version, canonicalJson }).mockResolvedValueOnce(form);
    expect((await getSubprocessAsset(id)).requiresManualStart).toBe(true);
  });
  it('孙流程的选人要求不改变子流程本身的发起方式', async () => {
    const canonicalJson = JSON.stringify({ ...draft, nodes: [{ nodeTypeKey: 'human.task', config: { assigneePolicy: selection } }] });
    vi.mocked(http.request).mockResolvedValueOnce(linked(id, [versionId(1)]))
      .mockResolvedValueOnce({ ...version, id: versionId(1), canonicalJson }).mockResolvedValueOnce(form);
    expect((await getSubprocessAsset(id)).requiresManualStart).toBeUndefined();
  });
  it('当前定义的历史版本也禁止引用，不读取该版本的表单', async () => {
    vi.mocked(http.request).mockResolvedValueOnce({ ...version, definitionId: parent });
    expect((await getSubprocessAsset(id, undefined, parent.toUpperCase())).referenceIssue).toBe('cycle');
    expect(http.request).toHaveBeenCalledTimes(1);
  });
  it('经多层子流程回到父定义时停止，引用路径上的每个请求都支持取消', async () => {
    const { signal } = new AbortController();
    vi.mocked(http.request).mockResolvedValueOnce(linked(id, [versionId(1)]))
      .mockResolvedValueOnce(linked(versionId(1), [versionId(2)]))
      .mockResolvedValueOnce(linked(versionId(2), [], parent));
    expect((await getSubprocessAsset(id, signal, parent)).referenceIssue).toBe('cycle');
    expect(http.request).toHaveBeenCalledTimes(3);
    expect(vi.mocked(http.request).mock.calls.every(call => call[2] === signal)).toBe(true);
  });
  it('子版本之间成环时不再次请求路径上的资产', async () => {
    vi.mocked(http.request).mockResolvedValueOnce(linked(id, [versionId(1)])).mockResolvedValueOnce(linked(versionId(1), [id]));
    expect((await getSubprocessAsset(id, undefined, parent)).referenceIssue).toBe('cycle');
    expect(http.request).toHaveBeenCalledTimes(2);
  });
  it.each([5, 6])('共享叶子只读取一次，另一条路径有 %i 个中间节点时仍按最长路径检查', async (length) => {
    const leaf = versionId(9);
    vi.mocked(http.request).mockResolvedValueOnce(linked(id, [leaf, versionId(1)])).mockResolvedValueOnce(linked(leaf, []));
    for (let i = 1; i <= length; i++) {
      vi.mocked(http.request).mockResolvedValueOnce(linked(versionId(i), [i === length ? leaf : versionId(i + 1)]));
    }
    if (length === 5) vi.mocked(http.request).mockResolvedValueOnce(form);
    const asset = await getSubprocessAsset(id, undefined, parent);
    expect(asset.referenceIssue).toBe(length === 5 ? undefined : 'limit');
    expect(asset.fields).toEqual(length === 5 ? [field] : []);
    expect(http.request).toHaveBeenCalledTimes(8);
  });
  it('超出版本预算时不逐个读取后代', async () => {
    vi.mocked(http.request).mockResolvedValueOnce(linked(id, Array.from({ length: 128 }, (_, index) => versionId(index))));
    expect((await getSubprocessAsset(id, undefined, parent)).referenceIssue).toBe('limit');
    expect(http.request).toHaveBeenCalledTimes(1);
  });
  it('引用损坏或读取到不同版本时拒绝继续加载表单', async () => {
    vi.mocked(http.request).mockResolvedValueOnce(linked(id, ['invalid']));
    await expect(getSubprocessAsset(id, undefined, parent)).rejects.toThrow('client.invalid_workflow_subprocess_asset');
    vi.mocked(http.request).mockResolvedValueOnce(linked(id, [versionId(1)])).mockResolvedValueOnce(linked(versionId(2), []));
    await expect(getSubprocessAsset(id, undefined, parent)).rejects.toThrow('client.invalid_workflow_subprocess_asset');
    expect(http.request).toHaveBeenCalledTimes(3);
  });
  it('建图中止后不再请求其他子版本和表单', async () => {
    const controller = new AbortController();
    vi.mocked(http.request).mockResolvedValueOnce(linked(id, [versionId(1), versionId(2)]))
      .mockImplementationOnce(async () => { controller.abort(); return linked(versionId(1), []); });
    await expect(getSubprocessAsset(id, controller.signal, parent)).rejects.toMatchObject({ name: 'AbortError' });
    expect(http.request).toHaveBeenCalledTimes(2);
  });
  it('拒绝损坏表单或缺失真实发布元数据', async () => {
    vi.mocked(http.request).mockResolvedValueOnce(version).mockResolvedValueOnce({ ...form, formSchemaJson: '{}' });
    await expect(getSubprocessAsset(id)).rejects.toThrow();
    vi.mocked(http.request).mockResolvedValueOnce({ id }); await expect(getSubprocessAsset(id)).rejects.toThrow();
  });
});
