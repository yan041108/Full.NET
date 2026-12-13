import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';
import { useSessionStore } from '../../../auth/session';
import { notificationsRealtimeKey } from '../../../notifications/realtime';
import { listInboxMessages, markAllInboxMessagesRead } from '../../../api/inbox-messages';
import { listMyHostAnnouncements, markAllMyHostAnnouncementsRead } from '../../../api/my-host-announcements';
import { listMyWorkflowTodos } from '../../../api/workflow-todos';
import ArtNotificationPanel from './ArtNotificationPanel.vue';

vi.mock('../../../api/inbox-messages', () => ({ listInboxMessages: vi.fn(), markAllInboxMessagesRead: vi.fn() }));
vi.mock('../../../api/my-host-announcements', () => ({ listMyHostAnnouncements: vi.fn(), markAllMyHostAnnouncementsRead: vi.fn() }));
vi.mock('../../../api/workflow-todos', () => ({ listMyWorkflowTodos: vi.fn() }));

const inbox = 'notifications.inbox.read';
const announcements = 'notifications.announcements.received.read';
const todos = 'workflow.todos.read';
const tenant = '019bc2b1-2a40-7cc3-8992-a80de51bf293';
const empty = { items: [], total: 0, page: 1, pageSize: 5 };
const message = { id: tenant, title: '未读消息', content: '不展示正文', status: 'unread' as const,
  createdByUserId: null, createdAtUtc: '2026-11-12T00:00:00Z', readAtUtc: null };
const page = { ...empty, total: 1, items: [message] };
const mounted: Array<{ unmount(): void }> = [];

function setup(permissions: string[], tenantId: string | null = null) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.state = 'authenticated';
  session.currentUser = {
    id: '019bc2b1-2a40-7cc3-8992-a80de51bf296', username: 'admin', displayName: '管理员',
    tenantId, actorScope: 'host', scope: tenantId ? 'tenant:' + tenantId.replaceAll('-', '') : 'host',
    isSuperAdministrator: true, passwordChangeRequired: false, permissions,
    sessionId: '019bc2b1-2a40-7cc3-8992-a80de51bf297', preferredLocale: 'zh-CN', profileVersion: 1
  };
  const router = createRouter({ history: createMemoryHistory(), routes: ['inbox-messages', 'my-host-announcements', 'workflow-todos']
    .map(name => ({ name, path: '/' + name, component: { template: '<div />' } })) });
  const realtime = { inboxRevision: ref(0), announcementRevision: ref(0), refreshUnreadCount: vi.fn() };
  const wrapper = mount(ArtNotificationPanel, {
    props: { title: '通知', markReadLabel: '全部已读', viewAllLabel: '查看全部', emptyLabel: '暂无{name}',
      tabNoticeLabel: '公告', tabMessageLabel: '消息', tabPendingLabel: '待办' },
    global: { plugins: [pinia, router], provide: { [notificationsRealtimeKey as symbol]: realtime } }
  });
  mounted.push(wrapper);
  return { wrapper, session, realtime, router };
}

