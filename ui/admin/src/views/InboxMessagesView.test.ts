import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { ElMessageBox } from 'element-plus';
import { listHostUsers } from '../api/users';
import { listTenantMembers } from '../api/tenant-members';
import InboxMessagesView from './InboxMessagesView.vue';
import { useSessionStore } from '../auth/session';
import {
  getInboxUnreadCount,
  markAllInboxMessagesRead,
  markInboxMessageRead,
  sendHostInboxMessage,
  sendTenantInboxMessage,
  archiveInboxMessages
} from '../api/inbox-messages';
import { listInboxMessagesCursor } from '../api/inbox-message-cursor';

const push = vi.hoisted(() => vi.fn());
vi.mock('vue-router', () => ({ useRouter: () => ({ push }) }));

vi.mock('../api/inbox-message-cursor', () => ({ listInboxMessagesCursor: vi.fn() }));
vi.mock('../api/inbox-messages', () => ({
  getInboxUnreadCount: vi.fn(),
  markAllInboxMessagesRead: vi.fn(),
  markInboxMessageRead: vi.fn(),
  sendHostInboxMessage: vi.fn(),
  sendTenantInboxMessage: vi.fn(),
  archiveInboxMessages: vi.fn().mockResolvedValue({ unreadCount: 0 })
}));

vi.mock('../api/tenant-members', () => ({ listTenantMembers: vi.fn() }));

vi.mock('../api/users', () => ({
  listHostUsers: vi.fn().mockResolvedValue({
    items: [
      {
        id: '01912345-6789-7abc-8def-0123456789ad',
        username: 'alice',
        displayName: 'Alice',
        accountType: 'standard',
        isActive: true,
        createdAtUtc: '2026-07-26T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      }
    ],
    page: 1,
    pageSize: 200,
    total: 1
  })
}));

vi.mock('../notifications/realtime', () => ({
  useNotificationsRealtime: () => ({
    inboxRevision: () => 0,
    refreshUnreadCount: vi.fn()
  })
}));

const listMock = vi.mocked(listInboxMessagesCursor);
const unreadMock = vi.mocked(getInboxUnreadCount);

const unreadMessage = {
  id: '01912345-6789-7abc-8def-0123456789ab',
  title: 'unread-title',
  content: 'unread-content',
  status: 'unread' as const,
  readAtUtc: null,
  createdAtUtc: '2026-07-26T00:00:00Z',
  createdByUserId: '01912345-6789-7abc-8def-0123456789ac'
};

const readReceipt = { ...unreadMessage, status: 'read' as const, readAtUtc: '2026-07-27T00:00:00Z' };
const sentReceipt = { ...unreadMessage, createdByUserId: '019bc2b1-2a40-7cc3-8992-a80de51bf296', title: '通知', content: '正文' };

async function composeHost() {
  const wrapper = mountWithPermissions(['notifications.inbox.read', 'notifications.inbox.send', 'identity.users.read']);
  await flushPromises();
  await wrapper.get('[data-testid="inbox-messages-nav-compose"]').trigger('click');
  await flushPromises();
  wrapper.getComponent({ name: 'ElSelect' }).vm.$emit('update:modelValue', ['01912345-6789-7abc-8def-0123456789ad']);
  await wrapper.get('.inbox-compose input[maxlength="200"]').setValue('通知');
  await wrapper.get('.inbox-compose textarea').setValue('正文');
  return wrapper;
}

function mountWithPermissions(permissions: string[], tenantId: string | null = null) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.state = 'authenticated';
  session.currentUser = {
    id: '019bc2b1-2a40-7cc3-8992-a80de51bf296',
    username: 'admin',
    displayName: '\u7ba1\u7406\u5458',
    tenantId,
    actorScope: 'host',
    scope: tenantId ? 'tenant:' + tenantId.replaceAll('-', '') : 'host',
    isSuperAdministrator: false,
    passwordChangeRequired: false,
    permissions,
    sessionId: '019bc2b1-2a40-7cc3-8992-a80de51bf297',
    preferredLocale: 'zh-CN',
    profileVersion: 1
  };
  return mount(InboxMessagesView, { global: { plugins: [pinia], directives: { loading: {} } } });
}

