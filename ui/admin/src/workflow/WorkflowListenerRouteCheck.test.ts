import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { useSessionStore } from '../auth/session';
import { listNotificationProducerScenes } from '../api/notification-platform';
import { deferred } from '../test/data-output-fixtures';
import WorkflowListenerRouteCheck from './WorkflowListenerRouteCheck.vue';
import WorkflowActivityListenerEditor from './WorkflowActivityListenerEditor.vue';
import type { WorkflowActivityListener } from './workflow-activity-listeners';

vi.mock('../api/notification-platform', () => ({ listNotificationProducerScenes: vi.fn() }));
const list = vi.mocked(listNotificationProducerScenes);
const scene = {
  id: '019bc2b1-2a40-7cc3-8992-a80de51bf299', producerKey: 'workflow', sceneKey: 'workflow.activity.completed',
  policyCategoryKey: 'transactional', allowedChannelKeys: ['inbox', 'email'],
  emergencyOverrideAllowed: false, isEnabled: true, version: 1,
  createdAtUtc: '2026-10-22T00:00:00Z', updatedAtUtc: '2026-10-22T00:00:00Z'
};
const listener: WorkflowActivityListener = {
  listenerKey: 'done', eventKey: 'completed', actionKey: 'notify.initiator.email', actionVersion: 1
};
const button = '[data-testid="workflow-listener-check"]';
const permission = 'notifications.producer_scenes.read';

function setup(permissions = [permission]) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.state = 'authenticated';
  session.currentUser = {
    id: scene.id, username: 'admin', displayName: '管理员', tenantId: null, actorScope: 'host', scope: 'host',
    isSuperAdministrator: false, passwordChangeRequired: false, permissions,
    sessionId: scene.id, preferredLocale: 'zh-CN', profileVersion: 1
  };
  return { pinia, session };
}

function open(permissions = [permission]) {
  const { pinia, session } = setup(permissions);
  const wrapper = mount(WorkflowActivityListenerEditor, {
    props: { modelValue: [listener], disabled: false }, global: { plugins: [pinia] }
  });
  return { wrapper, session };
}

