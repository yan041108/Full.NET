import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { defineComponent, h, type Component } from 'vue';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { useSessionStore } from '../auth/session';
import {
  getWorkflowStartForm,
  listWorkflowDefinitions,
  listWorkflowDefinitionVersions,
  startWorkflowInstance
} from '../api/workflow-runtime';
import {
  createWorkflowDefinition,
  getWorkflowDefinition,
  getWorkflowNodeTypeCatalog,
  publishWorkflowDefinition,
  updateWorkflowDefinitionDraft
} from '../api/workflow-definitions';
import { listWorkflowForms } from '../api/workflow-forms';
import { workflowDefinition as definition, workflowDefinitionVersion, workflowStartForm, workflowDefinitionCatalog } from '../test/workflow-definition-fixtures';
import { workflowForm } from '../test/workflow-form-fixtures';
import WorkflowDefinitionsView from './WorkflowDefinitionsView.vue';

vi.mock('../api/workflow-runtime', () => ({
  getWorkflowStartForm: vi.fn(),
  listWorkflowDefinitions: vi.fn(),
  listWorkflowDefinitionVersions: vi.fn(),
  startWorkflowInstance: vi.fn()
}));
vi.mock('../api/workflow-definitions', () => ({
  createWorkflowDefinition: vi.fn(),
  getWorkflowDefinition: vi.fn(),
  getWorkflowNodeTypeCatalog: vi.fn(),
  listWorkflowRoleCandidates: vi.fn().mockResolvedValue({ items: [], page: 1, pageSize: 100, total: 0 }),
  listWorkflowOrganizationUnitCandidates: vi.fn().mockResolvedValue({ items: [], page: 1, pageSize: 100, total: 0 }),
  publishWorkflowDefinition: vi.fn(),
  updateWorkflowDefinitionDraft: vi.fn()
}));
vi.mock('../api/workflow-forms', () => ({ listWorkflowForms: vi.fn() }));
vi.mock('../api/workflow-starter-selections', () => ({
  getWorkflowStarterSelections: vi.fn(async (id: string) => ({ definitionVersionId: id, items: [] })),
  listWorkflowStarterSelectionCandidates: vi.fn()
}));

const version = workflowDefinitionVersion();

function mountWithPermissions(
  permissions: string[],
  designerStub: Component = WorkflowVue3DesignerStub
) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.state = 'authenticated';
  session.currentUser = {
    id: version.publishedById,
    username: 'starter',
    displayName: '发起人',
    tenantId: '01912345-6789-7abc-8def-0123456789a1',
    actorScope: 'tenant',
    scope: 'tenant:0191234567897abc8def0123456789a1',
    isSuperAdministrator: false,
    passwordChangeRequired: false,
    permissions,
    sessionId: '01912345-6789-7abc-8def-0123456789a2',
    preferredLocale: 'zh-CN',
    profileVersion: 1
  };
  return mount(WorkflowDefinitionsView, {
    global: {
      plugins: [pinia],
      stubs: {
        WorkflowVue3Designer: designerStub,
        ElDialog: { props: ['modelValue'], template: '<div v-if="modelValue"><slot /><slot name="footer" /></div>' }
      }
    }
  });
}

async function waitForAsyncDesigner(wrapper: VueWrapper, testId: string): Promise<void> {
  // 定义页把设计器与适配器改成动态导入后，必须等到异步模块落地才能断言画布已挂载。
  await vi.dynamicImportSettled();
  await flushPromises();
  await vi.waitFor(() => expect(wrapper.find(`[data-testid="${testId}"]`).exists()).toBe(true));
}

const WorkflowVue3DesignerStub = defineComponent({
  name: 'WorkflowVue3Designer',
  setup(_, { expose }) {
    expose({ readDraft: () => definition.draft });
    return () => h('div', { 'data-testid': 'workflow-vue3-designer-stub' });
  }
});

