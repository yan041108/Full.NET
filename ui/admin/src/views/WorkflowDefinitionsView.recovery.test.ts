import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, h, reactive } from 'vue';
import { routeLocationKey } from 'vue-router';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { ElButton, ElDrawer } from 'element-plus';
import type { WorkflowDefinitionDraft, WorkflowDefinitionResponse, WorkflowDefinitionVersionResponse, WorkflowSubmission } from '@fullnet/client-contracts';
import { getWorkflowStarterSelections, listWorkflowStarterSelectionCandidates } from '../api/workflow-starter-selections';
import WorkflowStarterSelectionPicker from '../workflow/WorkflowStarterSelectionPicker.vue';
import View from './WorkflowDefinitionsView.vue';
import * as api from '../api/workflow-definitions';
import * as runtime from '../api/workflow-runtime';
import * as forms from '../api/workflow-forms';
import { showProblem, showSuccess } from '../feedback/fullNetMessage';
import { createShareSession } from '../test/document-share-fixtures';
import { deferred } from '../test/data-output-fixtures';
import { workflowDefinition as definition, workflowDefinitionDraft as draft, workflowDefinitionCatalog as catalog, workflowDefinitionVersion as published, workflowStartForm, workflowStartedInstance } from '../test/workflow-definition-fixtures';
import { workflowForm } from '../test/workflow-form-fixtures';
vi.mock('../api/workflow-definitions', () => ({ createWorkflowDefinition: vi.fn(), getWorkflowDefinition: vi.fn(), getWorkflowNodeTypeCatalog: vi.fn(), updateWorkflowDefinitionDraft: vi.fn(), publishWorkflowDefinition: vi.fn(), setWorkflowDefinitionStatus: vi.fn(), deleteWorkflowDefinitionVersion: vi.fn() }));
vi.mock('../api/workflow-starter-selections', () => ({
  getWorkflowStarterSelections: vi.fn(async (id: string) => ({ definitionVersionId: id, items: [] })),
  listWorkflowStarterSelectionCandidates: vi.fn()
}));
vi.mock('../api/workflow-runtime', () => ({ listWorkflowDefinitions: vi.fn(), listWorkflowDefinitionVersions: vi.fn(), getWorkflowStartForm: vi.fn(), startWorkflowInstance: vi.fn() }));
vi.mock('../api/workflow-forms', () => ({ listWorkflowForms: vi.fn() }));
vi.mock('../feedback/fullNetMessage', () => ({ showSuccess: vi.fn(), showWarning: vi.fn(), showProblem: vi.fn() }));
const readDraft = vi.fn<() => WorkflowDefinitionDraft>(), Designer = defineComponent({ name: 'WorkflowVue3Designer', props: ['modelValue', 'disabled', 'enabledNodeTypes', 'gatewayFields'], setup(_, { expose }) { expose({ readDraft }); return () => h('div', { 'data-testid': 'definition-designer' }); } });
const permissions = ['read', 'create', 'update', 'publish', 'manage_status', 'delete_version'].map(key => 'workflow.definitions.' + key).concat(['workflow.forms.read', 'workflow.instances.start']), failure = { status: 503, code: 'fixture.unavailable', title: '暂时不可用' };
let wrapper: VueWrapper;
async function setup(granted = permissions) { const context = createShareSession(granted), route = reactive({ name: 'workflow-definitions', params: {}, query: {} }); wrapper = mount(View, { global: { plugins: [context.pinia], provide: { [routeLocationKey as symbol]: route }, stubs: { WorkflowVue3Designer: Designer } } }); await flushPromises(); return { ...context, route }; }
interface State { definitions: WorkflowDefinitionResponse[]; versions: WorkflowDefinitionVersionResponse[]; editingDefinition?: WorkflowDefinitionResponse; creating: boolean; definitionKey: string; businessTitleTemplate: string; publishFormVersionId: string; gatewayFields: Array<{ fieldKey: string }>; catalogReady: boolean; editorReady: boolean; formsReady: boolean; gatewayReady: boolean; versionsReady: boolean; startReady: boolean; selectedVersion?: WorkflowDefinitionVersionResponse; businessType: string; businessId: string; initialValues: WorkflowSubmission; createBlocked: boolean; receipt?: { outcome: string; kind: string }; busy: boolean;
  loadDefinitions: () => Promise<void>; openCreate: () => void; closeCreate: () => void; submitCreate: () => Promise<void>; openEditor: (row: WorkflowDefinitionResponse) => Promise<void>; reloadEditor: () => Promise<void>; closeEditor: () => void; saveDefinitionDraft: () => Promise<void>; publishDefinition: () => Promise<void>; loadPublishForms: () => Promise<void>; loadGatewayFields: () => Promise<void>; changeDefinitionStatus: (row: WorkflowDefinitionResponse, status: 'active' | 'disabled' | 'archived') => Promise<void>; openVersions: (row: WorkflowDefinitionResponse) => Promise<void>; loadVersions: () => Promise<void>; removeDefinitionVersion: (row: WorkflowDefinitionVersionResponse) => Promise<void>; openStart: (row: WorkflowDefinitionVersionResponse) => Promise<void>; reloadStart: () => Promise<void>; closeStart: () => void; submitStart: () => Promise<void>; recover: (key: string) => void; finishRecovery: (yes: boolean) => void; }
