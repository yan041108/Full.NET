import { beforeEach, describe, expect, it, vi } from 'vitest';
import { http } from './http';
import * as api from './workflow-definitions';
import * as runtime from './workflow-runtime';
import { workflowDefinition as definition, workflowDefinitionDraft as draft, workflowDefinitionVersion as published, workflowDefinitionCatalog as catalog, workflowStartForm, workflowStartedInstance } from '../test/workflow-definition-fixtures';
import { deferred } from '../test/data-output-fixtures';
vi.mock('./http', () => ({ http: { request: vi.fn() } }));
const other = '019bc2b1-2a40-7cc3-8992-a80de51bf298';
beforeEach(() => vi.resetAllMocks());
describe('定义管理、发布及发起契约归属', () => {
  it.each([{ rows: [definition, definition] }, { rows: [{ ...definition, draftRevision: 0 }] }, { rows: [{ ...definition, statusKey: 'unknown' }] }])('拒绝歧义或非法定义目录 %j', async ({ rows }) => { vi.mocked(http.request).mockResolvedValue(rows); await expect(runtime.listWorkflowDefinitions()).rejects.toThrow(); });
  it('详情拒绝其他资源', async () => { vi.mocked(http.request).mockResolvedValue({ ...definition, id: other }); await expect(api.getWorkflowDefinition(definition.id)).rejects.toThrow(); });
  it('创建核对规范化键并接受服务端补齐默认审批类型', async () => {
    vi.mocked(http.request).mockResolvedValue({ ...definition, draftRevision: 1, draft: { ...draft, workflowKindKey: 'approval' } });
    await expect(api.createWorkflowDefinition('\u0085PURCHASE.APPROVAL\u0085', draft)).resolves.toMatchObject({ draftRevision: 1 });
  });
  it.each([{ draftRevision: 2 }, { definitionKey: 'other' }, { version: 2 }, { latestPublishedVersionId: other }])('创建拒绝错误配置 %j', async change => { vi.mocked(http.request).mockResolvedValue({ ...definition, draftRevision: 1, ...change }); await expect(api.createWorkflowDefinition(definition.definitionKey, draft)).rejects.toThrow(); });
  it('保存冻结图配置并使用服务端标题模板规范化', async () => { const input = structuredClone(draft), saved = { ...definition, draftRevision: 3, businessTitleTemplate: '单据 {summary}' }, pending = deferred<unknown>(); vi.mocked(http.request).mockReturnValueOnce(pending.promise); const action = api.updateWorkflowDefinitionDraft(definition.id, 2, input, '\u0085单据 {summary}\u0085'); input.nodes[0]!.config.nextNodeKeys.push('late'); pending.resolve(saved); await expect(action).resolves.toMatchObject({ businessTitleTemplate: '单据 {summary}' }); expect(JSON.parse(vi.mocked(http.request).mock.calls[0]![1]!.body as string).draft.nodes[0].config.nextNodeKeys).toEqual(['approval']); });
  it.each([{ id: other }, { draftRevision: 2 }, { businessTitleTemplate: 'wrong' }])('保存拒绝错误回显 %j', async change => { vi.mocked(http.request).mockResolvedValue({ ...definition, draftRevision: 3, ...change }); await expect(api.updateWorkflowDefinitionDraft(definition.id, 2, draft)).rejects.toThrow(); });
  it('发布拒绝错误绑定表单版本', async () => { vi.mocked(http.request).mockResolvedValue({ ...published(), formVersionId: other }); await expect(api.publishWorkflowDefinition(definition.id, 2, published().formVersionId)).rejects.toThrow(); });
  it('节点目录拒绝重复类型键', async () => { vi.mocked(http.request).mockResolvedValue({ ...catalog, nodeTypes: [...catalog.nodeTypes, catalog.nodeTypes[0]!] }); await expect(api.getWorkflowNodeTypeCatalog()).rejects.toThrow(); });
  it('状态管理允许读取到同时推进的更高记录版本', async () => { vi.mocked(http.request).mockResolvedValue({ ...definition, version: 4, statusKey: 'disabled' }); await expect(api.setWorkflowDefinitionStatus(definition.id, 'disabled', 1)).resolves.toMatchObject({ version: 4 }); });
  it('历史拒绝重复编号及其他定义的版本', async () => { vi.mocked(http.request).mockResolvedValue([published(), { ...published(), id: other }]); await expect(runtime.listWorkflowDefinitionVersions(definition.id)).rejects.toThrow(); vi.mocked(http.request).mockResolvedValue([{ ...published(), definitionId: other }]); await expect(runtime.listWorkflowDefinitionVersions(definition.id)).rejects.toThrow(); });
  it('表单读取拒绝其他不可变版本', async () => { vi.mocked(http.request).mockResolvedValue({ ...workflowStartForm.version, id: other }); await expect(runtime.getWorkflowStartForm(published().formVersionId)).rejects.toThrow(); });
  it('发起冻结嵌套输入并校验业务键', async () => { const input = { summary: '采购', detail: { amount: 1 } }, pending = deferred<unknown>(); vi.mocked(http.request).mockReturnValueOnce(pending.promise); const action = runtime.startWorkflowInstance(published().id, 'purchase', 'PO-001', input, 'stable-key'); input.detail.amount = 99; pending.resolve(workflowStartedInstance); await action; expect(JSON.parse(vi.mocked(http.request).mock.calls[0]![1]!.body as string).initialValues.detail.amount).toBe(1); });
  it.each([{ definitionVersionId: other }, { businessId: 'another' }, { id: '00000000-0000-0000-0000-000000000000' }])('发起拒绝错误实例回显 %j', async change => { vi.mocked(http.request).mockResolvedValue({ ...workflowStartedInstance, ...change }); await expect(runtime.startWorkflowInstance(published().id, 'purchase', 'PO-001', {}, 'key')).rejects.toThrow(); });
  it('非法期望修订与空幂等键不发请求', async () => { await expect(api.publishWorkflowDefinition(definition.id, 0, published().formVersionId)).rejects.toThrow(); await expect(runtime.startWorkflowInstance(published().id, 'purchase', 'PO-001', {}, ' ')).rejects.toThrow(); expect(http.request).not.toHaveBeenCalled(); });
});