describe('WorkflowDefinitionsView', () => {
  beforeEach(() => {
    vi.mocked(listWorkflowDefinitions).mockReset().mockResolvedValue([definition]);
    vi.mocked(listWorkflowDefinitionVersions).mockReset().mockResolvedValue([version]);
    vi.mocked(getWorkflowStartForm).mockReset().mockResolvedValue(workflowStartForm);
    vi.mocked(startWorkflowInstance).mockReset();
    vi.mocked(createWorkflowDefinition).mockReset();
    vi.mocked(getWorkflowDefinition).mockReset().mockResolvedValue(definition);
    vi.mocked(getWorkflowNodeTypeCatalog).mockReset().mockResolvedValue(workflowDefinitionCatalog);
    vi.mocked(listWorkflowForms).mockReset().mockResolvedValue([{ ...workflowForm, latestPublishedVersionId: version.formVersionId }]);
    vi.mocked(updateWorkflowDefinitionDraft).mockReset().mockResolvedValue({ ...definition, draftRevision: 3 });
    vi.mocked(publishWorkflowDefinition).mockReset().mockResolvedValue(version);
  });

  it('真实挂载管理页时不依赖宿主的 Element Plus 全局注册', async () => {
    const warning = vi.spyOn(console, 'warn').mockImplementation(() => undefined);
    try {
      mountWithPermissions(['workflow.definitions.read']);
      await flushPromises();

      expect(warning.mock.calls.flat().join('\n')).not.toContain('Failed to resolve component: el-');
    } finally {
      warning.mockRestore();
    }
  });

  it('没有实例发起权限时不创建发起入口', async () => {
    const wrapper = mountWithPermissions(['workflow.definitions.read']);
    await flushPromises();
    await wrapper.get('[data-testid="workflow-definition-versions"]').trigger('click');
    await flushPromises();

    expect(wrapper.find('[data-testid="workflow-definition-start"]').exists()).toBe(false);
  });

  it('使用已发布版本和静态表单发起实例', async () => {
    vi.mocked(startWorkflowInstance).mockResolvedValue({
      id: '01912345-6789-7abc-8def-0123456789a3',
      definitionVersionId: version.id,
      formVersionId: version.formVersionId,
      businessTitle: null,
      businessType: 'purchase',
      businessId: 'PO-001',
      statusKey: 'running',
      revision: 1,
      activeTodoId: null,
      startedAtUtc: '2026-08-30T00:00:00Z'
    });
    const wrapper = mountWithPermissions([
      'workflow.definitions.read',
      'workflow.forms.read', 'workflow.instances.start'
    ]);
    await flushPromises();
    await wrapper.get('[data-testid="workflow-definition-versions"]').trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="workflow-definition-start"]').trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="workflow-business-type"]').setValue('purchase');
    await wrapper.get('[data-testid="workflow-business-id"]').setValue('PO-001');
    await wrapper.get('[data-field-key="summary"] input').setValue('采购审批');
    await wrapper.get('[data-testid="workflow-start-submit"]').trigger('click');
    await flushPromises();

    await vi.waitFor(() => expect(startWorkflowInstance).toHaveBeenCalledOnce());
    expect(startWorkflowInstance).toHaveBeenCalledWith(
      version.id,
      'purchase',
      'PO-001',
      { summary: '采购审批' },
      expect.any(String),
      expect.any(AbortSignal),
      {}
    );
  });

  it('通过 Workflow-Vue3 保存权威 Draft 并绑定已发布表单版本', async () => {
    const wrapper = mountWithPermissions([
      'workflow.definitions.read',
      'workflow.definitions.update',
      'workflow.definitions.publish',
      'workflow.forms.read'
    ]);
    await flushPromises();
    await wrapper.get('[data-testid="workflow-definition-edit"]').trigger('click');
    await waitForAsyncDesigner(wrapper, 'workflow-vue3-designer-stub');

    expect(wrapper.find('[data-testid="workflow-vue3-designer-stub"]').exists()).toBe(true);
    await wrapper.get('[data-testid="workflow-definition-save"]').trigger('click');
    await flushPromises();
    expect(updateWorkflowDefinitionDraft).toHaveBeenCalledWith(definition.id, 2, definition.draft, '', expect.any(AbortSignal));

    await wrapper.get('[data-testid="workflow-definition-publish"]').trigger('click');
    await flushPromises();
    expect(publishWorkflowDefinition).toHaveBeenCalledWith(definition.id, 3, version.formVersionId, expect.any(AbortSignal));
  });

  it('未知提交结果保留同一启动键，修改输入后使用新键', async () => {
    vi.mocked(startWorkflowInstance).mockRejectedValue(new TypeError('network unavailable'));
    const wrapper = mountWithPermissions(['workflow.definitions.read', 'workflow.forms.read', 'workflow.instances.start']);
    try {
      await flushPromises(); await wrapper.get('[data-testid="workflow-definition-versions"]').trigger('click'); await flushPromises();
      await wrapper.get('[data-testid="workflow-definition-start"]').trigger('click'); await flushPromises();
      await wrapper.get('[data-testid="workflow-business-type"]').setValue('purchase');
      const unlock = async (count: number) => {
        await vi.waitFor(() => expect(wrapper.find('[data-testid="workflow-start-recover"]').exists()).toBe(true));
        expect(wrapper.get('[data-testid="workflow-start-submit"]').attributes('disabled')).toBeDefined();
        await wrapper.get('[data-testid="workflow-start-recover"]').trigger('click');
        await wrapper.get('[data-testid="workflow-recovery-confirm"]').trigger('click');
        await flushPromises();
        expect(startWorkflowInstance).toHaveBeenCalledTimes(count);
      };
      await wrapper.get('[data-testid="workflow-business-id"]').setValue('PO-retry');
      await wrapper.get('[data-field-key="summary"] input').setValue('采购审批');
      await wrapper.get('[data-testid="workflow-start-submit"]').trigger('click'); await flushPromises();
      await unlock(1);
      await wrapper.get('[data-testid="workflow-start-submit"]').trigger('click'); await flushPromises();
      await vi.waitFor(() => expect(startWorkflowInstance).toHaveBeenCalledTimes(2));
      expect(vi.mocked(startWorkflowInstance).mock.calls[0]?.[4]).toBe(vi.mocked(startWorkflowInstance).mock.calls[1]?.[4]);
      await unlock(2);
      await wrapper.get('[data-field-key="summary"] input').setValue('新的申请');
      await wrapper.get('[data-testid="workflow-start-submit"]').trigger('click'); await flushPromises();
      await vi.waitFor(() => expect(startWorkflowInstance).toHaveBeenCalledTimes(3));
      expect(vi.mocked(startWorkflowInstance).mock.calls[2]?.[4]).not.toBe(vi.mocked(startWorkflowInstance).mock.calls[1]?.[4]);
    } finally { wrapper.unmount(); }
  });

  it('切换身份后迟到的启动表单不能重新打开旧租户抽屉', async () => {
    let resolve!: (value: Awaited<ReturnType<typeof getWorkflowStartForm>>) => void;
    const form = await getWorkflowStartForm(version.formVersionId);
    vi.mocked(getWorkflowStartForm).mockImplementationOnce(() => new Promise(done => { resolve = done; }));
    const wrapper = mountWithPermissions(['workflow.definitions.read', 'workflow.forms.read', 'workflow.instances.start']);
    try {
      await flushPromises(); await wrapper.get('[data-testid="workflow-definition-versions"]').trigger('click'); await flushPromises();
      await wrapper.get('[data-testid="workflow-definition-start"]').trigger('click'); await flushPromises();
      const session = useSessionStore(); session.currentUser = { ...session.currentUser!, permissions: [] };
      resolve(form); await flushPromises();
      expect(wrapper.find('[data-testid="workflow-start-submit"]').exists()).toBe(false);
      expect(wrapper.find('[data-testid="workflow-business-id"]').exists()).toBe(false);
    } finally { wrapper.unmount(); }
  });

  it('设计器实例尚未就绪时失败关闭且不覆盖权威 Draft', async () => {
    const wrapper = mountWithPermissions(
      ['workflow.definitions.read', 'workflow.definitions.update'],
      defineComponent(() => () => h('div', { 'data-testid': 'workflow-designer-not-ready' }))
    );
    await flushPromises();
    await wrapper.get('[data-testid="workflow-definition-edit"]').trigger('click');
    await waitForAsyncDesigner(wrapper, 'workflow-designer-not-ready');
    await wrapper.get('[data-testid="workflow-definition-save"]').trigger('click');
    await flushPromises();

    expect(updateWorkflowDefinitionDraft).not.toHaveBeenCalled();
    expect(wrapper.get('[role="alert"]').text()).toContain('client.workflow_designer_not_ready');
  });

  it('只有模拟权限可读取表单并打开只读设计器，不能保存或发布', async () => {
    const wrapper = mountWithPermissions(['workflow.definitions.read', 'workflow.definitions.simulate', 'workflow.forms.read']);
    try {
      await flushPromises();
      await wrapper.get('[data-testid="workflow-definition-simulate"]').trigger('click');
      await waitForAsyncDesigner(wrapper, 'workflow-vue3-designer-stub');
      expect(wrapper.find('[data-testid="workflow-simulation-open"]').exists()).toBe(true);
      expect(wrapper.getComponent(WorkflowVue3DesignerStub).vm.$attrs.disabled).toBe(true);
      expect(wrapper.find('[data-testid="workflow-definition-save"]').exists()).toBe(false);
      expect(wrapper.find('[data-testid="workflow-definition-publish"]').exists()).toBe(false);
    } finally { wrapper.unmount(); }
  });

  it('仅有定义编辑权限时不读取表单目录且仍可打开设计器', async () => {
    const wrapper = mountWithPermissions([
      'workflow.definitions.read',
      'workflow.definitions.update'
    ]);
    await flushPromises();
    await wrapper.get('[data-testid="workflow-definition-edit"]').trigger('click');
    await waitForAsyncDesigner(wrapper, 'workflow-vue3-designer-stub');

    expect(wrapper.find('[data-testid="workflow-vue3-designer-stub"]').exists()).toBe(true);
    expect(listWorkflowForms).not.toHaveBeenCalled();
    expect(wrapper.find('[data-testid="workflow-definition-publish"]').exists()).toBe(false);
  });

  it('发布成功后的权威状态刷新失败时转成稳定 ProblemDetails', async () => {
    vi.mocked(listWorkflowDefinitions)
      .mockResolvedValueOnce([definition])
      .mockRejectedValueOnce(new Error('client.workflow_definition_refresh_failed'));
    const wrapper = mountWithPermissions([
      'workflow.definitions.read',
      'workflow.definitions.update',
      'workflow.definitions.publish',
      'workflow.forms.read'
    ]);
    await flushPromises();
    await wrapper.get('[data-testid="workflow-definition-edit"]').trigger('click');
    await waitForAsyncDesigner(wrapper, 'workflow-vue3-designer-stub');
    await wrapper.get('[data-testid="workflow-definition-publish"]').trigger('click');
    await flushPromises();

    expect(publishWorkflowDefinition).toHaveBeenCalled();
    expect(wrapper.get('[data-testid="workflow-definition-receipt"]').text()).toContain('发布流程定义');
    expect(wrapper.get('[role="alert"]').text()).toContain('client.workflow_failed');
  });
});
