import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { useSessionStore } from '../auth/session';
import { getMyWorkflowCcDetail, listMyWorkflowCc, markWorkflowCcRead } from '../api/workflow-cc';
import WorkflowCcView from './WorkflowCcView.vue';

vi.mock('../api/workflow-cc', () => ({
  getMyWorkflowCcDetail: vi.fn(),
  listMyWorkflowCc: vi.fn(),
  markWorkflowCcRead: vi.fn()
}));

const record = {
  id: '019c1a90-8f9b-7b9c-9cf4-b2c7f5a1d001',
  instanceId: '019c1a90-8f9b-7b9c-9cf4-b2c7f5a1d002',
  stepId: '019c1a90-8f9b-7b9c-9cf4-b2c7f5a1d003',
  nodeKey: 'copy',
  businessTitle: null,
  businessType: 'leave.request',
  businessId: 'REQ-001',
  createdAtUtc: '2026-09-04T00:00:00Z',
  readAtUtc: null
};

describe('WorkflowCcView', () => {
  beforeEach(() => {
    vi.mocked(listMyWorkflowCc).mockReset().mockResolvedValue([record]);
    vi.mocked(markWorkflowCcRead).mockReset().mockResolvedValue({
      id: record.id,
      readAtUtc: '2026-09-04T00:01:00Z'
    });
  });

  it('查看只读字段不会标记已读，撤权后丢弃正在返回的详情', async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    const session = useSessionStore();
    session.state = 'authenticated';
    session.currentUser = { id: record.instanceId, username: 'cc', displayName: '抄送人', tenantId: null,
      actorScope: 'host', scope: 'host', isSuperAdministrator: false, passwordChangeRequired: false,
      permissions: ['workflow.cc.read'], sessionId: record.id, preferredLocale: 'zh-CN', profileVersion: 1 };
    const detail = { id: record.id, instanceId: record.instanceId, stepId: record.stepId, nodeKey: record.nodeKey,
      fields: [{ fieldKey: 'title', fieldTypeKey: 'text', value: '当时的标题' },
        { fieldKey: 'rows', fieldTypeKey: 'subtable', value: [{ item: '可见明细', qty: 0 }] }] };
    vi.mocked(getMyWorkflowCcDetail).mockResolvedValueOnce(detail);
    const wrapper = mount(WorkflowCcView, { global: { plugins: [pinia], stubs: { ElDrawer: { template: '<section><slot /></section>' } } } });
    try {
      await flushPromises();
      await wrapper.get('[data-testid="workflow-cc-detail"]').trigger('click');
      await flushPromises();
      expect(wrapper.text()).toContain('当时的标题');
      expect(wrapper.text()).toContain('可见明细');
      expect(markWorkflowCcRead).not.toHaveBeenCalled();
      let finish!: (value: typeof detail) => void;
      vi.mocked(getMyWorkflowCcDetail).mockImplementationOnce(() => new Promise<typeof detail>(resolve => { finish = resolve; }));
      await wrapper.get('[data-testid="workflow-cc-detail"]').trigger('click');
      const signal = vi.mocked(getMyWorkflowCcDetail).mock.calls.at(-1)![1]!;
      session.currentUser = { ...session.currentUser, permissions: [] };
      finish(detail);
      await flushPromises();
      expect(signal.aborted).toBe(true);
      expect(wrapper.text()).not.toContain('当时的标题');
      expect(wrapper.find('[data-testid="workflow-cc-values"]').exists()).toBe(false);
    } finally { wrapper.unmount(); }
  });

  it('展示本人未读抄送并按精确权限标记已读', async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    useSessionStore().state = 'authenticated';
    useSessionStore().currentUser = {
      id: '019c1a90-8f9b-7b9c-9cf4-b2c7f5a1d004',
      username: 'recipient',
      displayName: '抄送人',
      tenantId: null,
      actorScope: 'host',
      scope: 'host',
      isSuperAdministrator: false,
    passwordChangeRequired: false,
      permissions: ['workflow.cc.read', 'workflow.cc.mark_read'],
      sessionId: '019c1a90-8f9b-7b9c-9cf4-b2c7f5a1d005',
      preferredLocale: 'zh-CN',
      profileVersion: 1
    };
    const wrapper = mount(WorkflowCcView, { global: { plugins: [pinia] } });
    await flushPromises();

    expect(wrapper.text()).toContain('REQ-001');
    await wrapper.get('[data-testid="workflow-cc-mark-read"]').trigger('click');
    await flushPromises();
    expect(markWorkflowCcRead).toHaveBeenCalledWith(record.id, expect.any(AbortSignal));
    vi.mocked(listMyWorkflowCc).mockResolvedValueOnce([]);
    wrapper.getComponent({ name: 'ElInputNumber' }).vm.$emit('change', 2);
    await flushPromises();
    expect(listMyWorkflowCc).toHaveBeenCalledWith(expect.any(AbortSignal), 2, undefined);
    expect(wrapper.text()).not.toContain('REQ-001');
    wrapper.unmount();
  });
});
