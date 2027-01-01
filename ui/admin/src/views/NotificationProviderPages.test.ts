import { defineComponent, reactive } from 'vue';
import { createPinia, setActivePinia } from 'pinia';
import { createMemoryHistory, createRouter } from 'vue-router';
import { flushPromises, mount } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ElMessage } from 'element-plus';
import { useSessionStore } from '../auth/session';
import { useNotificationProviderPage } from '../composables/useNotificationProviderPage';
import { createDingTalkApprovalSync, listDingTalkApprovalSync, reconcileDingTalkApprovalSync } from '../api/dingtalk-approval-sync';
import DingTalkApprovalSyncView from './DingTalkApprovalSyncView.vue';
import { getWorkflowInstance, type WorkflowInstanceResponse } from '../api/workflow-instances';

vi.mock('../api/workflow-instances', () => ({ getWorkflowInstance: vi.fn() }));

vi.mock('../api/dingtalk-approval-sync', () => ({
  createDingTalkApprovalSync: vi.fn(), listDingTalkApprovalSync: vi.fn(), retryDingTalkApprovalSync: vi.fn(),
  reconcileDingTalkApprovalSync: vi.fn()
}));

const actor = '019bc2b1-2a40-7cc3-8992-a80de51bf291';
const workflowId = '019bc2b1-2a40-7cc3-8992-a80de51bf292';
const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf293';
const bindingRead = 'notifications.wechat_miniprogram_bindings.read';
const syncRead = 'notifications.dingtalk_approval_sync.read';
const syncCreate = 'notifications.dingtalk_approval_sync.create';
const workflowRead = 'workflow.instances.read';
const record = { id: actor, status: 'verified' };
const first = { page: 1, pageSize: 20, total: 21, items: [record] };
let unmount: () => void;
function signIn(permissions: string[]) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.state = 'authenticated';
  session.currentUser = {
    id: actor, username: 'local', displayName: '验收', tenantId: null, scope: 'host', actorScope: 'host',
    isSuperAdministrator: false, passwordChangeRequired: false, sessionId: actor,
    preferredLocale: 'zh-CN', profileVersion: 1, permissions
  };
  return { pinia, session };
}

function directory() {
  const { pinia, session } = signIn([bindingRead]);
  const list = vi.fn<(page: number, size: number, signal: AbortSignal) => Promise<typeof first>>().mockResolvedValue(first);
  let data!: ReturnType<typeof useNotificationProviderPage<typeof record>>;
  const wrapper = mount(defineComponent({
    setup() { data = useNotificationProviderPage(bindingRead, list); return () => null; }
  }), { global: { plugins: [pinia] } });
  unmount = () => wrapper.unmount();
  return { data, session, list };
}

async function editor(permissions = [syncRead, syncCreate, workflowRead], resourceId?: string | string[]) {
  const { pinia, session } = signIn(permissions);
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/notifications/dingtalk-approval-sync', name: 'notification-dingtalk-approval-sync',
      component: { template: '<div />' } }]
  });
  await router.push({ name: 'notification-dingtalk-approval-sync', query: { resourceId } });
  const wrapper = mount(DingTalkApprovalSyncView, { global: { plugins: [pinia, router], directives: { loading: {} } } });
  unmount = () => wrapper.unmount();
  await flushPromises();
  const field = (name: string) => wrapper.get('[data-testid="dingtalk-sync-' + name + '"]');
  async function fill(dept = '12') {
    await field('workflow-instance-id').setValue(workflowId);
    await field('originator-user-id').setValue('owner_1');
    await field('dept-id').setValue(dept);
    await field('title').setValue('审批');
  }
  return { wrapper, session, router, field, fill };
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(listDingTalkApprovalSync).mockResolvedValue({ items: [], page: 1, pageSize: 20, total: 0 });
  vi.spyOn(ElMessage, 'success').mockReturnValue({ close: vi.fn() });
});
afterEach(() => { unmount(); vi.restoreAllMocks(); });

