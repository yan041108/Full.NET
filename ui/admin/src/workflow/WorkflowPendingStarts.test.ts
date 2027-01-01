import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { useSessionStore } from '../auth/session';
import { listPendingStarts, confirmPendingStart } from '../api/workflow-subprocess-starts';
import WorkflowPendingStarts from './WorkflowPendingStarts.vue';

vi.mock('../api/workflow-subprocess-starts', () => ({ listPendingStarts: vi.fn(), confirmPendingStart: vi.fn() }));
const id = '01912345-6789-7abc-8def-0123456789ab';
const rows = { page: 1, hasMore: false, items: [{ itemId: id, callId: id, parentInstanceId: id, definitionVersionId: id,
  sequenceNo: 1, revision: 1, nodeKey: 'child', nodeName: '指定用户的子流程', createdAtUtc: '2026-12-01T00:00:00Z' }] };
function setup(permissions = ['workflow.instances.start']) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.state = 'authenticated';
  session.currentUser = { id, username: 'starter', displayName: 'Starter', tenantId: null, actorScope: 'host', scope: 'host',
    isSuperAdministrator: false, passwordChangeRequired: false, permissions, sessionId: id, preferredLocale: 'zh-CN', profileVersion: 1 };
  const wrapper = mount(WorkflowPendingStarts, { global: { plugins: [pinia], stubs: {
    ElDrawer: { template: '<aside><slot /></aside>' },
    WorkflowStarterSelectionPicker: { template: '<button id="ready" @click="$emit(&quot;ready&quot;, true)" />' }
  } } });
  return { wrapper, session };
}
beforeEach(() => vi.clearAllMocks());
describe('我的待发起子流程', () => {
  it('无发起权限不展示入口、不读取列表', () => {
    const { wrapper } = setup([]);
    expect(wrapper.find('button').exists()).toBe(false);
    expect(listPendingStarts).not.toHaveBeenCalled();
    wrapper.unmount();
  });
  it('切换身份立即清空，迟到的列表不能覆盖新会话', async () => {
    let resolve!: (value: typeof rows) => void;
    vi.mocked(listPendingStarts).mockImplementationOnce(() => new Promise(done => { resolve = done; }));
    const { wrapper, session } = setup();
    await wrapper.get('button').trigger('click');
    session.currentUser = { ...session.currentUser!, sessionId: '01912345-6789-7abc-8def-0123456789ac' };
    resolve(rows);
    await flushPromises();
    expect(vi.mocked(listPendingStarts).mock.calls[0]?.[1].aborted).toBe(true);
    expect(wrapper.find('aside').exists()).toBe(false);
    wrapper.unmount();
  });
  it('选人未完成或正在提交时不允许重复确认，失败后须刷新', async () => {
    vi.mocked(listPendingStarts).mockResolvedValueOnce(rows);
    vi.mocked(confirmPendingStart).mockRejectedValueOnce(new Error('expired'));
    const { wrapper } = setup();
    await wrapper.get('button').trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="workflow-pending-choose"]').trigger('click');
    const submit = wrapper.get('[data-testid="workflow-pending-confirm"]');
    expect(submit.attributes('disabled')).toBeDefined();
    await wrapper.get('#ready').trigger('click');
    await Promise.all([submit.trigger('click'), submit.trigger('click')]);
    await flushPromises();
    expect(confirmPendingStart).toHaveBeenCalledTimes(1);
    expect(wrapper.find('[role="alert"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="workflow-pending-confirm"]').exists()).toBe(false);
    wrapper.unmount();
  });
});
