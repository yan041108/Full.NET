import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, h, reactive } from 'vue';
import { routeLocationKey } from 'vue-router';
import { ElButton, ElDialog } from 'element-plus';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import type { WorkflowFormSchema } from '@fullnet/client-contracts';
import WorkflowFormsView from './WorkflowFormsView.vue';
import VForm3WorkflowDesigner from '../workflow/VForm3WorkflowDesigner.vue';
import * as api from '../api/workflow-forms';
import { showSuccess } from '../feedback/fullNetMessage';
import { createShareSession } from '../test/document-share-fixtures';
import { deferred } from '../test/data-output-fixtures';
import { workflowForm as form, workflowFormVersion as published, workflowFormDraft as draft } from '../test/workflow-form-fixtures';
vi.mock('../api/workflow-forms', () => ({ createWorkflowForm: vi.fn(), deleteWorkflowFormVersion: vi.fn(), getWorkflowForm: vi.fn(), getWorkflowDesignerAsset: vi.fn(), listWorkflowFormVersions: vi.fn(), listWorkflowForms: vi.fn(), publishWorkflowForm: vi.fn(), setWorkflowFormStatus: vi.fn(), saveWorkflowDesignerAsset: vi.fn() }));
vi.mock('../feedback/fullNetMessage', () => ({ showSuccess: vi.fn(), showProblem: vi.fn(), showWarning: vi.fn() }));
const design = { widgetList: [], formConfig: { jsonVersion: 3, required: true } };
const asset = { formId: form.id, draftRevision: form.draftRevision, designerJson: design, sourceCommit: 'c67479e496bab56a93a3dff168a4f529d8293c67', formatVersion: 3, contentHash: 'a'.repeat(64) };
const Designer = defineComponent({
  name: 'VForm3WorkflowDesigner',
  props: ['designerJson', 'disabled'],
  emits: ['validation-error'],
  setup(props, { expose }) {
    expose({ readDesign: async () => props.designerJson });
    return () => h('div', { 'data-testid': 'designer' });
  }
});
const all = ['read', 'create', 'update', 'publish', 'manage_status', 'delete_version'].map(key => 'workflow.forms.' + key), failure = { status: 503, code: 'fixture.unavailable', title: '暂时不可用' };
let wrapper: VueWrapper;
async function setup(permissions = all, tenant = false) { const context = createShareSession(permissions); if (tenant) Object.assign(context.session.currentUser!, { scope: 'tenant:' + form.id.replaceAll('-', ''), actorScope: 'tenant:' + form.id.replaceAll('-', ''), tenantId: form.id }); const route = reactive({ name: 'workflow-forms', params: {}, query: {} }); wrapper = mount(WorkflowFormsView, { global: { plugins: [context.pinia], provide: { [routeLocationKey as symbol]: route }, stubs: { VForm3WorkflowDesigner: Designer } } }); await flushPromises(); return { ...context, route }; }
interface State { forms: api.WorkflowFormResponse[]; versions: api.WorkflowFormVersionResponse[]; selected?: api.WorkflowFormResponse; localDesign?: typeof design; creating: boolean; formKey: string; busy: boolean; catalogReady: boolean; editorReady: boolean; versionsReady: boolean; createBlocked: boolean; receipt?: { outcome: string; kind: string }; recovery?: object;
  loadForms: () => Promise<void>; openCreate: () => void; closeCreate: () => void; submitCreate: () => Promise<void>; openEditor: (row: api.WorkflowFormResponse) => Promise<void>; reloadEditor: () => Promise<void>; closeEditor: () => void; saveDraft: () => Promise<void>; publish: (row: api.WorkflowFormResponse) => Promise<void>; changeFormStatus: (row: api.WorkflowFormResponse, status: 'active' | 'disabled' | 'archived') => Promise<void>; openVersions: (row: api.WorkflowFormResponse) => Promise<void>; loadVersions: () => Promise<void>; closeVersions: () => void; removeFormVersion: (row: api.WorkflowFormVersionResponse) => Promise<void>; recover: (key: string) => void; finishRecovery: (yes: boolean) => void; }