describe('可选通知服务列表', () => {
  it('接受表格代理行，但拒绝旧页同编号记录', async () => {
    const { data, list } = directory();
    await flushPromises();
    list.mockResolvedValueOnce({ ...first, items: [{ ...record }] });
    await data.load();
    data.selectItem(reactive(record));
    expect(data.selected.value).toBeUndefined();
    data.selectItem(reactive(data.items.value[0]));
    expect(data.selected.value?.id).toBe(record.id);
  });

  it('刷新替换详情，换页后不保留上一页记录', async () => {
    const { data, list } = directory();
    await flushPromises();
    data.selectItem(record);
    list.mockResolvedValueOnce({ ...first, items: [{ ...record, status: 'revoked' }] });
    await data.load();
    expect(data.selected.value?.status).toBe('revoked');
    list.mockResolvedValueOnce({ ...first, page: 2, items: [{ ...record, id: workflowId }] });
    await data.load(2);
    expect(data.selected.value).toBeUndefined();
    expect(data.page.value).toBe(2);
  });

  it('迟到的旧页不能覆盖新列表或结束当前请求', async () => {
    const { data, list } = directory();
    await flushPromises();
    let finish!: (value: typeof first) => void;
    list.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    const prior = data.load(2);
    await data.load(1);
    expect(list.mock.calls[1][2].aborted).toBe(true);
    finish({ ...first, items: [], page: 2 });
    await prior;
    expect(data.items.value).toEqual(first.items);
    expect(data.page.value).toBe(1);
  });

  it('租户切换清除旧详情，撤权后不读取列表', async () => {
    const { data, list, session } = directory();
    await flushPromises();
    data.selectItem(record);
    session.switching = true;
    expect(data.selected.value).toBeUndefined();
    expect(data.items.value).toEqual([]);
    session.currentUser = { ...session.currentUser!, scope: 'tenant:' + tenantId.replaceAll('-', ''), tenantId, permissions: [] };
    session.switching = false;
    await data.load();
    expect(list).toHaveBeenCalledOnce();
  });

  it('只有 404 显示服务不可用，其他故障清空记录并提示读取失败', async () => {
    const { data, list } = directory();
    await flushPromises();
    data.selectItem(record);
    for (const status of [404, 403, 503]) {
      list.mockRejectedValueOnce({ status, title: '查询失败', code: 'testing.failed' });
      await data.load();
      expect(data.unavailable.value).toBe(status === 404);
      expect(data.failed.value).toBe(status !== 404);
      expect(data.items.value).toEqual([]);
      expect(data.ready.value).toBe(false);
    }
    await data.load();
    expect(data.ready.value).toBe(true);
    expect(data.selected.value).toBeUndefined();
  });

  it('页码或编号集合不一致时禁止选择和操作', async () => {
    const { data, list } = directory();
    await flushPromises();
    for (const response of [{ ...first, page: 3 }, { ...first, items: [record, record] }]) {
      list.mockResolvedValueOnce(response);
      await data.load();
      data.selectItem(record);
      expect(data.selected.value).toBeUndefined();
      expect(data.failed.value).toBe(true);
    }
  });
});

