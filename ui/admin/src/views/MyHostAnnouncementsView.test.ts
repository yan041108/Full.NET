import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils';
import { ref } from 'vue';
import { createPinia, setActivePinia } from 'pinia';
import { ElDrawer } from 'element-plus';
import type { ReceivedHostAnnouncementDetail } from '@fullnet/client-contracts';
import MyHostAnnouncementsView from './MyHostAnnouncementsView.vue';
import { useSessionStore } from '../auth/session';
import { showProblem, showSuccess } from '../feedback/fullNetMessage';
import {
  getMyHostAnnouncement, getMyHostAnnouncementUnreadCount, listMyHostAnnouncements,
  markAllMyHostAnnouncementsRead, markMyHostAnnouncementRead
} from '../api/my-host-announcements';

enableAutoUnmount(afterEach);
const revision = ref(0);
vi.mock('../notifications/realtime', () => ({ useNotificationsRealtime: () => ({ announcementRevision: revision }) }));
vi.mock('../feedback/fullNetMessage', () => ({ showProblem: vi.fn(), showSuccess: vi.fn() }));
vi.mock('../api/my-host-announcements', () => ({
  getMyHostAnnouncement: vi.fn(), getMyHostAnnouncementUnreadCount: vi.fn(), listMyHostAnnouncements: vi.fn(),
  markAllMyHostAnnouncementsRead: vi.fn(), markMyHostAnnouncementRead: vi.fn()
}));

const row = {
  id: '01912345-6789-7abc-8def-0123456789ab', title: '公告甲', kind: 'announcement', audienceKind: 'all',
  publishedAtUtc: '2026-07-26T01:00:00Z', isRead: false, readAtUtc: null
} as const;
const other = { ...row, id: '01912345-6789-7abc-8def-0123456789ad', title: '公告乙' };
const page = { items: [row, other], page: 1, pageSize: 20, total: 2 };
const detail = { ...row, content: '正文甲', publishedByUserId: null };
const read = { ...detail, isRead: true, readAtUtc: '2026-07-27T01:00:00Z' };
const list = vi.mocked(listMyHostAnnouncements);
const get = vi.mocked(getMyHostAnnouncement);
const mark = vi.mocked(markMyHostAnnouncementRead);
const markAll = vi.mocked(markAllMyHostAnnouncementsRead);
const field = (name: string) => '[data-testid="my-host-announcements-' + name + '"]';

function mountPage(...actions: string[]) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.state = 'authenticated';
  session.currentUser = {
    id: '019bc2b1-2a40-7cc3-8992-a80de51bf296', username: 'admin', displayName: '管理员',
    tenantId: null, actorScope: 'host', scope: 'host', isSuperAdministrator: false,
    passwordChangeRequired: false, permissions: actions.map(key => 'notifications.announcements.received.' + key),
    sessionId: '019bc2b1-2a40-7cc3-8992-a80de51bf297', preferredLocale: 'zh-CN', profileVersion: 1
  };
  return mount(MyHostAnnouncementsView, { global: { plugins: [pinia], directives: { loading: {} } } });
}

