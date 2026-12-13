<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import {
  ElButton,
  ElCard,
  ElInput,
  ElPagination,
  ElTable,
  ElTableColumn,
  ElTag
} from 'element-plus';
import { isFullNetProblemDetails, type FullNetProblemDetails } from '@fullnet/client-contracts';
import {
  acceptMyTenantInvitation,
  acceptTenantInvitationByToken,
  listMyTenantInvitations,
  type MyTenantInvitation
} from '../api/my-tenant-invitations';
import TenantLeaveDialog from '../components/TenantLeaveDialog.vue';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';
import ArtSearchBar, { type ArtSearchBarItem } from '../framework/art-design/components/ArtSearchBar.vue';
import ArtTableHeader from '../framework/art-design/components/ArtTableHeader.vue';
import PermissionGate from '../components/PermissionGate.vue';
import TenantRegistrationProgress from '../components/TenantRegistrationProgress.vue';
import {
  useArtClientPagination,
  useArtCrudTableLayout
} from '../framework/art-design/composables/useArtCrudTableLayout';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { invitationOnboardingText } from '../i18n/invitation-onboarding';
import { readRegistrationInvitation, forgetRegistrationInvitation } from '../auth/registration-invitation';

defineOptions({ name: 'TenantContextView' });

interface AppliedFilters {
  keyword: string;
}

const session = useSessionStore();
const router = useRouter();
const { t, locale } = useAdminI18n();
const onboarding = (key: Parameters<typeof invitationOnboardingText>[1]) => invitationOnboardingText(locale.value, key);
const problem = ref<FullNetProblemDetails>();
const pendingTenantId = ref<string | null>();
const myInvitations = ref<MyTenantInvitation[]>([]);
const invitationPage = ref(1);
const invitationTotal = ref(0);
const loadingInvitations = ref(false);
const invitationLoadFailed = ref(false);
const refreshingContext = ref(false);
const acceptingInvitationId = ref<string | null>(null);
const invitationToken = ref('');
const acceptingByToken = ref(false);
const accepting = computed(() => acceptingByToken.value || acceptingInvitationId.value !== null);
const invitationBusy = computed(() => session.switching || refreshingContext.value || accepting.value);
let invitationContext = 0;
let invitationRequest = 0;
const searchForm = ref<Record<string, string | undefined>>({});
const appliedFilters = ref<AppliedFilters>({ keyword: '' });
const canSwitch = computed(() => session.can('tenancy.tenants.switch'));
const canLeaveTenant = computed(() =>
  Boolean(session.currentUser?.tenantId) && session.can('identity.tenant_members.leave_self'));
const leaveOpen = ref(false);

const {
  tableMainRef,
  tableHeight,
  tableSize,
  tableZebra,
  tableBorder,
  tableHeaderBackground,
  tableHeaderCellStyle,
  updateTableHeight,
  watchLoading
} = useArtCrudTableLayout();

const filteredTenants = computed(() => {
  const keyword = appliedFilters.value.keyword.trim().toLowerCase();
  if (!keyword) {
    return session.availableTenants;
  }
  return session.availableTenants.filter(tenant =>
    tenant.name.toLowerCase().includes(keyword)
    || tenant.identifier.toLowerCase().includes(keyword)
    || tenant.domain.toLowerCase().includes(keyword)
  );
});

const { page, pageSize, total, pagedItems: pagedTenants, resetPage } = useArtClientPagination(filteredTenants);

const searchItems = computed<ArtSearchBarItem[]>(() => [
  {
    key: 'keyword',
    label: t('tenant.availableTitle'),
    placeholder: t('tenant.searchPlaceholder')
  }
]);

const loading = computed(() => session.switching);

watchLoading(loading);

// 会话切换时同步作废旧分页和写入回执，避免旧账号的邮箱或凭据出现在新上下文。
watch([() => session.currentUser?.id, () => session.currentUser?.sessionId,
  () => session.currentUser?.tenantId, () => session.switching], ([userId], [previousUserId]) => {
  if (previousUserId && previousUserId !== userId) forgetRegistrationInvitation();
  invitationContext++;
  invitationRequest++;
  myInvitations.value = [];
  invitationPage.value = 1;
  invitationTotal.value = 0;
  invitationToken.value = '';
  invitationLoadFailed.value = false;
  loadingInvitations.value = false;
  acceptingInvitationId.value = null;
  acceptingByToken.value = false;
  refreshingContext.value = false;
  if (!session.switching && session.currentUser) void loadMyInvitations();
}, { flush: 'sync' });
onBeforeUnmount(() => { invitationContext++; invitationRequest++; });