describe('钉钉同步登记', () => {
  it('获授重试权限的用户也不能重发待对账的记录', async () => {
    vi.mocked(listDingTalkApprovalSync).mockResolvedValueOnce({
      ...first, total: 1, items: [{
        id: actor, workflowInstanceId: workflowId, idempotencyKey: workflowId,
        dingTalkProcessInstanceId: null, processCode: 'test', originatorUserId: 'owner',
        deptId: 12, title: '审批回执未确认', summary: null, statusKey: 'outbound_unknown',
        externalStatusKey: null, externalResultKey: null, lastErrorCode: 'creation_unconfirmed',
        lastSyncedAtUtc: null, createdAtUtc: '2026-12-01T00:00:00Z', updatedAtUtc: null, canReconcile: false
      }]
    });
    const { wrapper } = await editor([syncRead, 'notifications.dingtalk_approval_sync.retry']);
    await wrapper.get('.dingtalk-sync-table__title').trigger('click');
    expect(wrapper.get('.sync-detail').text()).toContain('待对账');
    expect(wrapper.find('[data-testid="dingtalk-sync-retry"]').exists()).toBe(false);
  });

  it('对账只对具备独立权限的用户开放并核验回填回执', async () => {
    const reconcilePermission = 'notifications.dingtalk_approval_sync.reconcile';
    const pending = {
      id: actor, workflowInstanceId: workflowId, idempotencyKey: workflowId,
      dingTalkProcessInstanceId: null, processCode: 'test', originatorUserId: 'owner',
      deptId: 12, title: '已找到远端审批', summary: null, statusKey: 'outbound_unknown',
      externalStatusKey: null, externalResultKey: null, lastErrorCode: 'creation_reconciliation_pending',
      lastSyncedAtUtc: null, createdAtUtc: '2026-12-01T00:00:00Z', updatedAtUtc: null, canReconcile: true
    };
    vi.mocked(listDingTalkApprovalSync).mockResolvedValue({ ...first, total: 1, items: [pending] });
    const { wrapper, session } = await editor([syncRead]);
    await wrapper.get('.dingtalk-sync-table__title').trigger('click');
    expect(wrapper.find('[data-testid="dingtalk-reconcile-form"]').exists()).toBe(false);
    session.currentUser = { ...session.currentUser!, permissions: [syncRead, reconcilePermission] };
    await flushPromises();
    if (!wrapper.find('[data-testid="dingtalk-reconcile-form"]').exists()) {
      await wrapper.get('.dingtalk-sync-table__title').trigger('click');
    }
    await wrapper.get('[data-testid="dingtalk-reconcile-instance"]').setValue('provider-id');
    await wrapper.get('[data-testid="dingtalk-reconcile-evidence"]').setValue('ticket:proof');
    const linked = { ...pending, statusKey: 'completed', dingTalkProcessInstanceId: 'provider-id', canReconcile: false };
    vi.mocked(reconcileDingTalkApprovalSync).mockResolvedValueOnce(linked);
    vi.mocked(listDingTalkApprovalSync).mockResolvedValueOnce({ ...first, total: 1, items: [linked] });
    await wrapper.get('[data-testid="dingtalk-reconcile-form"]').trigger('submit');
    await flushPromises();
    expect(reconcileDingTalkApprovalSync).toHaveBeenCalledWith(
      actor, { processInstanceId: 'provider-id', evidenceReference: 'ticket:proof' }, expect.any(AbortSignal));
    expect(wrapper.get('.sync-detail').text()).toContain('provider-id');
    expect(wrapper.find('[data-testid="dingtalk-reconcile-form"]').exists()).toBe(false);
  });

  it('只读用户不显示登记表单，只有写权限也不能读取页面', async () => {
    const { session, wrapper } = await editor([syncRead]);
    expect(wrapper.find('[data-testid="dingtalk-sync-create"]').exists()).toBe(false);
    session.currentUser = { ...session.currentUser!, permissions: [syncCreate] };
    await flushPromises();
    expect(wrapper.find('section').exists()).toBe(false);
    expect(listDingTalkApprovalSync).toHaveBeenCalledOnce();
  });

  const workflowDetail: WorkflowInstanceResponse = {
    id: workflowId, definitionVersionId: actor, formVersionId: tenantId,
    businessTitle: '合同审批', businessId: 'contract-17', businessType: 'contract',
    revision: 1, statusKey: 'active', activeTodoId: null, startedAtUtc: '2026-12-12T00:00:00Z'
  };

  it('深链重新读取当前实例，只预填工作流字段且不提交登记', async () => {
    vi.mocked(getWorkflowInstance).mockResolvedValueOnce(workflowDetail);
    const { field, wrapper } = await editor(undefined, workflowId);
    expect(getWorkflowInstance).toHaveBeenCalledWith(workflowId, expect.any(AbortSignal));
    expect((field('workflow-instance-id').element as HTMLInputElement).value).toBe(workflowId);
    expect((field('title').element as HTMLInputElement).value).toBe('合同审批');
    expect((field('originator-user-id').element as HTMLInputElement).value).toBe('');
    expect((field('dept-id').element as HTMLInputElement).value).toBe('');
    await field('title').setValue('编辑过的标题');
    await wrapper.get('[data-testid="dingtalk-sync-load"]').trigger('click');
    await flushPromises();
    expect((field('title').element as HTMLInputElement).value).toBe('编辑过的标题');
    expect(getWorkflowInstance).toHaveBeenCalledOnce();
    expect(createDingTalkApprovalSync).not.toHaveBeenCalled();
  });

  it('重复实例参数无法触发读取', async () => {
    const { field } = await editor(undefined, [workflowId, tenantId]);
    expect(getWorkflowInstance).not.toHaveBeenCalled();
    expect((field('workflow-instance-id').element as HTMLInputElement).value).toBe('');
  });

  it('实例不可读时不预填，仍允许手动登记其他实例', async () => {
    vi.mocked(getWorkflowInstance).mockRejectedValueOnce({ status: 404, code: 'workflow.version.not_published' });
    const { field, router, wrapper } = await editor(undefined, workflowId);
    expect(wrapper.text()).toContain('无法读取工作流实例');
    expect((field('workflow-instance-id').element as HTMLInputElement).value).toBe('');
    expect(field('create').attributes('disabled')).toBeUndefined();
    await router.push({ name: 'notification-dingtalk-approval-sync' });
    await flushPromises();
    expect(wrapper.text()).not.toContain('无法读取工作流实例');
    expect(getWorkflowInstance).toHaveBeenCalledOnce();
  });

  it('切换租户取消预填，旧资源不会在新作用域自动重试', async () => {
    let release!: (instance: WorkflowInstanceResponse) => void;
    vi.mocked(getWorkflowInstance).mockReturnValueOnce(new Promise(resolve => { release = resolve; }));
    const { field, session } = await editor(undefined, workflowId);
    const signal = vi.mocked(getWorkflowInstance).mock.calls[0]![1]!;
    session.currentUser = { ...session.currentUser!, tenantId, scope: 'tenant:' + tenantId.replaceAll('-', '') };
    release(workflowDetail);
    await flushPromises();
    expect(signal.aborted).toBe(true);
    expect(getWorkflowInstance).toHaveBeenCalledOnce();
    expect((field('title').element as HTMLInputElement).value).toBe('');
    expect((field('workflow-instance-id').element as HTMLInputElement).value).toBe('');
    expect(createDingTalkApprovalSync).not.toHaveBeenCalled();
  });

  it('缺少工作流读取权限时隐藏登记，仍可查看镜像列表', async () => {
    const { wrapper } = await editor([syncRead, syncCreate], workflowId);
    expect(wrapper.find('[data-testid="dingtalk-sync-create"]').exists()).toBe(false);
    expect(listDingTalkApprovalSync).toHaveBeenCalledOnce();
    expect(getWorkflowInstance).not.toHaveBeenCalled();
  });

  it.each([403, 404])('工作流实例不可读取时保留草稿并提示核对权限 %s', async status => {
    const { wrapper, field, fill } = await editor();
    vi.mocked(createDingTalkApprovalSync).mockRejectedValueOnce({ status, code: status === 403 ? 'workflow.instance.forbidden' : 'workflow.version.not_published' });
    await fill();
    await field('create').trigger('click');
    await flushPromises();
    expect(wrapper.text()).toContain('无法读取工作流实例');
    expect((field('workflow-instance-id').element as HTMLInputElement).value).toBe(workflowId);
  });

  it.each(['0', '1.1', '1e3', '9007199254740993'])('拒绝不能无损提交的部门标识 %s', async value => {
    const { field, fill } = await editor();
    await fill(value);
    await field('create').trigger('click');
    await flushPromises();
    expect(createDingTalkApprovalSync).not.toHaveBeenCalled();
  });

  it.each([
    ['workflow-instance-id', '00000000-0000-0000-0000-000000000000'],
    ['workflow-instance-id', 'other'],
    ['originator-user-id', 'not a user'],
    ['originator-user-id', 'x'.repeat(65)],
    ['title', '   '],
    ['summary', 'x'.repeat(2001)]
  ])('校验失败时不提交字段 %s', async (key, value) => {
    const { field, fill } = await editor();
    await fill();
    await field(key).setValue(value);
    await field('create').trigger('click');
    await flushPromises();
    expect(createDingTalkApprovalSync).not.toHaveBeenCalled();
  });

  it('异步校验完成前切换账号，原草稿不再提交', async () => {
    const { session, field, fill } = await editor();
    await fill();
    const action = field('create').trigger('click');
    session.currentUser = { ...session.currentUser!, sessionId: workflowId };
    await action;
    await flushPromises();
    expect(createDingTalkApprovalSync).not.toHaveBeenCalled();
    expect((field('title').element as HTMLInputElement).value).toBe('');
  });

  it('双击在校验前锁定，撤权后不接入旧登记回执', async () => {
    const { session, field, fill } = await editor();
    await fill();
    let finish!: (value: Awaited<ReturnType<typeof createDingTalkApprovalSync>>) => void;
    vi.mocked(createDingTalkApprovalSync).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    await Promise.all([field('create').trigger('click'), field('create').trigger('click')]);
    await flushPromises();
    expect(createDingTalkApprovalSync).toHaveBeenCalledOnce();
    session.currentUser = { ...session.currentUser!, permissions: [] };
    expect(vi.mocked(createDingTalkApprovalSync).mock.calls[0][1]?.aborted).toBe(true);
    finish({ id: actor, workflowInstanceId: workflowId, title: '审批', originatorUserId: 'owner_1', deptId: 12,
      summary: null, processCode: 'local', idempotencyKey: 'local', statusKey: 'pending_outbound',
      dingTalkProcessInstanceId: null, externalStatusKey: null, externalResultKey: null, lastErrorCode: null,
      lastSyncedAtUtc: null, createdAtUtc: '2026-12-12T00:00:00Z', updatedAtUtc: null, canReconcile: false });
    await flushPromises();
    expect(ElMessage.success).not.toHaveBeenCalled();
    expect(listDingTalkApprovalSync).toHaveBeenCalledOnce();
  });
});