describe('顶部通知面板', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(listInboxMessages).mockResolvedValue(page);
    vi.mocked(listMyHostAnnouncements).mockResolvedValue({ ...empty, total: 1, items: [
      { id: tenant, title: '新公告', isRead: false, kind: 'notice', audienceKind: 'all',
        publishedAtUtc: message.createdAtUtc, readAtUtc: null }
    ] });
    vi.mocked(listMyWorkflowTodos).mockResolvedValue(empty);
  });
  afterEach(() => { mounted.splice(0).forEach(wrapper => wrapper.unmount()); });

  it('无来源读取权限时不加载、不挂载面板，管理权限不能代替收件权限', async () => {
    const { wrapper } = setup(['notifications.announcements.read', 'notifications.inbox.mark_all_read']);
    await flushPromises();
    expect(wrapper.find('[role="dialog"]').exists()).toBe(false);
    expect(listInboxMessages).not.toHaveBeenCalled();
    expect(listMyHostAnnouncements).not.toHaveBeenCalled();
    expect(listMyWorkflowTodos).not.toHaveBeenCalled();
  });

  it('仅按当前标签请求前五条未读消息，租户不显示宿主公告', async () => {
    const { wrapper } = setup([inbox, announcements, todos], tenant);
    await flushPromises();
    expect(listInboxMessages).toHaveBeenCalledWith({ page: 1, pageSize: 5, status: 'unread' }, expect.any(AbortSignal));
    expect(wrapper.text()).toContain('未读消息');
    expect(wrapper.text()).not.toContain('不展示正文');
    expect(wrapper.text()).not.toContain('公告');
    expect(wrapper.text()).not.toContain('全部已读');
    expect(listMyHostAnnouncements).not.toHaveBeenCalled();
    expect(listMyWorkflowTodos).not.toHaveBeenCalled();
    await wrapper.findAll('.art-notification-panel__tabs button')[1]!.trigger('click');
    await flushPromises();
    expect(wrapper.text()).toContain('暂无待办');
    expect(listMyWorkflowTodos).toHaveBeenCalledOnce();
  });

  it('切换栏目取消旧查询，慢响应不得覆盖新栏目或产生写入', async () => {
    const pending = Promise.withResolvers<typeof page>();
    vi.mocked(listInboxMessages).mockReturnValueOnce(pending.promise);
    const { wrapper, router } = setup([inbox, announcements, 'notifications.inbox.mark_all_read']);
    await wrapper.findAll('.art-notification-panel__tabs button')[1]!.trigger('click');
    expect(vi.mocked(listInboxMessages).mock.calls[0]![1]?.aborted).toBe(true);
    pending.resolve(page);
    await flushPromises();
    expect(wrapper.text()).toContain('新公告');
    expect(wrapper.text()).not.toContain('未读消息');
    expect(wrapper.text()).not.toContain('全部已读');
    expect(markAllInboxMessagesRead).not.toHaveBeenCalled();
    await wrapper.get('.art-notification-panel__view-all').trigger('click');
    await flushPromises();
    expect(router.currentRoute.value.name).toBe('my-host-announcements');
  });

  it('区分读取失败与空列表，刷新后可以恢复', async () => {
    vi.mocked(listInboxMessages).mockRejectedValueOnce(new Error('offline'));
    const { wrapper } = setup([inbox]);
    await flushPromises();
    expect(wrapper.get('[role="alert"]').text()).toContain('加载失败');
    expect(wrapper.text()).not.toContain('暂无');
    await wrapper.get('[role="alert"] button').trigger('click');
    await flushPromises();
    expect(wrapper.text()).toContain('未读消息');
  });

  it('消息已读只发送一次，成功后刷新徽标并通知收件页', async () => {
    const pending = Promise.withResolvers<{ unreadCount: number }>();
    vi.mocked(markAllInboxMessagesRead).mockReturnValueOnce(pending.promise);
    const { wrapper, realtime } = setup([inbox, 'notifications.inbox.mark_all_read']);
    await flushPromises();
    const button = wrapper.get('.art-notification-panel__mark-read');
    await button.trigger('click');
    await button.trigger('click');
    expect(markAllInboxMessagesRead).toHaveBeenCalledOnce();
    vi.mocked(listInboxMessages).mockResolvedValue(empty);
    pending.resolve({ unreadCount: 0 });
    await flushPromises();
    expect(realtime.inboxRevision.value).toBe(1);
    expect(realtime.refreshUnreadCount).toHaveBeenCalledOnce();
    expect(wrapper.text()).toContain('暂无消息');
    expect(markAllMyHostAnnouncementsRead).not.toHaveBeenCalled();
  });

  it('公告已读使用独立权限和操作，失败保留内容供重试', async () => {
    vi.mocked(markAllMyHostAnnouncementsRead).mockRejectedValueOnce(new Error('offline')).mockResolvedValue({ unreadCount: 0 });
    const { wrapper, realtime } = setup([announcements, 'notifications.announcements.received.mark_all_read']);
    await flushPromises();
    const mark = wrapper.get('.art-notification-panel__mark-read');
    await mark.trigger('click');
    await flushPromises();
    expect(wrapper.text()).toContain('新公告');
    expect(realtime.announcementRevision.value).toBe(0);
    vi.mocked(listMyHostAnnouncements).mockResolvedValue(empty);
    await mark.trigger('click');
    await flushPromises();
    expect(wrapper.text()).toContain('暂无公告');
    expect(realtime.announcementRevision.value).toBe(1);
    expect(markAllInboxMessagesRead).not.toHaveBeenCalled();
  });

  it('已读回执返回前撤权，清空旧列表并丢弃回执', async () => {
    const pending = Promise.withResolvers<{ unreadCount: number }>();
    vi.mocked(markAllInboxMessagesRead).mockReturnValueOnce(pending.promise);
    const { wrapper, session, realtime } = setup([inbox, 'notifications.inbox.mark_all_read']);
    await flushPromises();
    await wrapper.get('.art-notification-panel__mark-read').trigger('click');
    session.currentUser!.permissions = [];
    expect(vi.mocked(markAllInboxMessagesRead).mock.calls[0]![0]?.aborted).toBe(true);
    pending.resolve({ unreadCount: 0 });
    await flushPromises();
    expect(wrapper.text()).not.toContain('未读消息');
    expect(realtime.inboxRevision.value).toBe(0);
    expect(listInboxMessages).toHaveBeenCalledOnce();
  });
});
