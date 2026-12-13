import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { defineComponent, reactive, ref } from 'vue';
import type { HostUserOrganizationReference, HostAnnouncementTargetOrganization, AnnouncementAudienceKind } from '@fullnet/client-contracts';
import { getHostUserOrganizationReference } from '../api/host-user-organization-reference';
import { listHostTenants } from '../api/tenants';
import { listHostUsers } from '../api/users';
import { useSessionStore } from '../auth/session';
import { useAnnouncementScope } from './useAnnouncementScope';
import { useAnnouncementAudience } from './useAnnouncementAudience';
import { showProblem } from '../feedback/fullNetMessage';

vi.mock('../api/host-user-organization-reference', () => ({ getHostUserOrganizationReference: vi.fn() }));
vi.mock('../api/tenants', () => ({ listHostTenants: vi.fn() }));
vi.mock('../api/users', () => ({ listHostUsers: vi.fn() }));
vi.mock('../feedback/fullNetMessage', () => ({ showProblem: vi.fn() }));
enableAutoUnmount(afterEach);

const id = (n: number) => '01912345-6789-7abc-8def-0123456789a' + n;
const tenant = (n: number) => ({ id: id(n), identifier: 't' + n, name: '租户' + n, domain: 't' + n + '.test',
  isActive: true, version: 1, defaultLocale: 'zh-CN' });
const reference = (n: number, total = 1): HostUserOrganizationReference => ({
  units: [{ id: id(n), parentId: null, code: 'u' + n, name: '机构' + n, displayOrder: 0, isActive: true,
    createdAtUtc: '2026-12-13T00:00:00Z', updatedAtUtc: null, version: 1 }],
  unitsTotal: total, positionsTotal: 0, positions: [], userUnits: [], userPositions: []
});
const tenants = vi.mocked(listHostTenants);
const users = vi.mocked(listHostUsers);
const units = vi.mocked(getHostUserOrganizationReference);

function editor(permissions = ['identity.users.read', 'tenancy.host_tenants.read']) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.state = 'authenticated';
  session.currentUser = {
    id: id(1), username: 'local', displayName: '管理员', tenantId: null, actorScope: 'host', scope: 'host',
    isSuperAdministrator: false, passwordChangeRequired: false, sessionId: id(2), profileVersion: 1, preferredLocale: 'zh-CN',
    permissions: ['notifications.announcements.read', 'notifications.announcements.create', ...permissions]
  };
  const form = reactive({ audienceKind: 'all' as AnnouncementAudienceKind,
    targetOrganizations: [] as HostAnnouncementTargetOrganization[], targetUserIds: [] as string[] });
  const open = ref(false);
  let audience!: ReturnType<typeof useAnnouncementAudience>;
  mount(defineComponent({
    setup() {
      const scope = useAnnouncementScope('notifications.announcements.read', () => { open.value = false; }, async () => {});
      audience = useAnnouncementAudience(scope, open, form);
      return () => null;
    }
  }), { global: { plugins: [pinia] } });
  open.value = true;
  return { form, open, audience, session };
}