describe('我收到的公告', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    list.mockReset().mockResolvedValue(page);
    get.mockReset().mockResolvedValue(detail);
    vi.mocked(getMyHostAnnouncementUnreadCount).mockResolvedValue({ unreadCount: 2 });
    mark.mockReset().mockResolvedValue(read);
    markAll.mockReset().mockResolvedValue({ unreadCount: 0 });
  });

  it('缺少收件读取权限时不请求列表或未读数', async () => {
    const wrapper = mountPage('mark_read', 'mark_all_read');
    await flushPromises();
    expect(list).not.toHaveBeenCalled();
    expect(getMyHostAnnouncementUnreadCount).not.toHaveBeenCalled();
    expect(wrapper.find(field('mark-all-read')).exists()).toBe(false);
  });

  it('只读用户打开详情不生成已读记录', async () => {
    const wrapper = mountPage('read');
    await flushPromises();
    await wrapper.get(field('open-detail')).trigger('click');
    await flushPromises();
    expect(wrapper.text()).toContain('正文甲');
    expect(mark).not.toHaveBeenCalled();
    expect(wrapper.find(field('mark-read')).exists()).toBe(false);
  });

  it.each(['close', 'switch', 'revoke', 'unmount'])('详情返回前失效时不自动标记 %s', async event => {
    let complete!: (value: ReceivedHostAnnouncementDetail) => void;
    get.mockImplementationOnce(() => new Promise(resolve => { complete = resolve; }));
    const wrapper = mountPage('read', 'mark_read');
    await flushPromises();
    await wrapper.get(field('open-detail')).trigger('click');
    const session = useSessionStore();
    if (event === 'close') wrapper.getComponent(ElDrawer).vm.$emit('close');
    if (event === 'switch') session.switching = true;
    if (event === 'revoke') session.currentUser = { ...session.currentUser!, permissions: [] };
    if (event === 'unmount') wrapper.unmount();
    expect(get.mock.calls[0][1]?.aborted).toBe(true);
    complete(detail);
    await flushPromises();
    expect(mark).not.toHaveBeenCalled();
    expect(showProblem).not.toHaveBeenCalled();
    if (event !== 'unmount') expect(wrapper.text()).not.toContain('正文甲');
  });

  it('后打开的公告优先，第一条详情返回时不回写或自动标记', async () => {
    let complete!: (value: ReceivedHostAnnouncementDetail) => void;
    get.mockImplementationOnce(() => new Promise(resolve => { complete = resolve; }))
      .mockResolvedValueOnce({ ...read, ...other, isRead: true, content: '正文乙', readAtUtc: read.readAtUtc });
    const wrapper = mountPage('read', 'mark_read');
    await flushPromises();
    const buttons = wrapper.findAll(field('open-detail'));
    await buttons[0].trigger('click');
    await buttons[1].trigger('click');
    complete(detail);
    await flushPromises();
    expect(wrapper.text()).toContain('正文乙');
    expect(wrapper.text()).not.toContain('正文甲');
    expect(mark).not.toHaveBeenCalled();
  });

  it('返回其他公告时不展示、不标记', async () => {
    get.mockResolvedValueOnce({ ...detail, id: other.id });
    const wrapper = mountPage('read', 'mark_read');
    await flushPromises();
    await wrapper.get(field('open-detail')).trigger('click');
    await flushPromises();
    expect(mark).not.toHaveBeenCalled();
    expect(showProblem).toHaveBeenCalledOnce();
    expect(wrapper.text()).not.toContain('正文甲');
  });

  it('自动标记失败后保留正文并允许手工重试', async () => {
    mark.mockRejectedValueOnce(new Error('offline'));
    const wrapper = mountPage('read', 'mark_read');
    await flushPromises();
    await wrapper.get(field('open-detail')).trigger('click');
    await flushPromises();
    expect(wrapper.text()).toContain('正文甲');
    await wrapper.get(field('detail-mark-read')).trigger('click');
    await flushPromises();
    expect(mark).toHaveBeenCalledTimes(2);
    expect(wrapper.find(field('detail-mark-read')).exists()).toBe(false);
    expect(list).toHaveBeenCalledTimes(2);
  });

  it('已读回执与所选公告不一致时不报告成功', async () => {
    mark.mockResolvedValueOnce({ ...read, id: other.id });
    const wrapper = mountPage('read', 'mark_read');
    await flushPromises();
    await wrapper.get(field('mark-read')).trigger('click');
    await flushPromises();
    expect(showProblem).toHaveBeenCalledOnce();
    expect(showSuccess).not.toHaveBeenCalled();
  });

  it('全部已读不会重复提交，切换会话后旧请求不刷新或提示成功', async () => {
    let complete!: () => void;
    markAll.mockImplementationOnce(() => new Promise(resolve => { complete = () => resolve({ unreadCount: 0 }); }));
    const wrapper = mountPage('read', 'mark_all_read');
    await flushPromises();
    const button = wrapper.get(field('mark-all-read'));
    await Promise.all([button.trigger('click'), button.trigger('click')]);
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, sessionId: other.id };
    expect(markAll.mock.calls[0][0]?.aborted).toBe(true);
    complete();
    await flushPromises();
    expect(markAll).toHaveBeenCalledOnce();
    expect(list).toHaveBeenCalledTimes(2);
    expect(showSuccess).not.toHaveBeenCalled();
  });

  it('实时刷新淘汰旧列表和未读数', async () => {
    let complete!: (result: typeof page) => void;
    list.mockImplementationOnce(() => new Promise(resolve => { complete = resolve; }))
      .mockResolvedValueOnce({ ...page, items: [other], total: 1 });
    const wrapper = mountPage('read');
    await flushPromises();
    revision.value++;
    await flushPromises();
    complete(page);
    await flushPromises();
    expect(list.mock.calls[0][1]?.aborted).toBe(true);
    expect(vi.mocked(getMyHostAnnouncementUnreadCount).mock.calls[0][0]?.aborted).toBe(true);
    expect(wrapper.text()).not.toContain('公告甲');
    expect(wrapper.text()).toContain('公告乙');
  });
});