describe('设计器活动通知的场景检查', () => {
  beforeEach(() => list.mockReset());
  it('催办列出获准的工作流渠道和模板键，切换升级或撤销权限后清空结果', async () => {
    const { pinia, session } = setup();
    const wrapper = mount(WorkflowListenerRouteCheck, { props: { timeout: 'reminder', disabled: false }, global: { plugins: [pinia] } });
    try {
      list.mockResolvedValue({ page: 1, pageSize: 100, total: 2, items: [
        { ...scene, sceneKey: 'workflow.todo.reminder', allowedChannelKeys: ['inbox', 'email', 'sms', 'other'] },
        { ...scene, sceneKey: 'workflow.todo.escalation', allowedChannelKeys: ['inbox'] }
      ] });
      await wrapper.get('[data-testid="workflow-reminder-check"]').trigger('click'); await flushPromises();
      const result = wrapper.get('[role=status]').text();
      expect(result).toContain('workflow.todo.reminder.email');
      expect(result).toContain('workflow.todo.reminder.sms');
      expect(result).not.toContain('.other');
      await wrapper.setProps({ timeout: 'escalation' });
      expect(wrapper.find('[role=status]').exists()).toBe(false);
      await wrapper.get('[data-testid="workflow-escalation-check"]').trigger('click'); await flushPromises();
      expect(wrapper.get('[role=status]').text()).toBe('仅站内信');
      session.currentUser = { ...session.currentUser!, permissions: [] };
      await flushPromises();
      expect(wrapper.find('[role=status]').exists()).toBe(false);
      expect(wrapper.find('button').exists()).toBe(false);
    } finally { wrapper.unmount(); }
  });

  it('仅允许外发、未启用站内信的升级场景不能误报可投递', async () => {
    const { pinia } = setup();
    const wrapper = mount(WorkflowListenerRouteCheck, { props: { timeout: 'escalation', disabled: false }, global: { plugins: [pinia] } });
    try {
      list.mockResolvedValue({ page: 1, pageSize: 100, total: 1, items: [
        { ...scene, sceneKey: 'workflow.todo.escalation', allowedChannelKeys: ['email'] }
      ] });
      await wrapper.get('button').trigger('click'); await flushPromises();
      expect(wrapper.get('[role=status]').text()).toContain('未允许站内信');
      expect(wrapper.text()).not.toContain('workflow.todo.escalation.email');
    } finally { wrapper.unmount(); }
  });

  it('企业 Webhook 显示可订阅的完整事件名并跳过通知渠道查询', async () => {
    const { wrapper, session } = open();
    session.currentUser = { ...session.currentUser!, scope: 'tenant', tenantId: scene.id };
    await wrapper.setProps({ modelValue: [{ ...listener, actionKey: 'webhook.activity', eventKey: 'assigned' }] });
    const scope = '[data-testid="workflow-listener-webhook"]';
    expect(wrapper.get(scope).text()).toContain('fullnet.workflow.activity.assigned.done');
    expect(wrapper.find(button).exists()).toBe(false);
    expect(list).not.toHaveBeenCalled();
    await wrapper.setProps({ modelValue: [{ ...listener, actionKey: 'webhook.activity', listenerKey: 'review' }] });
    expect(wrapper.get(scope).text()).toContain('fullnet.workflow.activity.completed.review');
    wrapper.unmount();
  });

  it('无目录权限不显示检查操作，站内信不需要外发模板', async () => {
    const { wrapper } = open([]);
    expect(wrapper.text()).toContain('workflow.activity.completed.email');
    expect(wrapper.find(button).exists()).toBe(false);
    await wrapper.setProps({ modelValue: [{ ...listener, actionKey: 'notify.initiator' }] });
    expect(wrapper.find('[data-testid="workflow-listener-route"]').exists()).toBe(false);
    expect(list).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('跨页匹配工作流生产者，检查结果不改变节点配置', async () => {
    const { wrapper } = open();
    list.mockResolvedValueOnce({ page: 1, pageSize: 100, total: 101,
      items: Array.from({ length: 100 }, (_, i) => ({ ...scene, producerKey: 'other' + i, isEnabled: false })) })
      .mockResolvedValueOnce({ page: 2, pageSize: 100, total: 101, items: [scene] });
    await wrapper.get(button).trigger('click');
    await flushPromises();
    expect(list).toHaveBeenCalledTimes(2);
    expect(wrapper.get('[role=status]').text()).toContain('场景允许这两个渠道');
    expect(wrapper.emitted('update:modelValue')).toBeUndefined();
    await wrapper.setProps({ modelValue: [{ ...listener, eventKey: 'rejected', actionKey: 'notify.initiator.sms' }] });
    expect(wrapper.text()).toContain('workflow.activity.rejected.sms');
    expect(wrapper.find('[role=status]').exists()).toBe(false);
    wrapper.unmount();
  });

  it.each([
    [[{ ...scene, isEnabled: false }], '已停用'],
    [[{ ...scene, allowedChannelKeys: ['email'] }], '同时允许'],
    [[{ ...scene, allowedChannelKeys: ['inbox'] }], '同时允许'],
    [[], '默认仅发送站内信']
  ] as const)('说明场景缺失、停用或渠道受限 %s', async (items, hint) => {
    const { wrapper } = open();
    list.mockResolvedValue({ page: 1, pageSize: 100, total: items.length,
      items: items.map(item => ({ ...item, allowedChannelKeys: [...item.allowedChannelKeys] })) });
    await wrapper.get(button).trigger('click');
    await flushPromises();
    expect(wrapper.get('[role=status]').text()).toContain(hint);
    wrapper.unmount();
  });

  it('目录失败允许重试，撤权后丢弃延迟结果', async () => {
    const { wrapper, session } = open();
    const pending = deferred<Awaited<ReturnType<typeof list>>>();
    list.mockRejectedValueOnce(new Error()).mockReturnValueOnce(pending.promise);
    await wrapper.get(button).trigger('click');
    await flushPromises();
    expect(wrapper.get('[role=status]').text()).toContain('请重试');
    await wrapper.get(button).trigger('click');
    session.currentUser = { ...session.currentUser!, permissions: [] };
    expect(list.mock.calls[1]![2]?.aborted).toBe(true);
    pending.resolve({ page: 1, pageSize: 100, total: 1, items: [scene] });
    await flushPromises();
    expect(wrapper.find(button).exists()).toBe(false);
    expect(wrapper.find('[role=status]').exists()).toBe(false);
    wrapper.unmount();
  });
});