const state = () => wrapper.vm as unknown as State;
const changed = (): WorkflowFormSchema => ({ ...draft, sections: [{ ...draft.sections[0]!, fields: [{ ...draft.sections[0]!.fields[0]!, required: false }] }] });
beforeEach(() => { vi.resetAllMocks(); vi.mocked(api.listWorkflowForms).mockResolvedValue([form]); vi.mocked(api.getWorkflowForm).mockResolvedValue(form); vi.mocked(api.getWorkflowDesignerAsset).mockResolvedValue(undefined); vi.mocked(api.listWorkflowFormVersions).mockResolvedValue([published()]); vi.mocked(api.publishWorkflowForm).mockResolvedValue(published()); vi.mocked(api.saveWorkflowDesignerAsset).mockImplementation(async (_id, revision, value) => ({ ...asset, draftRevision: revision + 1, designerJson: value })); vi.mocked(api.setWorkflowFormStatus).mockImplementation(async (_id, statusKey, version) => ({ ...form, statusKey, version: version + 1 })); });
afterEach(() => { wrapper?.unmount(); vi.restoreAllMocks(); });
describe('Workflow 表单全流程恢复与当前身份归属', () => {
  it('只有子操作权限没有父读取权限不能读取或写入', async () => { await setup(all.filter(key => key !== 'workflow.forms.read')); state().openCreate(); await state().openEditor(form); await state().publish(form); expect(api.listWorkflowForms).not.toHaveBeenCalled(); expect(api.getWorkflowForm).not.toHaveBeenCalled(); expect(api.publishWorkflowForm).not.toHaveBeenCalled(); expect(wrapper.find('[data-testid="workflow-form-create"]').exists()).toBe(false); });
  it('Host 和有效租户均使用各自可信上下文加载', async () => { await setup(all, true); expect(api.listWorkflowForms).toHaveBeenCalledOnce(); expect(wrapper.text()).toContain(form.formKey); });
  it('Host 携带租户标识的矛盾上下文不能读取', async () => { const { session } = await setup(); vi.mocked(api.listWorkflowForms).mockClear(); session.currentUser = { ...session.currentUser!, tenantId: form.id }; await flushPromises(); expect(api.listWorkflowForms).not.toHaveBeenCalled(); expect(state().forms).toEqual([]); });
  it('目录失败保留确认内容但暂停旧行操作，重读可以恢复', async () => { await setup(); vi.mocked(api.listWorkflowForms).mockRejectedValueOnce(failure); await state().loadForms(); await state().publish(form); expect(state().forms).toHaveLength(1); expect(state().catalogReady).toBe(false); expect(api.publishWorkflowForm).not.toHaveBeenCalled(); await state().loadForms(); expect(state().catalogReady).toBe(true); });
  it('创建成功后补读失败保留成功回执且不重发', async () => { vi.mocked(api.listWorkflowForms).mockResolvedValueOnce([]); await setup(); state().openCreate(); state().formKey = 'purchase.request'; vi.mocked(api.createWorkflowForm).mockResolvedValueOnce({ ...form, draftRevision: 1 }); vi.mocked(api.listWorkflowForms).mockRejectedValueOnce(failure); await state().submitCreate(); expect(state().receipt?.outcome).toBe('succeeded'); expect(state().creating).toBe(false); expect(api.createWorkflowForm).toHaveBeenCalledOnce(); });
  it('未知创建关闭重开保留门槛，人工解锁不自动创建', async () => { await setup(); state().openCreate(); state().formKey = 'purchase.next'; vi.mocked(api.createWorkflowForm).mockRejectedValueOnce(failure); await state().submitCreate(); state().closeCreate(); state().openCreate(); state().formKey = 'purchase.other'; await state().submitCreate(); expect(state().createBlocked).toBe(true); expect(api.createWorkflowForm).toHaveBeenCalledOnce(); state().recover('create'); state().finishRecovery(true); expect(state().createBlocked).toBe(false); expect(api.createWorkflowForm).toHaveBeenCalledOnce(); });
  it('关闭在途创建保留未知回执，迟到成功不能继续补读', async () => { await setup(); const pending = deferred<api.WorkflowFormResponse>(); state().openCreate(); state().formKey = 'purchase.other'; vi.mocked(api.createWorkflowForm).mockReturnValueOnce(pending.promise); const action = state().submitCreate(); state().closeCreate(); pending.resolve({ ...form, draftRevision: 1, formKey: 'purchase.other' }); await action; expect(state().receipt?.outcome).toBe('unconfirmed'); expect(api.listWorkflowForms).toHaveBeenCalledOnce(); });
  it('详情读取失败保留编辑容器并能显式重试', async () => { await setup(); vi.mocked(api.getWorkflowForm).mockRejectedValueOnce(failure); await state().openEditor(form); expect(wrapper.find('[data-testid="workflow-form-reload-editor"]').exists()).toBe(true); expect(state().editorReady).toBe(false); await state().reloadEditor(); expect(state().editorReady).toBe(true); });
  it('同草稿修订重读保留未保存输入，旧详情不能覆盖新修订', async () => { await setup(); await state().openEditor(form); state().localDesign = { ...design, formConfig: { jsonVersion: 3, required: false } }; await state().reloadEditor(); expect(state().localDesign?.formConfig.required).toBe(false); vi.mocked(api.getWorkflowForm).mockResolvedValueOnce({ ...form, draftRevision: 1 }); await state().reloadEditor(); expect(state().editorReady).toBe(false); expect(state().localDesign?.formConfig.required).toBe(false); });
  it('已确认保存使用新草稿修订，状态记录版本保持不变', async () => { await setup(); await state().openEditor(form); state().localDesign = { ...design, formConfig: { jsonVersion: 3, required: false } }; await flushPromises(); await state().saveDraft(); expect(state().selected?.draftRevision).toBe(3); expect(state().selected?.version).toBe(1); expect(state().selected?.draft).toEqual(draft); expect(state().localDesign?.formConfig.required).toBe(false); expect(state().receipt?.outcome).toBe('succeeded'); });
  it('明确保存冲突保留手工草稿并要求重新读取', async () => { await setup(); await state().openEditor(form); state().localDesign = { ...design, formConfig: { jsonVersion: 3, required: false } }; await flushPromises(); vi.mocked(api.saveWorkflowDesignerAsset).mockRejectedValueOnce({ status: 409, code: 'workflow.revision_conflict', title: '冲突' }); await state().saveDraft(); expect(state().receipt?.outcome).toBe('failed'); expect(state().localDesign?.formConfig.required).toBe(false); await state().saveDraft(); expect(api.saveWorkflowDesignerAsset).toHaveBeenCalledOnce(); });
  it('未知保存同修订重读不解锁，新草稿修订可以解除门槛', async () => { await setup(); await state().openEditor(form); vi.mocked(api.saveWorkflowDesignerAsset).mockRejectedValueOnce(failure); await state().saveDraft(); await state().reloadEditor(); await state().saveDraft(); expect(api.saveWorkflowDesignerAsset).toHaveBeenCalledOnce(); vi.mocked(api.getWorkflowForm).mockResolvedValueOnce({ ...form, draftRevision: 3 }); await state().reloadEditor(); await state().saveDraft(); expect(api.saveWorkflowDesignerAsset).toHaveBeenCalledTimes(2); });
  it('编辑器开启期间不从目录发布尚未确认的草稿', async () => { await setup(); await state().openEditor(form); state().localDesign = { ...design, formConfig: { jsonVersion: 3, required: false } }; await state().publish(form); expect(api.publishWorkflowForm).not.toHaveBeenCalled(); });
  it('发布确认后补读失败仍保留新指针及成功回执', async () => { await setup(); vi.mocked(api.listWorkflowForms).mockRejectedValueOnce(failure); await state().publish(form); expect(state().receipt?.outcome).toBe('succeeded'); expect(state().forms[0]).toMatchObject({ draftRevision: 3, version: 2, latestPublishedVersionId: published().id }); expect(showSuccess).toHaveBeenCalledOnce(); });
  it('设计资产发布核对完整画布，允许业务字段按当前绑定重新投影', async () => {
    await setup();
    vi.mocked(api.getWorkflowDesignerAsset).mockResolvedValue(asset);
    vi.mocked(api.publishWorkflowForm).mockResolvedValueOnce({
      ...published(), formSchemaJson: JSON.stringify(changed()), webRenderSchemaJson: JSON.stringify(design)
    });
    await state().publish(form);
    expect(state().receipt?.outcome).toBe('succeeded');
  });
  it('设计资产修订不符不发布，已发送但回执画布不符不能确认', async () => {
    await setup();
    vi.mocked(api.getWorkflowDesignerAsset).mockResolvedValueOnce({ ...asset, draftRevision: 3 });
    await state().publish(form);
    expect(api.publishWorkflowForm).not.toHaveBeenCalled();
    await state().loadForms();
    vi.mocked(api.getWorkflowDesignerAsset).mockResolvedValueOnce(asset);
    await state().publish(form);
    expect(state().receipt?.outcome).toBe('unconfirmed');
    expect(showSuccess).not.toHaveBeenCalled();
  });
  it('发布返回其他草稿或用户不能计为成功', async () => { await setup(); vi.mocked(api.publishWorkflowForm).mockResolvedValueOnce({ ...published(), formSchemaJson: JSON.stringify(changed()), webRenderSchemaJson: JSON.stringify(changed()) }); await state().publish(form); expect(state().receipt?.outcome).toBe('unconfirmed'); expect(showSuccess).not.toHaveBeenCalled(); });
  it('状态变更使用记录版本，成功后旧目录不能使其恢复启用', async () => { await setup(); await state().changeFormStatus(form, 'disabled'); expect(api.setWorkflowFormStatus).toHaveBeenCalledWith(form.id, 'disabled', 1, expect.any(AbortSignal)); expect(state().forms[0]?.statusKey).toBe('disabled'); expect(state().receipt?.outcome).toBe('succeeded'); expect(state().catalogReady).toBe(false); });
  it('历史读取失败提供重试且保留已确认版本', async () => { await setup(); await state().openVersions(form); vi.mocked(api.listWorkflowFormVersions).mockRejectedValueOnce(failure); await state().loadVersions(); expect(state().versions).toHaveLength(1); expect(state().versionsReady).toBe(false); expect(wrapper.find('[data-testid="workflow-form-reload-versions"]').exists()).toBe(true); await state().loadVersions(); expect(state().versionsReady).toBe(true); });
  it('版本删除失败绝不显示成功或自动再删除', async () => { await setup(); await state().openVersions(form); vi.mocked(api.deleteWorkflowFormVersion).mockRejectedValueOnce({ status: 409, code: 'workflow.form_version_in_use', title: '正在使用' }); await state().removeFormVersion(published()); expect(showSuccess).not.toHaveBeenCalled(); expect(state().receipt?.outcome).toBe('failed'); expect(state().versions).toHaveLength(1); });
  it('版本删除确认成功后补读失败不降级成功，旧历史不能复活已删版本', async () => { await setup(); await state().openVersions(form); vi.mocked(api.listWorkflowFormVersions).mockRejectedValueOnce(failure); await state().removeFormVersion(published()); expect(state().receipt?.outcome).toBe('succeeded'); expect(state().versions).toEqual([]); await state().loadVersions(); expect(state().versionsReady).toBe(false); expect(state().versions).toEqual([]); expect(api.deleteWorkflowFormVersion).toHaveBeenCalledOnce(); });
  it('未知删除不能用更高父记录版本解锁，缺席的权威历史才可解除', async () => { await setup(); await state().openVersions(form); vi.mocked(api.deleteWorkflowFormVersion).mockRejectedValueOnce(failure); await state().removeFormVersion(published()); vi.mocked(api.getWorkflowForm).mockResolvedValue({ ...form, version: 2 }); await state().loadVersions(); await state().removeFormVersion(published()); expect(api.deleteWorkflowFormVersion).toHaveBeenCalledOnce(); vi.mocked(api.listWorkflowFormVersions).mockResolvedValueOnce([]); await state().loadVersions(); expect(state().versionsReady).toBe(true); });
  it('未知删除非最新版本经缺席确认后，父版本未变的旧历史也不能复活它', async () => { const latest = { ...published(), id: '019bc2b1-2a40-7cc3-8992-a80de51bf298', versionNumber: 2 }; const parent = { ...form, latestPublishedVersionId: latest.id }; vi.mocked(api.listWorkflowForms).mockResolvedValue([parent]); vi.mocked(api.getWorkflowForm).mockResolvedValue(parent); vi.mocked(api.listWorkflowFormVersions).mockResolvedValue([latest, published()]); await setup(); await state().openVersions(parent); vi.mocked(api.deleteWorkflowFormVersion).mockRejectedValueOnce(failure); await state().removeFormVersion(published()); vi.mocked(api.listWorkflowFormVersions).mockResolvedValueOnce([latest]); await state().loadVersions(); expect(state().versionsReady).toBe(true); await state().loadVersions(); expect(state().versionsReady).toBe(false); expect(state().versions.map(row => row.id)).toEqual([latest.id]); });
  it('未知删除人工解锁后，完整目录确认缺席也要防旧历史复活', async () => { const latest = { ...published(), id: '019bc2b1-2a40-7cc3-8992-a80de51bf298', versionNumber: 2 }, parent = { ...form, latestPublishedVersionId: latest.id }; vi.mocked(api.listWorkflowForms).mockResolvedValue([parent]); vi.mocked(api.getWorkflowForm).mockResolvedValue(parent); vi.mocked(api.listWorkflowFormVersions).mockResolvedValue([latest, published()]); await setup(); await state().openVersions(parent); vi.mocked(api.deleteWorkflowFormVersion).mockRejectedValueOnce(failure); await state().removeFormVersion(published()); state().recover('delete:' + published().id); state().finishRecovery(true); vi.mocked(api.listWorkflowFormVersions).mockResolvedValueOnce([latest]); await state().loadVersions(); expect(state().versionsReady).toBe(true); await state().loadVersions(); expect(state().versionsReady).toBe(false); expect(state().versions.map(row => row.id)).toEqual([latest.id]); });
  it('关闭后重开编辑器拒绝旧画布的校验错误和保存回调', async () => {
    await setup();
    vi.mocked(api.getWorkflowDesignerAsset).mockResolvedValue(asset);
    await state().openEditor(form);
    await flushPromises();
    const error = wrapper.getComponent(VForm3WorkflowDesigner).vm.$.vnode.props!['onValidation-error'] as (code: string) => void;
    const save = wrapper.findAllComponents(ElButton).find(button => button.attributes('data-testid') === 'workflow-form-save')!.vm.$.vnode.props!.onClick as () => void;
    state().closeEditor();
    await state().openEditor(form);
    error('client.stale');
    save();
    await flushPromises();
    expect(state().localDesign).toEqual(design);
    expect(wrapper.text()).not.toContain('client.stale');
    expect(api.saveWorkflowDesignerAsset).not.toHaveBeenCalled();
  });
  it('旧状态按钮在目录重读后不能借用新一代行事件', async () => { await setup(); const click = wrapper.findAllComponents(ElButton).find(button => button.attributes('data-testid') === 'workflow-form-disable')!.vm.$.vnode.props!.onClick as () => void; await state().loadForms(); click(); await flushPromises(); expect(api.setWorkflowFormStatus).not.toHaveBeenCalled(); });
  it('旧恢复确认不能解除后来操作的门槛', async () => { await setup(); state().openCreate(); state().formKey = 'purchase.next'; vi.mocked(api.createWorkflowForm).mockRejectedValueOnce(failure); await state().submitCreate(); state().recover('create'); await flushPromises(); const oldRecovery = state().recovery, dialog = wrapper.findAllComponents(ElDialog).find(value => value.props('modelValue'))!, confirm = dialog.findAllComponents(ElButton).find(value => value.props('type') === 'warning')!.vm.$.vnode.props!.onClick as () => void; state().closeCreate(); state().openCreate(); state().recover('create'); const current = state().recovery; confirm(); expect(state().recovery).not.toBe(oldRecovery); expect(state().recovery).toBe(current); expect(state().createBlocked).toBe(true); });
  it('旧版本删除确认不能操作关闭重开的同一版本面板', async () => { await setup(); await state().openVersions(form); await flushPromises(); await wrapper.get('[data-testid="workflow-form-delete-version"]').trigger('click'); await flushPromises(); const dialog = wrapper.findAllComponents(ElDialog).find(value => value.props('modelValue'))!, confirm = dialog.findAllComponents(ElButton).find(value => value.props('type') === 'danger')!.vm.$.vnode.props!.onClick as () => void; state().closeVersions(); await state().openVersions(form); confirm(); await flushPromises(); expect(api.deleteWorkflowFormVersion).not.toHaveBeenCalled(); });
  it('撤权与注销取消在途保存，迟到结果不能回填', async () => {
    const { session } = await setup();
    vi.mocked(api.getWorkflowDesignerAsset).mockResolvedValue(asset);
    await state().openEditor(form);
    const pending = deferred<typeof asset>();
    vi.mocked(api.saveWorkflowDesignerAsset).mockReturnValueOnce(pending.promise);
    const action = state().saveDraft();
    await flushPromises();
    expect(api.saveWorkflowDesignerAsset).toHaveBeenCalledOnce();
    session.state = 'anonymous';
    expect(vi.mocked(api.saveWorkflowDesignerAsset).mock.calls[0]![3]?.aborted).toBe(true);
    pending.resolve({ ...asset, draftRevision: 3 });
    await action;
    expect(state().forms).toEqual([]);
    expect(state().selected).toBeUndefined();
    expect(state().busy).toBe(false);
  });
  it('离开路由后迟到历史不回填', async () => { const { route } = await setup(); const pending = deferred<api.WorkflowFormVersionResponse[]>(); vi.mocked(api.listWorkflowFormVersions).mockReturnValueOnce(pending.promise); const action = state().openVersions(form); route.name = 'workflow-definitions'; pending.resolve([published()]); await action; expect(state().versions).toEqual([]); expect(state().forms).toEqual([]); });
});