async function loadMyInvitations(): Promise<void> {
  if (session.switching || !session.currentUser) return;
  const request = ++invitationRequest;
  loadingInvitations.value = true;
  invitationLoadFailed.value = false;
  try {
    const result = await listMyTenantInvitations(invitationPage.value, 20);
    if (request !== invitationRequest) return;
    const lastPage = Math.max(1, Math.ceil(result.total / 20));
    if (result.items.length === 0 && invitationPage.value > lastPage) {
      invitationPage.value = lastPage;
      return loadMyInvitations();
    }
    myInvitations.value = result.items;
    invitationTotal.value = result.total;
  } catch {
    if (request !== invitationRequest) return;
    myInvitations.value = [];
    invitationTotal.value = 0;
    invitationLoadFailed.value = true;
  } finally {
    if (request === invitationRequest) loadingInvitations.value = false;
  }
}

async function refreshInvitationContext(): Promise<void> {
  if (invitationBusy.value || loadingInvitations.value) return;
  const context = invitationContext;
  refreshingContext.value = true;
  try {
    await session.reloadContext();
    if (context === invitationContext) await loadMyInvitations();
  } catch {
    if (context === invitationContext) invitationLoadFailed.value = true;
  } finally {
    if (context === invitationContext) refreshingContext.value = false;
  }
}

async function acceptInvitation(invitation?: MyTenantInvitation): Promise<void> {
  if (!session.currentUser || invitationBusy.value || loadingInvitations.value) return;
  if (invitation && !myInvitations.value.includes(invitation)) return;
  const token = invitationToken.value.trim();
  if (!invitation && token.length < 16) {
    showWarning(t('tenant.invitationTokenPlaceholder'));
    return;
  }

  const context = invitationContext;
  if (invitation) acceptingInvitationId.value = invitation.id;
  else acceptingByToken.value = true;
  try {
    const result = invitation ? await acceptMyTenantInvitation(invitation.id) : await acceptTenantInvitationByToken(token);
    if (context !== invitationContext) return;
    const saved = readRegistrationInvitation();
    const consumedSaved = invitation ? saved?.invitationId === invitation.id : saved?.invitationToken === token;
    if (consumedSaved) forgetRegistrationInvitation();
    if (!invitation || (consumedSaved && saved?.invitationToken === token)) invitationToken.value = '';
    if (result.status === 'Active') showSuccess(t('tenant.acceptInvitationSuccess'));
    else showWarning(onboarding('processing'));
  } catch (error: unknown) {
    if (context === invitationContext) showProblem(error, t('tenant.acceptInvitationFailed'));
    return;
  } finally {
    if (context === invitationContext) {
      acceptingInvitationId.value = null;
      acceptingByToken.value = false;
    }
  }
  // 已经收到接受回执，后续读取失败时仅重试刷新，不能提示用户再次提交。
  await refreshInvitationContext();
}

async function finishLeavingTenant(): Promise<void> {
  showSuccess(t('tenant.leaveSuccess'));
  try { await session.switchTenant(null); leaveOpen.value = false; }
  catch (error: unknown) { showProblem(error, t('shell.contextSwitchFailed')); }
}
function formatMemberRole(role: string): string {
  if (role === 'Owner') {
    return t('tenantMembers.roleOwner');
  }
  if (role === 'Admin') {
    return t('tenantMembers.roleAdmin');
  }
  return t('tenantMembers.roleMember');
}

function formatDateTime(value: string): string {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : date.toLocaleString();
}

onMounted(() => {
  invitationToken.value = readRegistrationInvitation()?.invitationToken ?? '';
  void nextTick(updateTableHeight);
  void loadMyInvitations();
});

/** 让客户端分页序号与当前页保持一致，避免切页后索引重新从 1 开始。 */
function rowIndex(index: number): number {
  return (page.value - 1) * pageSize.value + index + 1;
}

/** 搜索只过滤当前会话可见的租户快照，不额外请求服务端，保证上下文切换入口可预测。 */
function handleSearch(params: Record<string, string | undefined>): void {
  appliedFilters.value = { keyword: params.keyword ?? '' };
  resetPage();
}

/** 重置时一并回到第一页，避免沿用旧页码导致列表看起来像空结果。 */
function resetSearch(): void {
  appliedFilters.value = { keyword: '' };
  resetPage();
}

/** 切换入口统一复用 Store 的上下文切换能力，并按目标上下文决定跳转到首页还是留在上下文页。 */
async function selectContext(tenantId: string | null): Promise<void> {
  if (invitationBusy.value || !canSwitch.value) {
    return;
  }

  pendingTenantId.value = tenantId;
  problem.value = undefined;
  try {
    await session.switchTenant(tenantId);
    if (tenantId) {
      showSuccess(t('tenant.enterSuccess'));
      await router.push('/');
    } else {
      showSuccess(t('tenant.returnHostSuccess'));
      await router.push('/tenant-context');
    }
  } catch (error: unknown) {
    problem.value = toProblem(error);
  } finally {
    pendingTenantId.value = undefined;
  }
}

