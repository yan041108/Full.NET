import { defineComponent, reactive } from 'vue';
import { createPinia, setActivePinia } from 'pinia';
import { flushPromises, mount } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ElMessage } from 'element-plus';
import { useSessionStore } from '../auth/session';
import { useNotificationProviderPage } from '../composables/useNotificationProviderPage';
import { createDingTalkApprovalSync, listDingTalkApprovalSync } from '../api/dingtalk-approval-sync';
import DingTalkApprovalSyncView from './DingTalkApprovalSyncView.vue';

vi.mock('../api/dingtalk-approval-sync', () => ({
  createDingTalkApprovalSync: vi.fn(), listDingTalkApprovalSync: vi.fn(), retryDingTalkApprovalSync: vi.fn()
}));

const actor = '019bc2b1-2a40-7cc3-8992-a80de51bf291';
const workflowId = '019bc2b1-2a40-7cc3-8992-a80de51bf292';
const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf293';
const bindingRead = 'notifications.wechat_miniprogram_bindings.read';
const syncRead = 'notifications.dingtalk_approval_sync.read';
const syncCreate = 'notifications.dingtalk_approval_sync.create';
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

async function editor(permissions = [syncRead, syncCreate]) {
  const { pinia, session } = signIn(permissions);
  const wrapper = mount(DingTalkApprovalSyncView, { global: { plugins: [pinia], directives: { loading: {} } } });
  unmount = () => wrapper.unmount();
  await flushPromises();
  const field = (name: string) => wrapper.get('[data-testid="dingtalk-sync-' + name + '"]');
  async function fill(dept = '12') {
    await field('workflow-instance-id').setValue(workflowId);
    await field('originator-user-id').setValue('owner_1');
    await field('dept-id').setValue(dept);
    await field('title').setValue('审批');
  }
  return { wrapper, session, field, fill };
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
  it('只读用户不显示登记表单，只有写权限也不能读取页面', async () => {
    const { session, wrapper } = await editor([syncRead]);
    expect(wrapper.find('[data-testid="dingtalk-sync-create"]').exists()).toBe(false);
    session.currentUser = { ...session.currentUser!, permissions: [syncCreate] };
    await flushPromises();
    expect(wrapper.find('section').exists()).toBe(false);
    expect(listDingTalkApprovalSync).toHaveBeenCalledOnce();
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
      lastSyncedAtUtc: null, createdAtUtc: '2026-12-12T00:00:00Z', updatedAtUtc: null });
    await flushPromises();
    expect(ElMessage.success).not.toHaveBeenCalled();
    expect(listDingTalkApprovalSync).toHaveBeenCalledOnce();
  });
});
