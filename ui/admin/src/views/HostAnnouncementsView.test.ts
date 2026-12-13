import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { DOMWrapper, enableAutoUnmount, flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { ref } from 'vue';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';
import { ElMessageBox, type MessageBoxData } from 'element-plus';
import type { HostAnnouncement } from '@fullnet/client-contracts';
import HostAnnouncementsView from './HostAnnouncementsView.vue';
import { useSessionStore } from '../auth/session';
import {
  changeHostAnnouncementArchiveState,
  createHostAnnouncement,
  getHostAnnouncementReadStats,
  listHostAnnouncementReadReceipts,
  listHostAnnouncements,
  publishHostAnnouncement,
  retractHostAnnouncement,
  updateHostAnnouncement
} from '../api/host-announcements';

vi.mock('../api/host-announcements', () => ({
  changeHostAnnouncementArchiveState: vi.fn(),
  createHostAnnouncement: vi.fn(),
  getHostAnnouncementReadStats: vi.fn(),
  listHostAnnouncementReadReceipts: vi.fn(),
  listHostAnnouncements: vi.fn(),
  publishHostAnnouncement: vi.fn(),
  retractHostAnnouncement: vi.fn(),
  updateHostAnnouncement: vi.fn()
}));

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

vi.mock('../api/tenants', () => ({
  listHostTenants: vi.fn().mockResolvedValue({
    items: [
      {
        id: '01912345-6789-7abc-8def-0123456789ae',
        identifier: 'dev',
        name: 'Development',
        domain: 'dev.local',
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

vi.mock('../api/host-user-organization-reference', () => ({
  getHostUserOrganizationReference: vi.fn().mockResolvedValue({
    units: [
      {
        id: '01912345-6789-7abc-8def-0123456789af',
        code: 'root',
        name: 'Root',
        parentId: null,
        displayOrder: 10,
        isActive: true,
        createdAtUtc: '2026-07-26T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      }
    ],
    positions: [],
    userUnits: [],
    userPositions: []
  })
}));

enableAutoUnmount(afterEach);
const revision = ref(0);
vi.mock('../feedback/fullNetMessage', () => ({ showProblem: vi.fn(), showSuccess: vi.fn(), showWarning: vi.fn() }));
vi.mock('../notifications/realtime', () => ({
  useNotificationsRealtime: () => ({
    announcementRevision: revision
  })
}));

const listMock = vi.mocked(listHostAnnouncements);

const draftAnnouncement: HostAnnouncement = {
  id: '01912345-6789-7abc-8def-0123456789ab',
  title: 'draft-title',
  content: 'draft-content',
  kind: 'announcement' as const,
  audienceKind: 'all' as const,
  status: 'draft' as const,
  publishedAtUtc: null,
  publishedByUserId: null,
  retractedAtUtc: null,
  retractedByUserId: null,
  archivedAtUtc: null,
  targetUserIds: [],
  targetOrganizations: [],
  createdAtUtc: '2026-07-26T00:00:00Z',
  updatedAtUtc: '2026-07-26T00:00:00Z',
  version: 1
};

const publishedAnnouncement: HostAnnouncement = {
  ...draftAnnouncement,
  status: 'published' as const,
  publishedAtUtc: '2026-07-26T01:00:00Z',
  publishedByUserId: '01912345-6789-7abc-8def-0123456789ac',
  version: 2
};

function mountWithPermissions(permissions: string[], items = [draftAnnouncement]) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.state = 'authenticated';
  session.currentUser = {
    id: '019bc2b1-2a40-7cc3-8992-a80de51bf296',
    username: 'admin',
    displayName: '\u7ba1\u7406\u5458',
    tenantId: null,
    actorScope: 'host',
    scope: 'host',
    isSuperAdministrator: false,
    passwordChangeRequired: false,
    permissions,
    sessionId: '019bc2b1-2a40-7cc3-8992-a80de51bf297',
    preferredLocale: 'zh-CN',
    profileVersion: 1
  };
  listMock.mockResolvedValue({
    items,
    page: 1,
    pageSize: 20,
    total: items.length
  });
  return mount(HostAnnouncementsView, { global: { plugins: [pinia], directives: { loading: {} } } });
}

describe('Vue Host \u516c\u544a\u7ba1\u7406\u9875', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    vi.clearAllMocks();
    listMock.mockReset();
  });

  it('\u4ec5\u6709 read \u65f6\u4e0d\u663e\u793a\u521b\u5efa\u8868\u5355\u4e0e\u884c\u5185\u64cd\u4f5c', async () => {
    const wrapper = mountWithPermissions(['notifications.announcements.read']);
    await flushPromises();

    expect(wrapper.find('[data-testid="host-announcements-action-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-announcements-edit"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-announcements-publish"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-announcements-retract"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-announcements-archive"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-announcements-restore"]').exists()).toBe(false);
  });

  it('create-only \u53ea\u663e\u793a\u521b\u5efa\u8868\u5355', async () => {
    const wrapper = mountWithPermissions([
      'notifications.announcements.read',
      'notifications.announcements.create'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="host-announcements-action-create"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="host-announcements-edit"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-announcements-publish"]').exists()).toBe(false);
  });

  it('update-only \u53ea\u663e\u793a\u7f16\u8f91\u6309\u94ae', async () => {
    const wrapper = mountWithPermissions([
      'notifications.announcements.read',
      'notifications.announcements.update'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="host-announcements-action-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-announcements-edit"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="host-announcements-publish"]').exists()).toBe(false);
  });

  it('publish-only \u53ea\u663e\u793a\u53d1\u5e03\u6309\u94ae', async () => {
    const wrapper = mountWithPermissions([
      'notifications.announcements.read',
      'notifications.announcements.publish'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="host-announcements-action-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-announcements-edit"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-announcements-publish"]').exists()).toBe(true);
  });

  it('retract-only \u53ea\u663e\u793a\u64a4\u56de\u6309\u94ae', async () => {
    const wrapper = mountWithPermissions(
      ['notifications.announcements.read', 'notifications.announcements.retract'],
      [publishedAnnouncement]
    );
    await flushPromises();

    expect(wrapper.find('[data-testid="host-announcements-action-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-announcements-edit"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-announcements-publish"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-announcements-retract"]').exists()).toBe(true);
  });

  it('归档与恢复要求确认，归档草稿不提供编辑和发布入口', async () => {
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockResolvedValue('confirm' as MessageBoxData);
    const archived = { ...draftAnnouncement, archivedAtUtc: '2026-07-27T00:00:00Z', version: 2 };
    const change = vi.mocked(changeHostAnnouncementArchiveState);
    change.mockResolvedValueOnce(archived).mockResolvedValueOnce({ ...draftAnnouncement, version: 3 });
    const wrapper = mountWithPermissions([
      'notifications.announcements.read', 'notifications.announcements.archive', 'notifications.announcements.restore',
      'notifications.announcements.update', 'notifications.announcements.publish'
    ]);
    try {
      await flushPromises();
      listMock.mockResolvedValueOnce({ items: [], page: 1, pageSize: 20, total: 0 });
      await wrapper.get('[data-testid="host-announcements-archive"]').trigger('click');
      await flushPromises();
      expect(change).toHaveBeenNthCalledWith(1, draftAnnouncement.id, 1, true, expect.any(AbortSignal));
      expect(wrapper.find('[data-testid="host-announcements-archive"]').exists()).toBe(false);

      listMock.mockResolvedValueOnce({ items: [archived], page: 1, pageSize: 20, total: 1 });
      await wrapper.get('[data-testid="host-announcements-toggle-archive"]').trigger('click');
      await flushPromises();
      expect(listMock).toHaveBeenLastCalledWith(expect.objectContaining({ archived: true }), expect.any(AbortSignal));
      expect(wrapper.find('[data-testid="host-announcements-edit"]').exists()).toBe(false);
      expect(wrapper.find('[data-testid="host-announcements-publish"]').exists()).toBe(false);
      listMock.mockResolvedValueOnce({ items: [], page: 1, pageSize: 20, total: 0 });
      await wrapper.get('[data-testid="host-announcements-restore"]').trigger('click');
      await flushPromises();
      expect(change).toHaveBeenNthCalledWith(2, draftAnnouncement.id, 2, false, expect.any(AbortSignal));
      expect(confirm).toHaveBeenCalledTimes(2);
      expect(wrapper.find('[data-testid="host-announcements-restore"]').exists()).toBe(false);
    } finally {
      confirm.mockRestore();
      wrapper.unmount();
    }
  });

  it('users \u53d7\u4f17\u5217\u8868\u663e\u793a\u6458\u8981', async () => {
    const usersAnnouncement = {
      ...draftAnnouncement,
      audienceKind: 'users' as const,
      targetUserIds: ['01912345-6789-7abc-8def-0123456789ad']
    };
    const wrapper = mountWithPermissions(['notifications.announcements.read'], [usersAnnouncement]);
    await flushPromises();

    expect(wrapper.text()).toContain('1 \u4f4d\u7528\u6237');
  });

  const field = (name: string) => '[data-testid="host-announcements-' + name + '"]';
  const dialogField = (name: string) => new DOMWrapper(document.body).get(field(name));
  const permissions = (...actions: string[]) => actions.map(action => 'notifications.announcements.' + action);

  it('租户上下文不能接入宿主列表，恢复后只重新加载一次', async () => {
    const wrapper = mountWithPermissions(permissions('read', 'create'));
    const session = useSessionStore();
    const host = session.currentUser!;
    session.currentUser = { ...host, tenantId: draftAnnouncement.id, scope: 'tenant:' + draftAnnouncement.id.replaceAll('-', '') };
    await flushPromises();
    expect(listMock.mock.calls[0][1]?.aborted).toBe(true);
    expect(wrapper.find(field('action-create')).exists()).toBe(false);
    expect(wrapper.text()).not.toContain(draftAnnouncement.title);
    session.currentUser = host;
    await flushPromises();
    expect(listMock).toHaveBeenCalledTimes(2);
    expect(wrapper.text()).toContain(draftAnnouncement.title);
  });

  it.each(['publish', 'retract', 'archive', 'restore'])('确认期间切换会话不得继续 %s', async action => {
    let confirm!: () => void;
    const dialog = vi.spyOn(ElMessageBox, 'confirm').mockImplementationOnce(() => new Promise(resolve => {
      confirm = () => resolve('confirm' as MessageBoxData);
    }));
    const item = action === 'retract' ? publishedAnnouncement : action === 'restore'
      ? { ...draftAnnouncement, archivedAtUtc: '2026-07-27T00:00:00Z' } : draftAnnouncement;
    const wrapper = mountWithPermissions(permissions('read', action), [item]);
    await flushPromises();
    const button = wrapper.get(field(action));
    await Promise.all([button.trigger('click'), button.trigger('click')]);
    expect(dialog).toHaveBeenCalledOnce();
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, sessionId: draftAnnouncement.id };
    confirm();
    await flushPromises();
    expect(publishHostAnnouncement).not.toHaveBeenCalled();
    expect(retractHostAnnouncement).not.toHaveBeenCalled();
    expect(changeHostAnnouncementArchiveState).not.toHaveBeenCalled();
    expect(showSuccess).not.toHaveBeenCalled();
  });

  it('发布回执指向其他公告时只提示核对并刷新', async () => {
    vi.spyOn(ElMessageBox, 'confirm').mockResolvedValueOnce('confirm' as MessageBoxData);
    vi.mocked(publishHostAnnouncement).mockResolvedValueOnce({ ...publishedAnnouncement, id: '01912345-6789-7abc-8def-0123456789ad' });
    const wrapper = mountWithPermissions(permissions('read', 'publish'));
    await flushPromises();
    await wrapper.get(field('publish')).trigger('click');
    await flushPromises();
    expect(publishHostAnnouncement).toHaveBeenCalledWith(draftAnnouncement.id, 1, expect.any(AbortSignal));
    expect(showWarning).toHaveBeenCalledOnce();
    expect(showSuccess).not.toHaveBeenCalled();
    expect(listMock).toHaveBeenCalledTimes(2);
  });

  it('编辑过程中列表版本变化时保留内容并阻止旧稿提交', async () => {
    const wrapper = mountWithPermissions(permissions('read', 'update'));
    await flushPromises();
    await wrapper.get(field('edit')).trigger('click');
    await flushPromises();
    await dialogField('title').setValue('保留修改');
    listMock.mockResolvedValueOnce({ items: [publishedAnnouncement], page: 1, pageSize: 20, total: 1 });
    revision.value++;
    await flushPromises();
    expect((dialogField('title').element as HTMLInputElement).value).toBe('保留修改');
    expect(dialogField('editor-submit').attributes('disabled')).toBeDefined();
    expect(updateHostAnnouncement).not.toHaveBeenCalled();
  });

  it('提交期间撤销权限不回填、不显示旧成功回执', async () => {
    let finish!: (row: HostAnnouncement) => void;
    const update = vi.mocked(updateHostAnnouncement);
    update.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    const wrapper = mountWithPermissions(permissions('read', 'update'));
    await flushPromises();
    await wrapper.get(field('edit')).trigger('click');
    await flushPromises();
    await dialogField('editor-submit').trigger('click');
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, permissions: permissions('read') };
    expect(update.mock.calls[0][2]?.aborted).toBe(true);
    finish({ ...draftAnnouncement, version: 2 });
    await flushPromises();
    expect(showSuccess).not.toHaveBeenCalled();
    expect(showProblem).not.toHaveBeenCalled();
    expect(listMock).toHaveBeenCalledTimes(2);
  });

  it('阅读统计撤权后同时取消汇总和回执列表', async () => {
    const stats = vi.mocked(getHostAnnouncementReadStats);
    const receipts = vi.mocked(listHostAnnouncementReadReceipts);
    let finish!: () => void;
    stats.mockImplementationOnce(() => new Promise(resolve => {
      finish = () => resolve({ readCount: 1, unreadCount: 0, eligibleRecipientCount: 1 });
    }));
    receipts.mockResolvedValueOnce({ items: [{ userId: draftAnnouncement.id, username: 'local',
      displayName: '旧回执', readAtUtc: '2026-07-27T01:00:00Z' }], page: 1, pageSize: 20, total: 1 });
    const wrapper = mountWithPermissions(permissions('read', 'read_stats'), [publishedAnnouncement]);
    await flushPromises();
    await wrapper.get(field('read-stats')).trigger('click');
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, permissions: permissions('read') };
    expect(stats.mock.calls[0][1]?.aborted).toBe(true);
    expect(receipts.mock.calls[0][3]?.aborted).toBe(true);
    finish();
    await flushPromises();
    expect(wrapper.text()).not.toContain('旧回执');
  });
});