describe('公告受众', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    tenants.mockReset().mockResolvedValue({ items: [tenant(3), tenant(4)], page: 1, pageSize: 200, total: 2 });
    users.mockReset();
    units.mockReset().mockResolvedValue(reference(6));
  });

  it('公告编辑权限不隐含用户和租户目录权限', async () => {
    const { form } = editor([]);
    form.audienceKind = 'users';
    form.audienceKind = 'organizations';
    await flushPromises();
    expect(users).not.toHaveBeenCalled();
    expect(tenants).not.toHaveBeenCalled();
    expect(units).not.toHaveBeenCalled();
  });

  it('换租户后旧机构树即使晚到也不能覆盖新树，拒绝混入其他机构', async () => {
    let finish!: (result: HostUserOrganizationReference) => void;
    units.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    const { form, audience } = editor();
    form.audienceKind = 'organizations';
    await flushPromises();
    audience.editorOrgTenantId.value = id(4);
    expect(units.mock.calls[0][1]?.aborted).toBe(true);
    finish(reference(5));
    await flushPromises();
    expect(audience.orgUnitTreeOptions.value.map(item => item.value)).toEqual([id(6)]);
    audience.editorOrgUnitIds.value = [id(5)];
    expect(form.targetOrganizations).toEqual([]);
    audience.editorOrgUnitIds.value = [id(6)];
    expect(form.targetOrganizations).toEqual([{ tenantId: id(4), organizationUnitId: id(6) }]);
  });

  it('按需追加租户和机构，跨租户选择保留，更换受众后清空', async () => {
    tenants.mockResolvedValueOnce({ items: [tenant(3)], page: 1, pageSize: 1, total: 2 })
      .mockResolvedValueOnce({ items: [tenant(4)], page: 2, pageSize: 1, total: 2 });
    units.mockResolvedValueOnce(reference(5, 101)).mockResolvedValueOnce(reference(7, 101));
    const { form, audience } = editor();
    form.audienceKind = 'organizations';
    await flushPromises();
    expect(audience.nextTenantPage.value).toBe(2);
    expect(audience.nextUnitPage.value).toBe(2);
    await audience.loadTenants(2);
    await audience.loadUnits(2);
    expect(units).toHaveBeenLastCalledWith(id(3), expect.any(AbortSignal), { unitsPage: 2 });
    expect(audience.orgUnitTreeOptions.value.map(item => item.value)).toEqual([id(5), id(7)]);
    audience.editorOrgUnitIds.value = [id(7)];
    audience.editorOrgTenantId.value = id(4);
    await flushPromises();
    expect(audience.editorOrgUnitIds.value).toEqual([]);
    audience.editorOrgUnitIds.value = [id(6)];
    expect(form.targetOrganizations).toEqual([
      { tenantId: id(3), organizationUnitId: id(7) }, { tenantId: id(4), organizationUnitId: id(6) }
    ]);
    form.audienceKind = 'all';
    expect(form.targetOrganizations).toEqual([]);
    expect(audience.orgUnitTreeOptions.value).toEqual([]);
  });

  it('关闭编辑后取消用户目录，重开只保留当前页有效用户', async () => {
    const user = { id: id(8), username: 'alice', displayName: 'Alice', accountType: 'standard', isActive: true,
      version: 1, createdAtUtc: '2026-12-13T00:00:00Z', updatedAtUtc: null };
    const first = { items: [{ ...user, isActive: false }], page: 1, pageSize: 1, total: 2 };
    let finish!: () => void;
    users.mockImplementationOnce(() => new Promise(resolve => { finish = () => resolve(first); }))
      .mockResolvedValueOnce(first).mockResolvedValueOnce({ ...first, page: 2, items: [user] });
    const { open, form, audience } = editor();
    form.audienceKind = 'users';
    open.value = false;
    expect(users.mock.calls[0][2]?.aborted).toBe(true);
    open.value = true;
    finish();
    await flushPromises();
    expect(audience.hostUserOptions.value).toEqual([]);
    expect(audience.nextUserPage.value).toBe(2);
    await audience.loadUsers(2);
    expect(audience.hostUserOptions.value).toEqual([user]);
    expect(audience.nextUserPage.value).toBeUndefined();
  });

  it('机构目录加载失败后可单独重试，撤权时清除旧目录', async () => {
    units.mockRejectedValueOnce(new Error('offline'));
    const { form, audience, session } = editor();
    form.audienceKind = 'organizations';
    await flushPromises();
    expect(showProblem).toHaveBeenCalledOnce();
    expect(audience.nextUnitPage.value).toBe(1);
    await audience.loadUnits();
    expect(audience.orgUnitTreeOptions.value).toHaveLength(1);
    session.currentUser = { ...session.currentUser!, permissions: [] };
    expect(audience.orgTenants.value).toEqual([]);
    expect(audience.orgUnitTreeOptions.value).toEqual([]);
  });
});