describe('Vue Host \u6d88\u606f\u4e2d\u5fc3\u9875', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(markInboxMessageRead).mockResolvedValue(readReceipt);
    listMock.mockReset().mockResolvedValue({
      items: [unreadMessage],
      nextCursor: null, hasMore: false
    });
    unreadMock.mockReset().mockResolvedValue({ unreadCount: 1 });
  });

  it('下一页失败时保留当前页码和边界，允许原位重试', async () => {
    listMock.mockResolvedValueOnce({ items: [unreadMessage], hasMore: true, nextCursor: 'cursor-a' })
      .mockRejectedValueOnce(new Error('transport'))
      .mockResolvedValueOnce({ items: [], hasMore: false, nextCursor: null });
    const wrapper = mountWithPermissions(['notifications.inbox.read']);
    try {
      await flushPromises();
      const pager = wrapper.getComponent({ name: 'ElPagination' });
      pager.vm.$emit('update:current-page', 2);
      await flushPromises();
      expect(pager.props('currentPage')).toBe(1);
      expect(wrapper.text()).toContain(unreadMessage.title);
      pager.vm.$emit('update:current-page', 2);
      await flushPromises();
      expect(listMock).toHaveBeenLastCalledWith(expect.objectContaining({ cursor: 'cursor-a' }), expect.any(AbortSignal));
      expect(pager.props('currentPage')).toBe(2);
    } finally { wrapper.unmount(); }
  });

  it('顺序浏览沿用上一页的边界，切换页大小重新开始', async () => {
    listMock.mockResolvedValueOnce({ items: [unreadMessage], hasMore: true, nextCursor: 'cursor-a' });
    const wrapper = mountWithPermissions(['notifications.inbox.read']);
    try {
      await flushPromises();
      const pager = wrapper.getComponent({ name: 'ElPagination' });
      pager.vm.$emit('update:current-page', 2);
      await flushPromises();
      expect(listMock).toHaveBeenLastCalledWith(expect.objectContaining({ cursor: 'cursor-a' }), expect.any(AbortSignal));
      pager.vm.$emit('update:page-size', 50);
      await flushPromises();
      expect(listMock).toHaveBeenLastCalledWith(expect.objectContaining({ pageSize: 50, cursor: undefined }), expect.any(AbortSignal));
    } finally { wrapper.unmount(); }
  });

  it.each([
    ['host', true, false, true], ['host', false, false, false],
    ['host', true, true, false], ['tenant', true, false, false]
  ] as const)('任务失败通知按工作区、读取权限和撤回状态显示入口 %s %s %s', async (scope, allowed, revoked, visible) => {
    const resourceId = '01912345-6789-7abc-8def-0123456789ad';
    const message = { ...unreadMessage, producerKey: 'jobs', sceneKey: 'jobs.execution_failed',
      revokedAtUtc: revoked ? '2026-12-29T10:20:00Z' : null,
      deepLink: { resourceTypeKey: 'job_execution' as const, resourceId } };
    listMock.mockResolvedValue({ items: [message], nextCursor: null, hasMore: false });
    const wrapper = mountWithPermissions(['notifications.inbox.read', 'workflow.instances.read',
      ...(allowed ? ['jobs.executions.read'] : [])], scope === 'tenant' ? unreadMessage.id : null);
    try {
      await flushPromises();
      wrapper.getComponent({ name: 'ElTable' }).vm.$emit('row-click', message);
      await flushPromises();
      const action = wrapper.getComponent({ name: 'ElDrawer' }).find('[data-testid="inbox-open-resource"]');
      expect(action.exists()).toBe(visible);
      if (visible) {
        await action.trigger('click');
        expect(push).toHaveBeenCalledWith({ name: 'host-job-executions', query: { executionId: resourceId } });
      } else expect(push).not.toHaveBeenCalled();
    } finally { wrapper.unmount(); }
  });

  it.each([
    ['reminder', true, false, 'workflow_todo', true],
    ['manual_reminder', true, false, 'workflow_todo', true],
    ['escalation', true, false, 'workflow_todo', true],
    ['escalation', false, false, 'workflow_todo', false],
    ['escalation', true, false, 'workflow_instance', false],
    ['reminder', true, true, 'workflow_todo', false]
  ] as const)('催办和升级消息按待办权限、资源类型和撤回状态跳转 %s %s %s %s', async (scene, allowed, revoked, resourceTypeKey, visible) => {
    const resourceId = '01912345-6789-7abc-8def-0123456789ad';
    const message = { ...unreadMessage, producerKey: 'workflow', sceneKey: 'workflow.todo.' + scene,
      revokedAtUtc: revoked ? '2026-12-29T10:20:00Z' : null, deepLink: { resourceTypeKey, resourceId } };
    listMock.mockResolvedValue({ items: [message], nextCursor: null, hasMore: false });
    const wrapper = mountWithPermissions(['notifications.inbox.read', 'workflow.instances.read', ...(allowed ? ['workflow.todos.read'] : [])]);
    try {
      await flushPromises();
      wrapper.getComponent({ name: 'ElTable' }).vm.$emit('row-click', message);
      await flushPromises();
      const drawer = wrapper.getComponent({ name: 'ElDrawer' });
      const action = drawer.find('[data-testid="inbox-open-resource"]');
      expect(action.exists()).toBe(visible);
      if (scene === 'escalation') expect(drawer.text()).toContain('升级通知不会转交待办');
      if (visible) {
        expect(action.text()).toBe('查看待办');
        await action.trigger('click');
        expect(push).toHaveBeenCalledWith({ name: 'workflow-todos', query: { resourceId } });
      } else expect(push).not.toHaveBeenCalled();
    } finally { wrapper.unmount(); }
  });

  it('抄送深链按抄送权限进入本人对应实例，无需流程实例列表权限', async () => {
    const resourceId = '01912345-6789-7abc-8def-0123456789ad';
    const message = { ...unreadMessage, producerKey: 'workflow', sceneKey: 'workflow.cc.assigned',
      deepLink: { resourceTypeKey: 'workflow_instance' as const, resourceId } };
    listMock.mockResolvedValue({ items: [message], nextCursor: null, hasMore: false });
    const wrapper = mountWithPermissions(['notifications.inbox.read', 'workflow.cc.read']);
    try {
      await flushPromises();
      wrapper.getComponent({ name: 'ElTable' }).vm.$emit('row-click', message);
      await flushPromises();
      await wrapper.getComponent({ name: 'ElDrawer' }).get('[data-testid="inbox-open-resource"]').trigger('click');
      expect(push).toHaveBeenCalledWith({ name: 'workflow-cc', query: { instanceId: resourceId } });
    } finally { wrapper.unmount(); }
  });

  it('租户成员收信后标记已读、归档并按服务端回执刷新未读数', async () => {
    const wrapper = mountWithPermissions(['notifications.inbox.read', 'notifications.inbox.mark_read',
      'notifications.inbox.archive'], '019bc2b1-2a40-7cc3-8992-a80de51bf294');
    await flushPromises();
    expect(wrapper.get('.inbox-inbox-pane__count').text()).toBe('(1)');
    unreadMock.mockResolvedValue({ unreadCount: 0 });
    listMock.mockResolvedValue({ items: [{ ...unreadMessage, status: 'read', readAtUtc: '2026-07-27T00:00:00Z' }],
      nextCursor: null, hasMore: false });
    await wrapper.get('[data-testid="inbox-messages-mark-read"]').trigger('click');
    await flushPromises();
    expect(markInboxMessageRead).toHaveBeenCalledWith(unreadMessage.id, expect.any(AbortSignal));
    expect(wrapper.get('.inbox-inbox-pane__count').text()).toBe('(0)');
    listMock.mockResolvedValue({ items: [], nextCursor: null, hasMore: false });
    await wrapper.get('[data-testid="inbox-messages-archive"]').trigger('click');
    await flushPromises();
    expect(archiveInboxMessages).toHaveBeenCalledWith([unreadMessage.id], false, expect.any(AbortSignal));
    expect(wrapper.text()).not.toContain(unreadMessage.title);
    await wrapper.findAll('button').find(button => button.text() === '已归档')!.trigger('click');
    await flushPromises();
    const title = wrapper.get('[data-testid="inbox-messages-list-title"]');
    expect(title.text()).toBe('已归档');
    expect(listMock).toHaveBeenLastCalledWith(expect.objectContaining({ archived: true }), expect.any(AbortSignal));
    await wrapper.get('[data-testid="inbox-messages-nav-inbox"]').trigger('click');
    await flushPromises();
    expect(title.text()).toContain('收件箱');
    expect(listMock).toHaveBeenLastCalledWith(expect.objectContaining({ archived: false }), expect.any(AbortSignal));
    expect(listHostUsers).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('只读用户被撤销权限后清空旧信件和详情，不再刷新本人收件箱', async () => {
    const wrapper = mountWithPermissions(['notifications.inbox.read']);
    try {
      await flushPromises();
      wrapper.getComponent({ name: 'ElTable' }).vm.$emit('row-click', unreadMessage);
      await flushPromises();
      expect(wrapper.getComponent({ name: 'ElDrawer' }).text()).toContain(unreadMessage.content);
      const session = useSessionStore();
      session.currentUser = { ...session.currentUser!, permissions: [] };
      await flushPromises();
      expect(wrapper.getComponent({ name: 'ElDrawer' }).text()).not.toContain(unreadMessage.content);
      expect(wrapper.text()).not.toContain(unreadMessage.title);
      expect(listMock).toHaveBeenCalledTimes(1);
      expect(unreadMock).toHaveBeenCalledTimes(1);
    } finally {
      wrapper.unmount();
    }
  });

  it('标记后列表不再包含该消息时，已打开的详情使用已读回执', async () => {
    const wrapper = mountWithPermissions(['notifications.inbox.read', 'notifications.inbox.mark_read']);
    try {
      await flushPromises();
      wrapper.getComponent({ name: 'ElTable' }).vm.$emit('row-click', unreadMessage);
      await flushPromises();
      const readAtUtc = '2026-07-27T00:00:00Z';
      vi.mocked(markInboxMessageRead).mockResolvedValueOnce({ ...unreadMessage, status: 'read', readAtUtc });
      listMock.mockResolvedValue({ items: [], nextCursor: null, hasMore: false });
      const drawer = wrapper.getComponent({ name: 'ElDrawer' });
      await drawer.get('[data-testid="inbox-messages-detail-mark-read"]').trigger('click');
      await flushPromises();
      expect(drawer.text()).toContain(readAtUtc);
      expect(drawer.find('[data-testid="inbox-messages-detail-mark-read"]').exists()).toBe(false);
    } finally {
      wrapper.unmount();
    }
  });

  it('租户只使用本企业成员目录，多人发送失败后只重试未成功的收件人', async () => {
    const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf294';
    const ids = [unreadMessage.id, unreadMessage.createdByUserId];
    const members = ids.map(userId => ({ userId, id: userId, tenantId, username: userId, displayName: userId,
      memberRole: 'Member', status: 'Active', createdAtUtc: '', updatedAtUtc: '', version: 1 }));
    vi.mocked(listTenantMembers)
      .mockResolvedValueOnce({ page: 1, pageSize: 100, total: 101, items: members.slice(0, 1) })
      .mockResolvedValueOnce({ page: 2, pageSize: 100, total: 101, items: members.slice(1) });
    const confirm = vi.spyOn(ElMessageBox, 'confirm')
      .mockResolvedValue('confirm' as Awaited<ReturnType<typeof ElMessageBox.confirm>>);
    const send = vi.mocked(sendTenantInboxMessage).mockResolvedValueOnce(sentReceipt)
      .mockRejectedValueOnce({ status: 409, code: 'notifications.rejected' }).mockResolvedValue({ ...sentReceipt, id: ids[1]! });
    const wrapper = mountWithPermissions(['notifications.inbox.read', 'notifications.inbox.send', 'identity.tenant_members.read'], tenantId);
    try {
      await flushPromises();
      await wrapper.get('[data-testid="inbox-messages-nav-compose"]').trigger('click');
      await flushPromises();
      expect(listHostUsers).not.toHaveBeenCalled();
      expect(listTenantMembers).toHaveBeenCalledWith({ page: 1, pageSize: 100, status: 'Active' }, expect.any(AbortSignal));
      await wrapper.get('[data-testid="inbox-messages-more-recipients"]').trigger('click');
      await flushPromises();
      expect(listTenantMembers).toHaveBeenLastCalledWith({ page: 2, pageSize: 100, status: 'Active' }, expect.any(AbortSignal));
      expect(wrapper.find('[data-testid="inbox-messages-more-recipients"]').exists()).toBe(false);
      expect(wrapper.findAllComponents({ name: 'ElOption' }).map(option => option.props('value'))).toEqual(ids);
      wrapper.getComponent({ name: 'ElSelect' }).vm.$emit('update:modelValue', ids);
      await wrapper.get('.inbox-compose input[maxlength="200"]').setValue('通知');
      await wrapper.get('.inbox-compose textarea').setValue('正文');
      const button = wrapper.get('[data-testid="inbox-messages-send"]');
      await button.trigger('click');
      await flushPromises();
      expect(send).toHaveBeenCalledTimes(2);
      await button.trigger('click');
      await flushPromises();
      expect(send.mock.calls.map(call => call[0])).toEqual([ids[0], ids[1], ids[1]]);
      expect(sendHostInboxMessage).not.toHaveBeenCalled();
    } finally {
      confirm.mockRestore();
      wrapper.unmount();
    }
  });

  it('\u4ec5\u6709 read \u65f6\u4e0d\u663e\u793a\u53d1\u9001\u4e0e\u5df2\u8bfb\u64cd\u4f5c', async () => {
    const wrapper = mountWithPermissions(['notifications.inbox.read']);
    await flushPromises();

    expect(wrapper.get('[data-testid="inbox-messages-list-title"]').text()).toContain('\u6536\u4ef6\u7bb1');
    expect(wrapper.find('[data-testid="inbox-messages-send"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="inbox-messages-mark-read"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="inbox-messages-mark-all-read"]').exists()).toBe(false);
  });

  it('send-only \u53ea\u663e\u793a\u53d1\u9001\u8868\u5355', async () => {
    const wrapper = mountWithPermissions([
      'notifications.inbox.read',
      'notifications.inbox.send'
    ]);
    await flushPromises();
    await wrapper.get('[data-testid="inbox-messages-nav-compose"]').trigger('click');
    await flushPromises();

    expect(wrapper.find('[data-testid="inbox-messages-send"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="inbox-messages-recipient"]').exists()).toBe(true);
    expect(wrapper.getComponent({ name: 'ElSelect' }).props('disabled')).toBe(true);
    expect(listHostUsers).not.toHaveBeenCalled();
    expect(listTenantMembers).not.toHaveBeenCalled();
    expect(wrapper.find('[data-testid="inbox-messages-mark-read"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="inbox-messages-mark-all-read"]').exists()).toBe(false);
  });

  it('mark-read-only \u53ea\u663e\u793a\u5355\u6761\u5df2\u8bfb\u6309\u94ae', async () => {
    const wrapper = mountWithPermissions([
      'notifications.inbox.read',
      'notifications.inbox.mark_read'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="inbox-messages-send"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="inbox-messages-mark-read"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="inbox-messages-mark-all-read"]').exists()).toBe(false);
  });

  it('mark-all-read-only \u53ea\u663e\u793a\u5168\u90e8\u5df2\u8bfb\u6309\u94ae', async () => {
    const wrapper = mountWithPermissions([
      'notifications.inbox.read',
      'notifications.inbox.mark_all_read'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="inbox-messages-send"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="inbox-messages-mark-read"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="inbox-messages-mark-all-read"]').exists()).toBe(true);
  });

  it('切换会话不等待旧列表，迟到的旧消息不能回填', async () => {
    const pending = Promise.withResolvers<Awaited<ReturnType<typeof listInboxMessagesCursor>>>();
    listMock.mockReturnValueOnce(pending.promise).mockResolvedValueOnce({ nextCursor: null, hasMore: false, items: [] });
    const wrapper = mountWithPermissions(['notifications.inbox.read']);
    await flushPromises();
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, sessionId: unreadMessage.id };
    expect(listMock.mock.calls[0]![1]?.aborted).toBe(true);
    await flushPromises();
    expect(listMock).toHaveBeenCalledTimes(2);
    pending.resolve({ nextCursor: null, hasMore: false, items: [unreadMessage] });
    await flushPromises();
    expect(wrapper.text()).not.toContain(unreadMessage.title);
    wrapper.unmount();
  });

  it('归档箱不保留收件箱选中项，也不允许单条或全部已读', async () => {
    const wrapper = mountWithPermissions(['notifications.inbox.read', 'notifications.inbox.mark_read',
      'notifications.inbox.mark_all_read', 'notifications.inbox.archive', 'notifications.inbox.archive_batch']);
    await flushPromises();
    wrapper.getComponent({ name: 'ElTable' }).vm.$emit('selection-change', [unreadMessage]);
    await wrapper.get('[data-testid="inbox-toggle-archive"]').trigger('click');
    await flushPromises();
    for (const action of ['archive', 'archive-batch', 'mark-read', 'mark-all-read']) {
      expect(wrapper.find(`[data-testid="inbox-messages-${action}"]`).exists()).toBe(false);
    }
    await wrapper.get('[data-testid="inbox-toggle-archive"]').trigger('click');
    await flushPromises();
    const archive = wrapper.get('[data-testid="inbox-messages-archive-batch"]');
    expect(archive.attributes('disabled')).toBeDefined();
    wrapper.getComponent({ name: 'ElTable' }).vm.$emit('selection-change', [{ ...unreadMessage }]);
    await flushPromises();
    await archive.trigger('click');
    expect(archiveInboxMessages).not.toHaveBeenCalled();
    wrapper.getComponent({ name: 'ElTable' }).vm.$emit('selection-change', [unreadMessage]);
    await flushPromises();
    await archive.trigger('click');
    await flushPromises();
    expect(archiveInboxMessages).toHaveBeenCalledWith([unreadMessage.id], true, expect.any(AbortSignal));
    wrapper.unmount();
  });

  it('已读回执必须匹配消息，刷新发现撤回后移除旧详情正文', async () => {
    const wrapper = mountWithPermissions(['notifications.inbox.read', 'notifications.inbox.mark_read']);
    await flushPromises();
    wrapper.getComponent({ name: 'ElTable' }).vm.$emit('row-click', unreadMessage);
    await flushPromises();
    const drawer = wrapper.getComponent({ name: 'ElDrawer' });
    vi.mocked(markInboxMessageRead).mockResolvedValueOnce({ ...readReceipt, id: unreadMessage.createdByUserId });
    await drawer.get('[data-testid="inbox-messages-detail-mark-read"]').trigger('click');
    await flushPromises();
    expect(listMock).toHaveBeenCalledTimes(1);
    listMock.mockResolvedValueOnce({ items: [{ ...unreadMessage, revokedAtUtc: readReceipt.readAtUtc, content: '已撤回' }],
      nextCursor: null, hasMore: false });
    await drawer.get('[data-testid="inbox-messages-detail-mark-read"]').trigger('click');
    await flushPromises();
    expect(drawer.text()).not.toContain(unreadMessage.content);
    expect(drawer.text()).toContain('已撤回');
    expect(drawer.find('[data-testid="inbox-messages-detail-mark-read"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it('发送确认期间撤销权限再恢复，旧确认不能触发投递', async () => {
    const pending = Promise.withResolvers<Awaited<ReturnType<typeof ElMessageBox.confirm>>>();
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockReturnValueOnce(pending.promise);
    const wrapper = await composeHost();
    try {
      await wrapper.get('[data-testid="inbox-messages-send"]').trigger('click');
      expect(confirm).toHaveBeenCalledOnce();
      const session = useSessionStore();
      const original = session.currentUser!;
      session.currentUser = { ...original, permissions: ['notifications.inbox.read'] };
      session.currentUser = original;
      pending.resolve('confirm' as Awaited<ReturnType<typeof ElMessageBox.confirm>>);
      await flushPromises();
      expect(sendHostInboxMessage).not.toHaveBeenCalled();
      expect(wrapper.find('.inbox-compose').exists()).toBe(false);
    } finally {
      wrapper.unmount();
      confirm.mockRestore();
    }
  });

  it('多人发送中切换租户后取消请求，迟到回执不发送给下一人也不清空新草稿', async () => {
    const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf294';
    const ids = [unreadMessage.id, unreadMessage.createdByUserId];
    const items = ids.map(userId => ({ userId, id: userId, tenantId, username: userId, displayName: userId,
      memberRole: 'Member', status: 'Active', createdAtUtc: '', updatedAtUtc: '', version: 1 }));
    vi.mocked(listTenantMembers).mockResolvedValueOnce({ page: 1, pageSize: 100, total: 2, items });
    const pending = Promise.withResolvers<Awaited<ReturnType<typeof sendTenantInboxMessage>>>();
    const send = vi.mocked(sendTenantInboxMessage).mockReturnValueOnce(pending.promise);
    const confirm = vi.spyOn(ElMessageBox, 'confirm')
      .mockResolvedValue('confirm' as Awaited<ReturnType<typeof ElMessageBox.confirm>>);
    const wrapper = mountWithPermissions(['notifications.inbox.read', 'notifications.inbox.send',
      'identity.tenant_members.read'], tenantId);
    try {
      await flushPromises();
      await wrapper.get('[data-testid="inbox-messages-nav-compose"]').trigger('click');
      await flushPromises();
      wrapper.getComponent({ name: 'ElSelect' }).vm.$emit('update:modelValue', ids);
      await wrapper.get('.inbox-compose input[maxlength="200"]').setValue('通知');
      await wrapper.get('.inbox-compose textarea').setValue('正文');
      await wrapper.get('[data-testid="inbox-messages-send"]').trigger('click');
      await flushPromises();
      const session = useSessionStore();
      session.switching = true;
      expect(send.mock.calls[0]![3]?.aborted).toBe(true);
      session.currentUser = { ...session.currentUser!, tenantId: null, scope: 'host',
        permissions: ['notifications.inbox.read', 'notifications.inbox.send', 'identity.users.read'] };
      session.switching = false;
      await flushPromises();
      await wrapper.get('[data-testid="inbox-messages-nav-compose"]').trigger('click');
      await flushPromises();
      expect(wrapper.getComponent({ name: 'ElSelect' }).props('modelValue')).toEqual([]);
      await wrapper.get('.inbox-compose textarea').setValue('新草稿');
      pending.resolve(sentReceipt);
      await flushPromises();
      expect(send).toHaveBeenCalledTimes(1);
      expect(wrapper.get<HTMLTextAreaElement>('.inbox-compose textarea').element.value).toBe('新草稿');
    } finally {
      wrapper.unmount();
      confirm.mockRestore();
    }
  });

  it('全部已读请求跨会话返回时不能重置新会话未读数', async () => {
    const pending = Promise.withResolvers<Awaited<ReturnType<typeof markAllInboxMessagesRead>>>();
    const mark = vi.mocked(markAllInboxMessagesRead).mockReturnValueOnce(pending.promise);
    const wrapper = mountWithPermissions(['notifications.inbox.read', 'notifications.inbox.mark_all_read']);
    await flushPromises();
    await wrapper.get('[data-testid="inbox-messages-mark-all-read"]').trigger('click');
    const session = useSessionStore();
    unreadMock.mockResolvedValue({ unreadCount: 3 });
    session.currentUser = { ...session.currentUser!, sessionId: unreadMessage.id };
    expect(mark.mock.calls[0]![0]?.aborted).toBe(true);
    await flushPromises();
    pending.resolve({ unreadCount: 0 });
    await flushPromises();
    expect(wrapper.get('.inbox-inbox-pane__count').text()).toBe('(3)');
    expect(listMock).toHaveBeenCalledTimes(2);
    wrapper.unmount();
  });

  it('网络中断和异常回执须先核对，保留或移除待发人均不会自动重发', async () => {
    const confirm = vi.spyOn(ElMessageBox, 'confirm')
      .mockResolvedValue('confirm' as Awaited<ReturnType<typeof ElMessageBox.confirm>>);
    vi.mocked(sendHostInboxMessage).mockRejectedValueOnce(new Error('offline')).mockResolvedValueOnce(unreadMessage);
    const wrapper = await composeHost();
    try {
      const button = wrapper.get('[data-testid="inbox-messages-send"]');
      await button.trigger('click');
      await flushPromises();
      expect(button.attributes('disabled')).toBeDefined();
      expect(wrapper.get('[role="alert"]').text()).toContain('Alice');
      await wrapper.get('[data-testid="inbox-pending"]').trigger('click');
      expect(sendHostInboxMessage).toHaveBeenCalledOnce();
      await button.trigger('click');
      await flushPromises();
      await wrapper.get('[data-testid="inbox-delivered"]').trigger('click');
      expect(button.attributes('disabled')).toBeDefined();
      expect(sendHostInboxMessage).toHaveBeenCalledTimes(2);
    } finally {
      wrapper.unmount();
      confirm.mockRestore();
    }
  });

  it('个人归档使用独立权限，归档成功刷新列表与未读数', async () => {
    const wrapper = mountWithPermissions(['notifications.inbox.read', 'notifications.inbox.archive']);
    await flushPromises();
    expect(wrapper.find('[data-testid="inbox-messages-archive-batch"]').exists()).toBe(false);
    await wrapper.get('[data-testid="inbox-messages-archive"]').trigger('click');
    await flushPromises();
    expect(archiveInboxMessages).toHaveBeenCalledWith([unreadMessage.id], false, expect.any(AbortSignal));
    expect(markInboxMessageRead).not.toHaveBeenCalled();
  });
});