const state = () => wrapper.vm as unknown as State;
async function startWindow() { await state().openVersions(definition); await state().openStart(published()); state().businessType = 'purchase'; state().businessId = 'PO-001'; state().initialValues = { summary: '采购' }; await flushPromises(); }
beforeEach(() => { vi.resetAllMocks(); readDraft.mockReturnValue(draft); vi.mocked(runtime.listWorkflowDefinitions).mockResolvedValue([definition]); vi.mocked(api.getWorkflowDefinition).mockResolvedValue(definition); vi.mocked(api.getWorkflowNodeTypeCatalog).mockResolvedValue(catalog); vi.mocked(forms.listWorkflowForms).mockResolvedValue([{ ...workflowForm, latestPublishedVersionId: workflowStartForm.version.id }]); vi.mocked(runtime.getWorkflowStartForm).mockResolvedValue(workflowStartForm); vi.mocked(runtime.listWorkflowDefinitionVersions).mockResolvedValue([published()]); vi.mocked(api.publishWorkflowDefinition).mockResolvedValue(published()); vi.mocked(api.updateWorkflowDefinitionDraft).mockImplementation(async (_id, revision, value, title) => ({ ...definition, draftRevision: revision + 1, draft: value, businessTitleTemplate: title?.trim() || null })); vi.mocked(runtime.startWorkflowInstance).mockResolvedValue(workflowStartedInstance); });
afterEach(() => { wrapper?.unmount(); vi.restoreAllMocks(); });
describe('定义管理及实例发起全流程恢复', () => {
  it('没有父 Read 不读取也不能直接执行写入', async () => { await setup(permissions.filter(key => key !== 'workflow.definitions.read')); state().openCreate(); await state().openEditor(definition); expect(runtime.listWorkflowDefinitions).not.toHaveBeenCalled(); expect(api.getWorkflowDefinition).not.toHaveBeenCalled(); expect(wrapper.find('[data-testid="workflow-definition-create"]').exists()).toBe(false); });
  it('目录失败保留确认行并暂停旧行操作', async () => { await setup(); vi.mocked(runtime.listWorkflowDefinitions).mockRejectedValueOnce(failure); await state().loadDefinitions(); await state().changeDefinitionStatus(definition, 'disabled'); expect(state().definitions).toHaveLength(1); expect(state().catalogReady).toBe(false); expect(api.setWorkflowDefinitionStatus).not.toHaveBeenCalled(); });
  it('创建成功后目录失败保留回执，不自动打开无权编辑器', async () => { await setup(permissions.filter(key => key !== 'workflow.definitions.update')); state().openCreate(); state().definitionKey = 'purchase.next'; vi.mocked(api.createWorkflowDefinition).mockResolvedValueOnce({ ...definition, id: '019bc2b1-2a40-7cc3-8992-a80de51bf298', definitionKey: 'purchase.next', draftRevision: 1 }); vi.mocked(runtime.listWorkflowDefinitions).mockRejectedValueOnce(failure); await state().submitCreate(); expect(state().receipt?.outcome).toBe('succeeded'); expect(api.getWorkflowDefinition).not.toHaveBeenCalled(); });
  it('未知创建关闭重开仍需确认，解锁不发送创建', async () => { await setup(); state().openCreate(); state().definitionKey = 'purchase.next'; vi.mocked(api.createWorkflowDefinition).mockRejectedValueOnce(failure); await state().submitCreate(); state().closeCreate(); state().openCreate(); state().definitionKey = 'purchase.other'; await state().submitCreate(); expect(api.createWorkflowDefinition).toHaveBeenCalledOnce(); state().recover('create'); state().finishRecovery(true); expect(state().createBlocked).toBe(false); expect(api.createWorkflowDefinition).toHaveBeenCalledOnce(); });
  it('辅助表单目录失败不丢弃已读取编辑器，重试不重新读取定义', async () => { await setup(); vi.mocked(forms.listWorkflowForms).mockRejectedValueOnce(failure); await state().openEditor(definition); expect(state().editorReady).toBe(true); expect(state().formsReady).toBe(false); await state().loadPublishForms(); expect(state().formsReady).toBe(true); expect(api.getWorkflowDefinition).toHaveBeenCalledOnce(); });
  it('没有表单读取权限只读取定义和节点目录', async () => { await setup(permissions.filter(key => key !== 'workflow.forms.read')); await state().openEditor(definition); expect(state().editorReady).toBe(true); expect(forms.listWorkflowForms).not.toHaveBeenCalled(); expect(runtime.getWorkflowStartForm).not.toHaveBeenCalled(); });
  it('旧表单版本迟到不能覆盖后来选择的网关字段', async () => { const nextSchema = { ...workflowStartForm.schema, sections: [{ sectionKey: 'next', fields: [{ ...workflowStartForm.schema.sections[0]!.fields[0]!, fieldKey: 'nextSummary' }] }] }, next = { version: { ...workflowStartForm.version, id: '019bc2b1-2a40-7cc3-8992-a80de51bf297', formDefinitionId: '019bc2b1-2a40-7cc3-8992-a80de51bf298', formSchemaJson: JSON.stringify(nextSchema), webRenderSchemaJson: JSON.stringify(nextSchema) }, schema: nextSchema }, pending = deferred<typeof workflowStartForm>(); vi.mocked(forms.listWorkflowForms).mockResolvedValue([{ ...workflowForm, latestPublishedVersionId: workflowStartForm.version.id }, { ...workflowForm, id: next.version.formDefinitionId, formKey: 'purchase.next', latestPublishedVersionId: next.version.id }]); await setup(); vi.mocked(runtime.getWorkflowStartForm).mockReturnValueOnce(pending.promise); const opening = state().openEditor(definition); await flushPromises(); state().publishFormVersionId = next.version.id; vi.mocked(runtime.getWorkflowStartForm).mockResolvedValueOnce(next); await state().loadGatewayFields(); pending.resolve(workflowStartForm); await opening; expect(state().gatewayFields.map(field => field.fieldKey)).toEqual(['nextSummary']); expect(state().gatewayReady).toBe(true); });
  it('详情失败保留编辑容器并可重新读取', async () => { await setup(); vi.mocked(api.getWorkflowDefinition).mockRejectedValueOnce(failure); await state().openEditor(definition); expect(wrapper.find('[data-testid="workflow-definition-reload-editor"]').exists()).toBe(true); await state().reloadEditor(); expect(state().editorReady).toBe(true); });
  it('同草稿修订重读保留手写标题模板', async () => { await setup(); await state().openEditor(definition); state().businessTitleTemplate = '手写 {summary}'; await state().reloadEditor(); expect(state().businessTitleTemplate).toBe('手写 {summary}'); });
  it('保存推进草稿修订但不虚构记录版本', async () => { await setup(); await state().openEditor(definition); state().businessTitleTemplate = '单据 {summary}'; await flushPromises(); await state().saveDefinitionDraft(); expect(state().editingDefinition).toMatchObject({ draftRevision: 3, version: 1, businessTitleTemplate: '单据 {summary}' }); expect(state().receipt?.outcome).toBe('succeeded'); });
  it('发布未保存的图或标题时先提示保存，不静默发布旧草稿', async () => { await setup(); await state().openEditor(definition); state().businessTitleTemplate = 'dirty'; await state().publishDefinition(); expect(api.publishWorkflowDefinition).not.toHaveBeenCalled(); });
  it('发布接受编译补齐字段策略，补读失败仍保持成功', async () => { await setup(); await state().openEditor(definition); vi.mocked(runtime.listWorkflowDefinitions).mockRejectedValueOnce(failure); await state().publishDefinition(); expect(state().receipt?.outcome).toBe('succeeded'); expect(state().editingDefinition?.draftRevision).toBe(3); expect(state().definitions[0]?.latestPublishedVersionId).toBe(published().id); });
  it('发布错表单绑定或编译图内容不能确认为成功', async () => { await setup(); await state().openEditor(definition); vi.mocked(api.publishWorkflowDefinition).mockResolvedValueOnce({ ...published(), canonicalJson: JSON.stringify({ ...draft, nodes: [] }) }); await state().publishDefinition();
    expect(state().receipt?.outcome).toBe('unconfirmed');
    expect(showSuccess).not.toHaveBeenCalled();
    expect(showProblem).toHaveBeenCalledWith(expect.objectContaining({ title: expect.stringContaining('结果未确认') }), expect.stringContaining('结果未确认'));
  });
  it('未知保存只有同修订重读时仍不能直接重发', async () => { await setup(); await state().openEditor(definition); vi.mocked(api.updateWorkflowDefinitionDraft).mockRejectedValueOnce(failure); await state().saveDefinitionDraft(); await state().reloadEditor(); await state().saveDefinitionDraft(); expect(api.updateWorkflowDefinitionDraft).toHaveBeenCalledOnce(); });
  it('删除失败不提示成功且不自动重发', async () => { await setup(); await state().openVersions(definition); vi.mocked(api.deleteWorkflowDefinitionVersion).mockRejectedValueOnce({ status: 409, code: 'workflow.version_in_use', title: '正在使用' }); await state().removeDefinitionVersion(published()); expect(state().receipt?.outcome).toBe('failed'); expect(showSuccess).not.toHaveBeenCalled(); });
  it('未知删除非最新版本经缺席确认后拒绝旧目录复活', async () => { const latest = { ...published(), id: '019bc2b1-2a40-7cc3-8992-a80de51bf298', versionNumber: 2 }, parent = { ...definition, latestPublishedVersionId: latest.id }; vi.mocked(runtime.listWorkflowDefinitions).mockResolvedValue([parent]); vi.mocked(api.getWorkflowDefinition).mockResolvedValue(parent); vi.mocked(runtime.listWorkflowDefinitionVersions).mockResolvedValue([latest, published()]); await setup(); await state().openVersions(parent); vi.mocked(api.deleteWorkflowDefinitionVersion).mockRejectedValueOnce(failure); await state().removeDefinitionVersion(published()); vi.mocked(runtime.listWorkflowDefinitionVersions).mockResolvedValueOnce([latest]); await state().loadVersions(); await state().loadVersions(); expect(state().versionsReady).toBe(false); expect(state().versions.map(row => row.id)).toEqual([latest.id]); });
  it('人工解锁未知删除后权威目录确认缺席仍能阻止旧响应复活', async () => { const latest = { ...published(), id: '019bc2b1-2a40-7cc3-8992-a80de51bf298', versionNumber: 2 }, parent = { ...definition, latestPublishedVersionId: latest.id }; vi.mocked(runtime.listWorkflowDefinitions).mockResolvedValue([parent]); vi.mocked(api.getWorkflowDefinition).mockResolvedValue(parent); vi.mocked(runtime.listWorkflowDefinitionVersions).mockResolvedValue([latest, published()]); await setup(); await state().openVersions(parent); vi.mocked(api.deleteWorkflowDefinitionVersion).mockRejectedValueOnce(failure); await state().removeDefinitionVersion(published()); state().recover('delete:' + published().id); state().finishRecovery(true); vi.mocked(runtime.listWorkflowDefinitionVersions).mockResolvedValueOnce([latest]); await state().loadVersions(); expect(state().versionsReady).toBe(true); await state().loadVersions(); expect(state().versionsReady).toBe(false); expect(state().versions.map(row => row.id)).toEqual([latest.id]); });
  it('发起还需要真实表单读取权限，不能只显示后再收403', async () => { await setup(permissions.filter(key => key !== 'workflow.forms.read')); await state().openVersions(definition); await state().openStart(published()); expect(runtime.getWorkflowStartForm).not.toHaveBeenCalled(); expect(wrapper.find('[data-testid="workflow-definition-start"]').exists()).toBe(false); });
  it('发起表单读取失败保留抽屉并提供重读', async () => { await setup(); await state().openVersions(definition); vi.mocked(runtime.getWorkflowStartForm).mockRejectedValueOnce(failure); await state().openStart(published()); expect(state().selectedVersion?.id).toBe(published().id); expect(state().startReady).toBe(false); await state().reloadStart(); expect(state().startReady).toBe(true); });
  it('同一发起重试复用冻结输入和幂等键，未知结果先拦住直接重发', async () => { await setup(); await startWindow(); vi.mocked(runtime.startWorkflowInstance).mockRejectedValueOnce(failure); await state().submitStart(); const first = vi.mocked(runtime.startWorkflowInstance).mock.calls[0]!; await state().submitStart(); expect(runtime.startWorkflowInstance).toHaveBeenCalledOnce(); state().recover('start:' + published().id); state().finishRecovery(true); await state().submitStart(); expect(vi.mocked(runtime.startWorkflowInstance).mock.calls[1]!.slice(0, 5)).toEqual(first.slice(0, 5)); });
  it('发起失败触发状态重渲染时仍保留真实表单输入', async () => { await setup(); await startWindow(); const input = wrapper.get('[data-field-key="summary"] input'); await input.setValue('需要保留的采购理由'); vi.mocked(runtime.startWorkflowInstance).mockRejectedValueOnce(failure); await state().submitStart(); await flushPromises(); expect((wrapper.get('[data-field-key="summary"] input').element as HTMLInputElement).value).toBe('需要保留的采购理由'); expect(state().initialValues.summary).toBe('需要保留的采购理由'); });
  it('发起成功关闭抽屉并保留成功回执', async () => { await setup(); await startWindow(); await state().submitStart(); expect(state().selectedVersion).toBeUndefined(); expect(state().receipt).toMatchObject({ kind: 'start', outcome: 'succeeded' }); });
  it('关闭在途发起后迟到成功不能关闭新抽屉或补写结果', async () => { await setup(); await startWindow(); const pending = deferred<typeof workflowStartedInstance>(); vi.mocked(runtime.startWorkflowInstance).mockReturnValueOnce(pending.promise); const action = state().submitStart(); await vi.waitFor(() => expect(runtime.startWorkflowInstance).toHaveBeenCalledOnce()); state().closeStart(); await state().openStart(published()); pending.resolve(workflowStartedInstance); await action; expect(state().selectedVersion?.id).toBe(published().id); expect(state().receipt?.outcome).toBe('unconfirmed'); });
  it('撤权后恢复同一会话仍需确认，重填同一申请复用原键，切换会话后清除', async () => {
    const { session } = await setup();
    await startWindow();
    vi.mocked(runtime.startWorkflowInstance).mockRejectedValue(failure);
    await state().submitStart();
    const first = vi.mocked(runtime.startWorkflowInstance).mock.calls[0]!;
    session.currentUser = { ...session.currentUser!, permissions: [] };
    await flushPromises();
    expect(state().selectedVersion).toBeUndefined();
    session.currentUser = { ...session.currentUser!, permissions };
    await flushPromises();
    await startWindow();
    await state().submitStart();
    expect(runtime.startWorkflowInstance).toHaveBeenCalledOnce();
    state().recover('start:' + published().id);
    state().finishRecovery(true);
    await state().submitStart();
    expect(vi.mocked(runtime.startWorkflowInstance).mock.calls[1]![4]).toBe(first[4]);
    session.currentUser = { ...session.currentUser!, sessionId: '019bc2b1-2a40-7cc3-8992-a80de51bf298' };
    await flushPromises();
    await startWindow();
    await state().submitStart();
    expect(runtime.startWorkflowInstance).toHaveBeenCalledTimes(3);
    expect(vi.mocked(runtime.startWorkflowInstance).mock.calls[2]![4]).not.toBe(first[4]);
  });
  it('替换办理人使用新键，关闭重开后旧选择回调失效', async () => {
    await setup();
    const firstUser = published().publishedById;
    const secondUser = '019bc2b1-2a40-7cc3-8992-a80de51bf287';
    vi.mocked(getWorkflowStarterSelections).mockResolvedValue({
      definitionVersionId: published().id,
      items: [{ selectionKey: 'approval', nodeKey: 'approval', nodeName: '审批人', modeKey: 'single', maximumUsers: 1, rangeKey: 'all' }]
    });
    vi.mocked(listWorkflowStarterSelectionCandidates).mockResolvedValue({
      items: [firstUser, secondUser].map((id, i) => ({ id, username: 'member' + i, displayName: '成员' + i })),
      page: 1, pageSize: 20, total: 2
    });
    const select = async (id: string) => {
      await wrapper.get('[data-testid="workflow-starter-candidate-' + id + '"]').trigger('click');
      await flushPromises();
    };
    await startWindow();
    await state().submitStart();
    expect(runtime.startWorkflowInstance).not.toHaveBeenCalled();
    await select(firstUser);
    const oldSelect = wrapper.getComponent(WorkflowStarterSelectionPicker).vm.$.vnode.props!['onUpdate:modelValue'] as (value: object) => void;
    vi.mocked(runtime.startWorkflowInstance).mockRejectedValue(failure);
    await state().submitStart();
    state().closeStart();
    await startWindow();
    await select(firstUser);
    oldSelect({ stale: [definition.id] });
    state().recover('start:' + published().id);
    state().finishRecovery(true);
    await state().submitStart();
    const calls = vi.mocked(runtime.startWorkflowInstance).mock.calls;
    expect(calls[1]![4]).toBe(calls[0]![4]);
    expect(calls[1]![6]).toEqual({ approval: [firstUser] });
    state().recover('start:' + published().id);
    state().finishRecovery(true);
    await select(secondUser);
    await state().submitStart();
    expect(runtime.startWorkflowInstance).toHaveBeenCalledTimes(3);
    const last = vi.mocked(runtime.startWorkflowInstance).mock.calls[2]!;
    expect(last[4]).not.toBe(calls[1]![4]);
    expect(last[6]).toEqual({ approval: [secondUser] });
  });
  it('计算重试标识期间关闭窗口不发送，连续点击只发起一次', async () => {
    await setup();
    await startWindow();
    const abandoned = state().submitStart();
    state().closeStart();
    await abandoned;
    expect(runtime.startWorkflowInstance).not.toHaveBeenCalled();
    await startWindow();
    await Promise.all([state().submitStart(), state().submitStart()]);
    expect(runtime.startWorkflowInstance).toHaveBeenCalledOnce();
  });
  it('旧发起抽屉的关闭回调不能关闭重开的窗口', async () => { await setup(); await startWindow(); const close = wrapper.getComponent(ElDrawer).vm.$.vnode.props!.onClose as () => void; state().closeStart(); await state().openStart(published()); close(); expect(state().selectedVersion?.id).toBe(published().id); });
  it('旧状态按钮在新目录代次不能操作同一行', async () => { await setup(); const click = wrapper.findAllComponents(ElButton).find(value => value.attributes('data-testid') === 'workflow-definition-disable')!.vm.$.vnode.props!.onClick as () => void; await state().loadDefinitions(); click(); await flushPromises(); expect(api.setWorkflowDefinitionStatus).not.toHaveBeenCalled(); });
  it('路由离开使迟到定义详情失效', async () => { const { route } = await setup(); const pending = deferred<WorkflowDefinitionResponse>(); vi.mocked(api.getWorkflowDefinition).mockReturnValueOnce(pending.promise); const action = state().openEditor(definition); route.name = 'workflow-forms'; pending.resolve(definition); await action; expect(state().definitions).toEqual([]); expect(state().editingDefinition).toBeUndefined(); });
});
