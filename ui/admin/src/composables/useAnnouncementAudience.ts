import { computed, ref, shallowRef, watch, type Ref } from 'vue';
import type { AnnouncementAudienceKind, HostAnnouncementTargetOrganization, HostUser, OrganizationUnit } from '@fullnet/client-contracts';
import { listHostUsers } from '../api/users';
import { listHostTenants } from '../api/tenants';
import { getHostUserOrganizationReference } from '../api/host-user-organization-reference';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { showProblem } from '../feedback/fullNetMessage';
import { buildOrganizationUnitTree, mapOrganizationUnitTreeToSelectOptions } from '../organization/org-unit-tree';
import type { useAnnouncementScope } from './useAnnouncementScope';

interface Audience {
  audienceKind: AnnouncementAudienceKind;
  targetUserIds: string[];
  targetOrganizations: HostAnnouncementTargetOrganization[];
}

/** 受众目录独立授权，关闭编辑或更换受众即取消对应列表和机构树。 */
export function useAnnouncementAudience(
  scope: ReturnType<typeof useAnnouncementScope>, editorOpen: Ref<boolean>, form: Audience
) {
  const session = useSessionStore();
  const { t } = useAdminI18n();
  const canChooseUsers = computed(() => session.can('identity.users.read'));
  const canChooseOrganizations = computed(() => canChooseUsers.value && session.can('tenancy.host_tenants.read'));
  const hostUserOptions = shallowRef<HostUser[]>([]);
  const orgTenants = shallowRef<Array<{ id: string; name: string }>>([]);
  const units = shallowRef<OrganizationUnit[]>([]);
  const editorOrgTenantId = ref('');
  const hostUsersLoading = ref(false);
  const orgTenantsLoading = ref(false);
  const orgUnitsLoading = ref(false);
  const nextUserPage = ref<number>();
  const nextTenantPage = ref<number>();
  const nextUnitPage = ref<number>();
  const orgUnitTreeOptions = computed(() => mapOrganizationUnitTreeToSelectOptions(buildOrganizationUnitTree(units.value)));
  const editorOrgUnitIds = computed({
    get: () => form.targetOrganizations.filter(target => target.tenantId === editorOrgTenantId.value)
      .map(target => target.organizationUnitId),
    set(ids: string[]) {
      const tenantId = editorOrgTenantId.value;
      if (!tenantId || orgUnitsLoading.value || !canChooseOrganizations.value
        || form.audienceKind !== 'organizations' || !editorOpen.value) return;
      // 只接受当前租户已加载的机构或原有选择，其他租户的目标保留在草稿中。
      const allowed = new Set(units.value.map(unit => unit.id));
      for (const target of form.targetOrganizations) {
        if (target.tenantId === tenantId) allowed.add(target.organizationUnitId);
      }
      if (ids.some(id => !allowed.has(id))) return;
      form.targetOrganizations = [
        ...form.targetOrganizations.filter(target => target.tenantId !== tenantId),
        ...ids.map(organizationUnitId => ({ tenantId, organizationUnitId }))
      ];
    }
  });

  watch([editorOpen, () => form.audienceKind], ([open, kind]) => {
    scope.cancel('users');
    scope.cancel('tenants');
    hostUserOptions.value = [];
    orgTenants.value = [];
    nextUserPage.value = nextTenantPage.value = undefined;
    hostUsersLoading.value = orgTenantsLoading.value = false;
    editorOrgTenantId.value = '';
    if (!open) return;
    if (kind !== 'users') form.targetUserIds = [];
    if (kind !== 'organizations') form.targetOrganizations = [];
    if (kind === 'users') void loadUsers();
    if (kind === 'organizations') void loadTenants();
  }, { flush: 'sync' });

  watch(editorOrgTenantId, tenantId => {
    scope.cancel('units');
    orgUnitsLoading.value = false;
    units.value = [];
    nextUnitPage.value = undefined;
    if (tenantId) void loadUnits();
  }, { flush: 'sync' });

  async function loadUsers(page = 1): Promise<void> {
    if (!editorOpen.value || form.audienceKind !== 'users' || hostUsersLoading.value) return;
    const request = scope.begin('users', 'identity.users.read');
    if (!request) return;
    hostUsersLoading.value = true;
    try {
      const result = await listHostUsers(page, 200, request.signal);
      if (!request.current()) return;
      hostUserOptions.value = [...hostUserOptions.value, ...result.items.filter(user => user.isActive)];
      nextUserPage.value = page * result.pageSize < result.total ? page + 1 : undefined;
    } catch (error) {
      if (!request.current()) return;
      nextUserPage.value = page;
      showProblem(error, t('hostAnnouncements.directoryFailed'));
    } finally {
      if (request.current()) hostUsersLoading.value = false;
      request.finish();
    }
  }

  async function loadTenants(page = 1): Promise<void> {
    if (!editorOpen.value || form.audienceKind !== 'organizations' || !canChooseOrganizations.value || orgTenantsLoading.value) return;
    const request = scope.begin('tenants', 'tenancy.host_tenants.read');
    if (!request) return;
    orgTenantsLoading.value = true;
    try {
      const result = await listHostTenants(page, 200, request.signal);
      if (!request.current()) return;
      orgTenants.value = [...orgTenants.value, ...result.items.map(({ id, name }) => ({ id, name }))];
      nextTenantPage.value = page * result.pageSize < result.total ? page + 1 : undefined;
      if (!editorOrgTenantId.value) {
        editorOrgTenantId.value = form.targetOrganizations[0]?.tenantId ?? orgTenants.value[0]?.id ?? '';
      }
    } catch (error) {
      if (!request.current()) return;
      nextTenantPage.value = page;
      showProblem(error, t('hostAnnouncements.directoryFailed'));
    } finally {
      if (request.current()) orgTenantsLoading.value = false;
      request.finish();
    }
  }

  async function loadUnits(page = 1): Promise<void> {
    const tenantId = editorOrgTenantId.value;
    if (!tenantId || !editorOpen.value || form.audienceKind !== 'organizations'
      || !canChooseOrganizations.value || orgUnitsLoading.value) return;
    const request = scope.begin('units', 'identity.users.read');
    if (!request) return;
    orgUnitsLoading.value = true;
    try {
      const result = await getHostUserOrganizationReference(tenantId, request.signal, { unitsPage: page });
      if (!request.current()) return;
      units.value = [...units.value, ...result.units.filter(unit => unit.isActive)];
      nextUnitPage.value = page * 100 < result.unitsTotal ? page + 1 : undefined;
    } catch (error) {
      if (!request.current()) return;
      nextUnitPage.value = page;
      showProblem(error, t('hostAnnouncements.directoryFailed'));
    } finally {
      if (request.current()) orgUnitsLoading.value = false;
      request.finish();
    }
  }

  return {
    canChooseUsers, canChooseOrganizations, editorOrgTenantId, editorOrgUnitIds,
    hostUserOptions, orgTenants, orgUnitTreeOptions, hostUsersLoading, orgTenantsLoading, orgUnitsLoading,
    nextUserPage, nextTenantPage, nextUnitPage, loadUsers, loadTenants, loadUnits
  };
}