/** 统一把未知切换异常折叠为稳定错误码，避免模板层区分多套失败分支。 */
function toProblem(error: unknown): FullNetProblemDetails {
  return isFullNetProblemDetails(error)
    ? error
    : {
        status: 500,
        code: 'client.context_switch_failed',
        title: t('shell.contextSwitchFailed')
      };
}
</script>

<template>
  <section class="tenant-context-view art-page-stack art-full-height" :aria-busy="session.switching">
    <div class="tenant-context-view__toolbar">
      <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t('tenant.title') }}</h1>
      <span class="art-page-badge">{{ t('tenant.sessionBound') }}</span>
    </div>

    <section class="art-context-banner" :aria-label="t('tenant.currentAria')">
      <div class="art-context-banner__label">
        <i aria-hidden="true" />
        <span>{{ t('tenant.currentLabel') }}</span>
      </div>
      <strong translate="no">{{ session.currentContextName }}</strong>
      <code translate="no">{{ session.currentUser?.scope }}</code>
      <el-button
        v-if="canSwitch && session.currentUser?.tenantId"
        :loading="session.switching && pendingTenantId === null"
        :disabled="invitationBusy"
        data-testid="return-host"
        @click="selectContext(null)"
      >
        {{ t('tenant.returnHost') }}
      </el-button>
      <PermissionGate code="identity.tenant_members.leave_self">
        <el-button
          v-if="canLeaveTenant"
          type="danger"
          plain
          :disabled="invitationBusy"
          data-testid="leave-current-tenant"
          @click="leaveOpen = true"
        >
          {{ t('tenant.leaveAction') }}
        </el-button>
      </PermissionGate>
    </section>

    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
      <code v-if="problem.traceId" translate="no">{{ problem.traceId }}</code>
    </div>

    <TenantLeaveDialog :open="leaveOpen" @update:open="leaveOpen = $event" @left="finishLeavingTenant" />

    <TenantRegistrationProgress />

    <el-card
      v-loading="loadingInvitations"
      class="art-form-card tenant-context-view__invitations"
      shadow="never"
      data-testid="my-tenant-invitations"
    >
      <template #header>
        <h2 class="tenant-context-view__section-title">{{ t('tenant.myInvitationsTitle') }}</h2>
        <p class="tenant-context-view__section-subtitle">{{ t('tenant.myInvitationsSubtitle') }}</p>
      </template>

      <p v-if="invitationLoadFailed" class="art-inline-alert" role="alert">{{ onboarding('loadFailed') }}</p>
      <p v-else-if="!loadingInvitations && myInvitations.length === 0" class="tenant-context-view__hint">
        {{ t('tenant.myInvitationsEmpty') }}
        {{ onboarding('tokenHint') }}
      </p>

      <el-table
        v-else-if="myInvitations.length"
        :data="myInvitations"
        style="width: 100%; margin-bottom: 16px;"
      >
        <el-table-column :label="t('tenant.name')" prop="tenantName" min-width="160" />
        <el-table-column :label="t('tenantMembers.fieldEmail')" prop="targetEmail" min-width="180" />
        <el-table-column :label="t('tenantMembers.fieldRole')" min-width="100">
          <template #default="{ row }">{{ formatMemberRole(row.memberRole) }}</template>
        </el-table-column>
        <el-table-column :label="t('tenant.invitationExpires')" min-width="160">
          <template #default="{ row }">{{ formatDateTime(row.expiresAtUtc) }}</template>
        </el-table-column>
        <el-table-column width="140">
          <template #default="{ row }">
            <el-button
              type="primary"
              link
              :loading="acceptingInvitationId === row.id"
              :disabled="invitationBusy || loadingInvitations"
              data-testid="accept-tenant-invitation"
              @click="acceptInvitation(row as MyTenantInvitation)"
            >
              {{ row.status === 'Accepted' ? onboarding('retry') : t('tenant.acceptInvitation') }}
            </el-button>
          </template>
        </el-table-column>
      </el-table>
      <el-pagination v-model:current-page="invitationPage" :page-size="20" :total="invitationTotal"
        :disabled="invitationBusy || loadingInvitations" layout="prev, pager, next, total" @current-change="loadMyInvitations" />
      <el-button :loading="loadingInvitations || refreshingContext" :disabled="invitationBusy" data-testid="refresh-my-invitations" @click="refreshInvitationContext">{{ onboarding('refresh') }}</el-button>


      <div class="tenant-context-view__token-row">
        <span>{{ t('tenant.invitationTokenTitle') }}</span>
        <el-input
          v-model="invitationToken"
          :disabled="invitationBusy"
          :aria-label="t('tenant.invitationTokenTitle')"
          :placeholder="t('tenant.invitationTokenPlaceholder')"
          maxlength="256"
          show-password
        />
        <el-button
          type="primary"
          plain
          :loading="acceptingByToken"
          :disabled="invitationBusy || loadingInvitations"
          data-testid="accept-tenant-invitation-token"
          @click="acceptInvitation()"
        >
          {{ t('tenant.invitationTokenSubmit') }}
        </el-button>
      </div>
    </el-card>

    <ArtSearchBar
      v-model="searchForm"
      :items="searchItems"
      :default-visible-count="1"
      :show-expand="false"
      :search-label="t('tenant.query')"
      :reset-label="t('tenant.reset')"
      @search="handleSearch"
      @reset="resetSearch"
    />

    <el-card class="art-table-card" shadow="never" aria-labelledby="tenant-directory-title">
      <div ref="tableMainRef" class="art-crud-table-main">
        <ArtTableHeader
          v-model:table-size="tableSize"
          v-model:zebra="tableZebra"
          v-model:border="tableBorder"
          v-model:header-background="tableHeaderBackground"
          :loading="session.switching"
          full-class="art-crud-table-main"
          layout="size,fullscreen,settings"
        />

        <div class="art-table" :class="{ 'is-empty': pagedTenants.length === 0 }">
          <el-table
            :data="pagedTenants"
            :height="tableHeight"
            :size="tableSize"
            :stripe="tableZebra"
            :border="tableBorder"
            :header-cell-style="tableHeaderCellStyle"
            class="art-crud-data-table"
            :class="{ 'art-table--header-bg': tableHeaderBackground }"
          >
            <el-table-column :label="t('users.columnIndex')" width="72" align="center">
              <template #default="{ $index }">{{ rowIndex($index) }}</template>
            </el-table-column>

            <el-table-column :label="t('tenant.name')" min-width="180">
              <template #default="{ row }">
                <div>
                  <div translate="no">{{ row.name }}</div>
                  <code translate="no">{{ row.identifier }}</code>
                </div>
              </template>
            </el-table-column>

            <el-table-column :label="t('tenant.domain')" min-width="160" prop="domain" />

            <el-table-column :label="t('users.status')" width="120" align="center">
              <template #default="{ row }">
                <el-tag :type="session.currentUser?.tenantId === row.id ? 'success' : 'info'">
                  {{ session.currentUser?.tenantId === row.id ? t('tenant.current') : t('tenant.available') }}
                </el-tag>
              </template>
            </el-table-column>

            <el-table-column :label="t('users.columnActions')" width="120" fixed="right" align="center">
              <template #default="{ row }">
                <el-button
                  v-if="canSwitch && session.currentUser?.tenantId !== row.id"
                  class="art-contrast-primary"
                  :data-tenant-id="row.id"
                  :loading="session.switching && pendingTenantId === row.id"
                  :disabled="invitationBusy"
                  type="primary"
                  size="small"
                  @click="selectContext(row.id)"
                >
                  {{ t('tenant.enter') }}
                </el-button>
              </template>
            </el-table-column>

            <template #empty>{{ t('tenant.directoryEmpty') }}</template>
          </el-table>

          <div class="art-table__pagination center custom-pagination">
            <el-pagination
              v-model:current-page="page"
              v-model:page-size="pageSize"
              :total="total"
              background
              layout="total, sizes, prev, pager, next, jumper"
              :page-sizes="[10, 20, 50, 100]"
            />
          </div>
        </div>
      </div>
    </el-card>
  </section>
