import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as generated from '@fullnet/client-contracts';
import * as api from './workflow-forms';
import { deferred } from '../test/data-output-fixtures';
import { workflowForm as form, workflowFormDraft as draft, workflowFormVersion as published, workflowFormCatalog as catalog, workflowFormVersionId } from '../test/workflow-form-fixtures';
vi.mock('@fullnet/client-contracts', async original => ({ ...await original<typeof import('@fullnet/client-contracts')>(), workflowCreateForm: vi.fn(), workflowGetForm: vi.fn(), workflowListForms: vi.fn(), workflowPublishForm: vi.fn(), workflowUpdateFormDraft: vi.fn(), workflowSetFormStatus: vi.fn(), workflowListFormVersions: vi.fn(), workflowGetFormComponentCatalog: vi.fn(), workflowDeleteFormVersion: vi.fn() }));
const other = '019bc2b1-2a40-7cc3-8992-a80de51bf298';
beforeEach(() => vi.resetAllMocks());
describe('工作流表单适配层身份、并发及请求冻结', () => {
  it.each([{ rows: [form, form] }, { rows: [{ ...form, draftRevision: 0 }] }, { rows: [{ ...form, version: -1 }] }, { rows: [{ ...form, statusKey: 'unknown' }] }, { rows: [{ ...form, id: '00000000-0000-0000-0000-000000000000' }] }])('拒绝歧义或非法目录 %j', async ({ rows }) => { vi.mocked(generated.workflowListForms).mockResolvedValue(rows); await expect(api.listWorkflowForms()).rejects.toThrow(); });
  it('详情拒绝其他表单身份', async () => { vi.mocked(generated.workflowGetForm).mockResolvedValue({ ...form, id: other }); await expect(api.getWorkflowForm(form.id)).rejects.toThrow(); });
  it('创建按服务端规则规范化键并核对初始修订', async () => { vi.mocked(generated.workflowCreateForm).mockResolvedValue({ ...form, draftRevision: 1 }); await expect(api.createWorkflowForm('\u0085PURCHASE.REQUEST\u0085', draft)).resolves.toMatchObject({ formKey: form.formKey, draftRevision: 1 }); });
  it.each([{ draftRevision: 2 }, { version: 2 }, { formKey: 'other' }, { latestPublishedVersionId: workflowFormVersionId }])('创建拒绝非初始或错误回显 %j', async change => { vi.mocked(generated.workflowCreateForm).mockResolvedValue({ ...form, draftRevision: 1, ...change }); await expect(api.createWorkflowForm(form.formKey, draft)).rejects.toThrow(); });
  it('保存冻结嵌套约束，后改调用方不会更改发送值和回显依据', async () => { const input = { ...draft, sections: [{ sectionKey: 'main', fields: [{ fieldKey: 'choice', fieldTypeKey: 'select' as const, required: true, constraints: { options: [{ value: 'a', label: '原始选项' }] } }] }] }; const saved = { ...form, draftRevision: 3, draft: structuredClone(input) }, pending = deferred<typeof saved>(); vi.mocked(generated.workflowUpdateFormDraft).mockReturnValueOnce(pending.promise); const action = api.updateWorkflowFormDraft(form.id, 2, input); input.sections[0]!.fields[0]!.constraints.options[0]!.label = '后改选项'; pending.resolve(saved); await expect(action).resolves.toMatchObject({ draftRevision: 3 }); expect(vi.mocked(generated.workflowUpdateFormDraft).mock.calls[0]![1].body.draft.sections[0]!.fields[0]!.constraints).toEqual({ options: [{ value: 'a', label: '原始选项' }] }); });
  it.each([{ id: other }, { draftRevision: 2 }, { draft: { ...draft, sections: [] } }])('保存拒绝错误资源、未递增修订或草稿 %j', async change => { vi.mocked(generated.workflowUpdateFormDraft).mockResolvedValue({ ...form, draftRevision: 3, ...change }); await expect(api.updateWorkflowFormDraft(form.id, 2, draft)).rejects.toThrow(); });
  it('状态变化核对记录版本而不要求草稿修订递增', async () => { vi.mocked(generated.workflowSetFormStatus).mockResolvedValue({ ...form, version: 2, statusKey: 'disabled' }); await expect(api.setWorkflowFormStatus(form.id, 'disabled', 1)).resolves.toMatchObject({ draftRevision: 2, version: 2 }); });
  it.each([{ id: other }, { statusKey: 'active' }, { version: 1 }])('状态响应拒绝错误身份、状态和未递增版本 %j', async change => { vi.mocked(generated.workflowSetFormStatus).mockResolvedValue({ ...form, version: 2, statusKey: 'disabled', ...change }); await expect(api.setWorkflowFormStatus(form.id, 'disabled', 1)).rejects.toThrow(); });
  it('发布冻结设计修订、绑定修订、渲染器和目标列表', async () => {
    const pending = deferred<ReturnType<typeof published>>();
    vi.mocked(generated.workflowPublishForm).mockReturnValueOnce(pending.promise);
    const body = { expectedRevision: 2, expectedBindingRevision: 2, targets: ['web'], rendererHash: 'a'.repeat(64) };
    const action = api.publishWorkflowForm(form.id, body);
    body.expectedRevision = 9;
    body.targets[0] = 'changed';
    const version = { ...published(), webRenderSchemaJson: JSON.stringify({
      formConfig: { jsonVersion: 3 }, widgetList: [{ type: 'input', options: { name: 'summary' } }]
    }) };
    pending.resolve(version);
    await expect(action).resolves.toEqual(version);
    expect(vi.mocked(generated.workflowPublishForm).mock.calls[0]![1].body).toEqual({
      expectedRevision: 2, expectedBindingRevision: 2, targets: ['web'], rendererHash: 'a'.repeat(64)
    });
  });
  it('发布拒绝其他表单版本', async () => { vi.mocked(generated.workflowPublishForm).mockResolvedValue({ ...published(), formDefinitionId: other }); await expect(api.publishWorkflowForm(form.id, { expectedRevision: 2 })).rejects.toThrow(); });
  it('历史目录拒绝重复版本编号和错表单', async () => { vi.mocked(generated.workflowListFormVersions).mockResolvedValue([published(), { ...published(), id: other }]); await expect(api.listWorkflowFormVersions(form.id)).rejects.toThrow(); vi.mocked(generated.workflowListFormVersions).mockResolvedValue([{ ...published(), formDefinitionId: other }]); await expect(api.listWorkflowFormVersions(form.id)).rejects.toThrow(); });
  it('目录拒绝重复组件键', async () => { vi.mocked(generated.workflowGetFormComponentCatalog).mockResolvedValue({ ...catalog, components: [...catalog.components, ...catalog.components] }); await expect(api.getWorkflowFormComponentCatalog()).rejects.toThrow(); });
  it('非法期望修订在写入前拒绝', async () => { await expect(api.updateWorkflowFormDraft(form.id, 0, draft)).rejects.toThrow(); await expect(api.publishWorkflowForm(form.id, { expectedRevision: Number.MAX_SAFE_INTEGER })).rejects.toThrow(); expect(generated.workflowUpdateFormDraft).not.toHaveBeenCalled(); expect(generated.workflowPublishForm).not.toHaveBeenCalled(); });
  it('版本删除保持生成客户端的无内容语义', async () => { vi.mocked(generated.workflowDeleteFormVersion).mockResolvedValue(undefined); await expect(api.deleteWorkflowFormVersion(workflowFormVersionId)).resolves.toBeUndefined(); });
});