</template>

<style scoped>
.tenant-context-view {
  overflow-x: hidden;
  overflow-y: auto;
}

.tenant-context-view__invitations {
  flex: 0 0 auto;
}

.tenant-context-view .art-context-banner {
  flex-shrink: 0;
}

.tenant-context-view__toolbar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  margin-bottom: 4px;
}

.tenant-context-view :deep(.art-table-card) {
  flex: 1;
  display: flex;
  flex-direction: column;
  min-height: 340px;
}

.tenant-context-view :deep(.art-table-card .el-card__body) {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-height: 0;
}

.tenant-context-view__section-title {
  margin: 0;
  font-size: 16px;
}

.tenant-context-view__section-subtitle,
.tenant-context-view__hint {
  margin: 8px 0 0;
  color: var(--art-gray-600);
  font-size: 13px;
}

.tenant-context-view__token-row {
  display: grid;
  grid-template-columns: auto 1fr auto;
  gap: 12px;
  align-items: center;
}

@media (max-width: 768px) {
  .tenant-context-view .art-context-banner {
    grid-template-columns: minmax(0, 1fr);
  }
  .tenant-context-view .art-context-banner strong,
  .tenant-context-view .art-context-banner code {
    overflow-wrap: anywhere;
  }
  .tenant-context-view__token-row {
    grid-template-columns: 1fr;
  }
}
</style>
