<script setup lang="ts">
import { computed, nextTick, ref, watch } from 'vue';
import { ElAlert, ElButton, ElDescriptions, ElDescriptionsItem, ElInput, ElOption, ElPagination, ElRadio, ElRadioGroup, ElSelect, ElTable, ElTableColumn } from 'element-plus';
import type { CreateTenantSubscriptionBody, HostTenant, HostTenantPackage, TenantSubscription } from '@fullnet/client-contracts';
import { isFullNetProblemDetails, isGuid } from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { useAuthorizedViewScope } from '../composables/useAuthorizedViewScope';
import { subscriptionBillingText } from '../i18n/subscription-billing';
import { cancelTenantSubscription, createTenantSubscription, getTenantSubscription, listTenantSubscriptions } from '../api/tenant-subscriptions';
import ArtFormDialog from '../framework/art-design/components/ArtFormDialog.vue';
import PaidSubscriptionPurchase from './PaidSubscriptionPurchase.vue';
import SubscriptionInvoiceDetails from './SubscriptionInvoiceDetails.vue';
import SubscriptionCheckoutAction from './SubscriptionCheckoutAction.vue';

const props = defineProps<{ open: boolean; tenant: HostTenant | null; packages: HostTenantPackage[] }>();
const emit = defineEmits<{ 'update:open': [value: boolean]; changed: [] }>();
const session = useSessionStore(); const { locale, t } = useAdminI18n();
const text = (key: Parameters<typeof subscriptionBillingText>[1]) => subscriptionBillingText(locale.value, key);
const canRead = computed(() => session.state === 'authenticated' && session.currentUser?.tenantId === null
  && session.currentUser.actorScope === 'host' && session.can('tenancy.tenant_subscriptions.read'));
const canCreate = computed(() => canRead.value && session.can('tenancy.tenant_subscriptions.create'));
const canCancel = computed(() => canRead.value && session.can('tenancy.tenant_subscriptions.cancel'));
const canPurchase = computed(() => canRead.value && session.can('tenancy.tenant_subscriptions.purchase'));
const canCheckout = computed(() => canRead.value && session.can('tenancy.tenant_subscriptions.checkout'));
const canOperate = computed(() => canCreate.value || canCancel.value || canPurchase.value || canCheckout.value);
const rows = ref<TenantSubscription[]>([]); const page = ref(1); const total = ref(0); const loading = ref(false); const status = ref('');
const statuses = ['Trial', 'Active', 'PastDue', 'Cancelled', 'Expired'];
const hasRead = ref(false); const uncertain = ref(false); const failure = ref(''); const packageId = ref('');
const activePackages = computed(() => props.packages.filter(item => item.isActive));
const hasActive = computed(() => rows.value.some(row => ['Trial', 'Active', 'PastDue'].includes(row.status)));
const receipt = ref<{ action: 'trial' | 'cancel'; target: string; state: 'confirmed' | 'unknown' | 'rejected' }>();
type Confirmation = { tenantId: string; tenantName: string } & ({ action: 'trial'; packageName: string; body: Readonly<CreateTenantSubscriptionBody> }
  | { action: 'cancel'; id: string; version: number });
const confirmation = ref<Confirmation>();
const detailId = ref<string>(); const detail = ref<TenantSubscription>(); const detailFailure = ref('');
const detailLoading = ref(false);
const detailRefreshButton = ref<InstanceType<typeof ElButton>>();
const lookupId = ref(''); const lookupTarget = computed(() => lookupId.value.trim().toLowerCase());
const paidOpen = ref(false); const checkoutOpen = ref(false);
const background = computed(() => !!confirmation.value || !!detailId.value || paidOpen.value || checkoutOpen.value);
const sameId = (a: string, b: string) => a.toLowerCase() === b.toLowerCase();
const formatDate = (value: string) => Number.isFinite(Date.parse(value))
  ? new Intl.DateTimeFormat(locale.value, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value)) : '—';
const statusLabel = (status: string) => ['Trial', 'Active', 'PastDue', 'Cancelled', 'Expired'].includes(status)
  ? text(('status' + status) as 'statusTrial' | 'statusActive' | 'statusPastDue' | 'statusCancelled' | 'statusExpired') : status;
const scope = useAuthorizedViewScope(session, () => {
  rows.value = []; total.value = 0; page.value = 1; loading.value = false; hasRead.value = false;
  status.value = '';
  uncertain.value = false; failure.value = ''; packageId.value = ''; confirmation.value = undefined; receipt.value = undefined;
  paidOpen.value = false; checkoutOpen.value = false;
  detailId.value = undefined; detail.value = undefined; detailFailure.value = ''; detailLoading.value = false;
  lookupId.value = '';
}, () => { if (props.open) void load(); });
let pending: ReturnType<typeof scope.begin>;
let detailPending: ReturnType<typeof scope.begin>;
watch([() => props.open, () => props.tenant?.id], () => {
  scope.invalidate(); if (props.open) void load();
}, { flush: 'sync' });
async function load() {
  if (!props.open || !props.tenant || !canRead.value) return;
  pending?.cancel(); confirmation.value = undefined;
  const operation = scope.begin('tenancy.tenant_subscriptions.read'); if (!operation) return;
  const target = props.tenant.id; const requestedPage = page.value; const requestedStatus = status.value;
  pending = operation; loading.value = true; hasRead.value = false; failure.value = '';
  try {
    const value = await (requestedStatus ? listTenantSubscriptions(target, requestedPage, 20, operation.signal, requestedStatus)
      : listTenantSubscriptions(target, requestedPage, 20, operation.signal));
    if (!operation.current() || !props.open || !props.tenant || !sameId(props.tenant.id, target)) return;
    if (value.page !== requestedPage || value.pageSize !== 20 || value.items.some(row => !sameId(row.tenantId, target) || (requestedStatus && row.status !== requestedStatus))) {
      failure.value = text('responseMismatch'); rows.value = []; total.value = 0; return;
    }
    rows.value = value.items; total.value = value.total; hasRead.value = true; uncertain.value = false;
  } catch {
    if (operation.current()) failure.value = text('historyFailed');
  }
  finally { operation.finish(); if (pending === operation) { pending = undefined; loading.value = false; } }
}
function openDetail(row: TenantSubscription) {
  if (!props.open || !props.tenant || !canRead.value || background.value || loading.value || !hasRead.value || !sameId(row.tenantId, props.tenant.id)
    || !rows.value.some(current => sameId(current.id, row.id) && current.version === row.version)) return;
  detailId.value = row.id; detail.value = { ...row }; detailFailure.value = ''; void refreshDetail();
}
function closeDetail() { detailPending?.cancel(); detailPending = undefined; detailLoading.value = false; detailId.value = undefined; detail.value = undefined; detailFailure.value = ''; }
function lookupDetail() {
  if (!props.open || !props.tenant || !canRead.value || loading.value || background.value || !isGuid(lookupTarget.value)) return;
  detailId.value = lookupTarget.value; detail.value = undefined; detailFailure.value = ''; void refreshDetail();
}
async function readRenewalSource(sourceId: string) {
  if (!props.open || !props.tenant || !canRead.value || !detail.value || !isGuid(sourceId)
    || sourceId === '00000000-0000-0000-0000-000000000000' || sameId(sourceId, detail.value.id)) return;
  // 来源读取独立于当前页；切换先取消原详情请求，不能让旧回执接入新的目标。
  detailPending?.cancel(); detailPending = undefined; detailLoading.value = false;
  const target = sourceId.toLowerCase();
  detailId.value = target; detail.value = undefined; detailFailure.value = ''; await refreshDetail();
  await nextTick();
  if (props.open && canRead.value && detailId.value === target) detailRefreshButton.value?.ref?.focus();
}
async function refreshDetail() {
  if (!props.open || !props.tenant || !detailId.value || !canRead.value || detailLoading.value) return;
  const operation = scope.begin('tenancy.tenant_subscriptions.read'); if (!operation) return;
  const tenantId = props.tenant.id; const subscriptionId = detailId.value;
  detailPending = operation; detailLoading.value = true; detailFailure.value = '';
  try {
    const value = await getTenantSubscription(tenantId, subscriptionId, operation.signal);
    if (!operation.current() || !props.open || !props.tenant || !sameId(props.tenant.id, tenantId) || detailId.value !== subscriptionId) return;
    if (!sameId(value.tenantId, tenantId) || !sameId(value.id, subscriptionId)) { detailFailure.value = text('responseMismatch'); return; }
    detail.value = value;
  } catch (error) {
    if (!operation.current() || detailId.value !== subscriptionId) return;
    const statusCode = isFullNetProblemDetails(error) ? error.status : 0;
    if ([401, 403, 404].includes(statusCode)) {
      detail.value = undefined;
      // 陌生 ID 的 404 不否定已读取列表；鉴权拒绝或原列表记录失效才撤销列表操作资格。
      const invalidatesHistory = statusCode !== 404 || rows.value.some(row => sameId(row.id, subscriptionId));
      if (invalidatesHistory) { hasRead.value = false; failure.value = text(statusCode === 404 ? 'detailAbsent' : 'detailForbidden'); }
      if (statusCode !== 404) { rows.value = []; total.value = 0; }
    }
    detailFailure.value = text(statusCode === 404 ? 'detailAbsent' : statusCode === 401 || statusCode === 403 ? 'detailForbidden' : 'detailRefreshFailed');
  } finally { operation.finish(); if (detailPending === operation) { detailPending = undefined; detailLoading.value = false; } }
}
const detailPackage = computed(() => detail.value?.packageId
  ? props.packages.find(pkg => sameId(pkg.id, detail.value!.packageId!))?.name ?? text('detailPackageUnavailable') : '—');
function beginTrial() {
  if (!canCreate.value || !props.tenant?.isActive || background.value || !hasRead.value || loading.value || uncertain.value || hasActive.value) return;
  const pkg = activePackages.value.find(item => sameId(item.id, packageId.value)); if (!pkg) return;
  const start = new Date(); const end = new Date(start.getTime() + 30 * 86400000);
  confirmation.value = { action: 'trial', tenantId: props.tenant.id, tenantName: props.tenant.name, packageName: pkg.name,
    body: Object.freeze({ packageId: pkg.id, status: 'Trial', trialEndsAtUtc: end.toISOString(), currentPeriodStartUtc: start.toISOString(), currentPeriodEndUtc: end.toISOString() }) };
}
function beginCancel(row: TenantSubscription) {
  if (!canCancel.value || !props.tenant || background.value || !hasRead.value || loading.value || uncertain.value
    || !sameId(row.tenantId, props.tenant.id) || !['Trial', 'Active', 'PastDue'].includes(row.status)
    || !rows.value.some(current => sameId(current.id, row.id) && current.version === row.version)) return;
  confirmation.value = { action: 'cancel', tenantId: props.tenant.id, tenantName: props.tenant.name, id: row.id, version: row.version };
}
async function confirm() {
  const command = confirmation.value;
  if (!command || !props.open || !props.tenant || !sameId(command.tenantId, props.tenant.id)
    || !(command.action === 'trial' ? canCreate.value : canCancel.value) || !hasRead.value || loading.value || uncertain.value) return;
  if (command.action === 'trial' && (!props.tenant.isActive || !activePackages.value.some(item => sameId(item.id, command.body.packageId!)))) return;
  const operation = scope.begin(command.action === 'trial' ? 'tenancy.tenant_subscriptions.create' : 'tenancy.tenant_subscriptions.cancel'); if (!operation) return;
  pending = operation; loading.value = true; failure.value = ''; uncertain.value = true; confirmation.value = undefined;
  const target = command.action === 'cancel' ? command.id : command.body.packageId!;
  receipt.value = { action: command.action, target, state: 'unknown' };
  try {
    const value = await (command.action === 'trial' ? createTenantSubscription(command.tenantId, command.body, operation.signal)
      : cancelTenantSubscription(command.tenantId, command.id, command.version, operation.signal));
    if (!operation.current() || !props.open || !props.tenant || !sameId(props.tenant.id, command.tenantId)) return;
    if (!sameId(value.tenantId, command.tenantId) || (command.action === 'cancel'
      ? !sameId(value.id, command.id) || value.status !== 'Cancelled'
      : value.status !== 'Trial' || !value.packageId || !sameId(value.packageId, command.body.packageId!))) {
      failure.value = text('responseMismatch'); return;
    }
    receipt.value = { action: command.action, target: value.id, state: 'confirmed' }; uncertain.value = false; emit('changed');
  } catch (error) {
    if (!operation.current()) return;
    const rejected = isFullNetProblemDetails(error) && error.status >= 400 && error.status < 500 && ![408, 429].includes(error.status);
    receipt.value = { action: command.action, target, state: rejected ? 'rejected' : 'unknown' };
    failure.value = text(rejected ? 'operationRejected' : 'operationUnknown');
  } finally { operation.finish(); if (pending === operation) { pending = undefined; loading.value = false; } }
  if (receipt.value?.state === 'confirmed' && props.open && canRead.value) await load();
}
function changePage(value: number) { if (loading.value || !Number.isSafeInteger(value) || value < 1) return; page.value = value; void load(); }
function changeStatus(value: unknown) {
  if (background.value || (value !== '' && (typeof value !== 'string' || !statuses.includes(value))) || value === status.value) return;
  pending?.cancel(); status.value = value as string; page.value = 1; rows.value = []; total.value = 0; hasRead.value = false; void load();
}
function paidCreated() { emit('changed'); status.value = ''; page.value = 1; void load(); }
</script>

<template>
  <ArtFormDialog trap-focus :inert="background ? true : undefined" :aria-hidden="background ? true : undefined"
    :open="open && canRead" :title="t('tenants.subscriptions')" width="min(760px, calc(100vw - 32px))"
    :show-confirm="false" :cancel-label="text('close')" @update:open="emit('update:open', $event)">
    <p data-testid="subscription-target">{{ tenant?.name }}</p>
    <ElAlert v-if="failure" :title="failure" type="warning" :closable="false" />
    <p v-if="receipt" role="status" data-testid="subscription-operation-receipt">{{ text(receipt.state === 'confirmed' ? 'operationConfirmed' : receipt.state === 'rejected' ? 'operationRejected' : 'operationUnknown') }} <code>{{ receipt.target }}</code></p>
    <ElButton data-testid="tenant-subscriptions-refresh" :loading="loading" @click="load">{{ text('historyRefresh') }}</ElButton>
    <div class="subscription-lookup">
      <ElInput v-model="lookupId" maxlength="64" clearable :aria-label="text('lookupLabel')" :placeholder="text('lookupLabel')"
        data-testid="subscription-detail-lookup-input" @keyup.enter="lookupDetail" />
      <ElButton data-testid="subscription-detail-lookup" :disabled="!tenant || !canRead || loading || background || !isGuid(lookupTarget)" @click="lookupDetail">{{ text('lookupAction') }}</ElButton>
    </div>
    <p>{{ text('lookupHint') }}</p>
    <fieldset class="subscription-status-filter">
      <legend>{{ text('statusFilter') }}</legend>
      <ElRadioGroup :model-value="status" :aria-label="text('statusFilter')" data-testid="subscription-status-filter" @update:model-value="changeStatus">
        <ElRadio value="">{{ text('allStatuses') }}</ElRadio>
        <ElRadio v-for="item in statuses" :key="item" :value="item">{{ statusLabel(item) }}</ElRadio>
      </ElRadioGroup>
    </fieldset>
    <p>{{ text('statusFilterHint') }}</p>
    <ElTable v-loading="loading" class="subscription-history" :data="rows" row-key="id">
      <ElTableColumn :label="t('tenancy.tenantSubscriptions.status')" min-width="140"><template #default="{ row }">{{ statusLabel(row.status) }}</template></ElTableColumn>
      <ElTableColumn :label="t('tenancy.tenantSubscriptions.periodEnd')" min-width="200"><template #default="{ row }">{{ formatDate(row.currentPeriodEndUtc) }}</template></ElTableColumn>
      <ElTableColumn :label="t('users.columnActions')" :width="canOperate ? 240 : 100" fixed="right"><template #default="{ row }">
        <ElButton link type="primary" data-testid="tenant-subscription-detail" :disabled="loading || !hasRead" @click="openDetail(row as TenantSubscription)">{{ text('detailAction') }}</ElButton>
        <PaidSubscriptionPurchase v-if="canPurchase && ['Active', 'Cancelled'].includes(row.status) && row.packageId && tenant?.isActive"
          :key="'renewal-' + row.id" renewal :tenant-id="tenant.id" :packages="packages" :source="{ subscriptionId: row.id, packageId: row.packageId }"
          :disabled="loading || !hasRead || uncertain" @created="paidCreated" @dialog-open="paidOpen = $event" />
        <PaidSubscriptionPurchase v-if="canPurchase && ['Active', 'Cancelled'].includes(row.status) && row.packageId && tenant?.isActive"
          :key="'package-change-' + row.id" change-package :tenant-id="tenant.id" :packages="packages" :source="{ subscriptionId: row.id, packageId: row.packageId }"
          :disabled="loading || !hasRead || uncertain" @created="paidCreated" @dialog-open="paidOpen = $event" />
        <PaidSubscriptionPurchase v-if="canPurchase && row.status === 'Expired' && row.packageId && tenant?.isActive && session.can('tenancy.tenant_packages.read')"
          :key="'repurchase-' + row.id" :tenant-id="tenant.id" :packages="packages" :source="{ subscriptionId: row.id, packageId: row.packageId }"
          :disabled="loading || !hasRead || uncertain || hasActive" @created="paidCreated" @dialog-open="paidOpen = $event" />
        <span v-if="canPurchase && row.status === 'Expired' && row.packageId && tenant?.isActive && session.can('tenancy.tenant_packages.read') && !activePackages.some(pkg => sameId(pkg.id, row.packageId))"
          data-testid="subscription-repurchase-unavailable">{{ text('repurchaseUnavailable') }}</span>
        <SubscriptionCheckoutAction v-if="canCheckout && hasRead && !uncertain && tenant?.isActive && row.status === 'PastDue'" :key="row.id" :tenant-id="tenant.id" :subscription-id="row.id" @dialog-open="checkoutOpen = $event" />
        <ElButton v-if="canCancel && ['Trial', 'Active', 'PastDue'].includes(row.status)" link type="danger" data-testid="tenant-subscription-cancel"
          :disabled="loading || !hasRead || uncertain" @click="beginCancel(row as TenantSubscription)">{{ t('tenants.subscriptionCancel') }}</ElButton>
      </template></ElTableColumn>
    </ElTable>
    <ElPagination :current-page="page" :page-size="20" :total="total" layout="prev, pager, next, total" :disabled="loading" @current-change="changePage" />
    <div v-if="(canCreate || canPurchase) && tenant?.isActive" class="subscription-operations">
      <PaidSubscriptionPurchase v-if="canPurchase" :key="tenant.id" :tenant-id="tenant.id" :packages="packages" :disabled="loading || !hasRead || uncertain" @created="paidCreated" @dialog-open="paidOpen = $event" />
      <template v-if="canCreate">
      <label for="trial-subscription-package">{{ text('trialPackage') }}</label>
      <ElSelect id="trial-subscription-package" v-model="packageId" data-testid="trial-subscription-package" :disabled="loading || !hasRead || uncertain || hasActive" :aria-label="text('trialPackage')">
        <ElOption v-for="pkg in activePackages" :key="pkg.id" :label="pkg.name" :value="pkg.id" />
      </ElSelect>
      <ElButton type="primary" data-testid="tenant-subscription-trial" :disabled="loading || !hasRead || uncertain || hasActive || !packageId" @click="beginTrial">{{ t('tenants.subscriptionStartTrial') }}</ElButton>
      <p>{{ text(hasActive ? 'activeSubscriptionHint' : 'trialDuration') }}</p>
      </template>
    </div>
  </ArtFormDialog>
  <ArtFormDialog trap-focus :open="!!confirmation && open && (confirmation?.action === 'trial' ? canCreate : canCancel)" :title="text(confirmation?.action === 'trial' ? 'trialConfirm' : 'cancelConfirm')"
    width="min(520px, calc(100vw - 32px))" :confirm-disabled="loading || !(confirmation?.action === 'trial' ? canCreate : canCancel)" confirm-test-id="tenant-subscription-confirm"
    :confirm-label="text('confirmOperation')" :cancel-label="text('close')" @update:open="value => { if (!value) confirmation = undefined; }" @confirm="confirm">
    <template v-if="confirmation">
      <p>{{ confirmation.tenantName }}</p>
      <template v-if="confirmation.action === 'trial'"><p>{{ confirmation.packageName }}</p><p>{{ formatDate(confirmation.body.currentPeriodStartUtc) }} – {{ formatDate(confirmation.body.currentPeriodEndUtc) }}</p></template>
      <template v-else><code>{{ confirmation.id }}</code><p>{{ text('cancelPolicy') }}</p></template>
    </template>
  </ArtFormDialog>
  <ArtFormDialog trap-focus :open="!!detailId && open && canRead" :title="text('subscriptionDetail')" :show-confirm="false"
    width="min(600px, calc(100vw - 32px))" :cancel-label="text('close')" @update:open="value => { if (!value) closeDetail(); }">
    <p>{{ tenant?.name }}</p><code data-testid="subscription-detail-id">{{ detailId }}</code>
    <p>{{ text('detailSnapshotHint') }}</p>
    <ElAlert v-if="detailFailure" :title="detailFailure" type="warning" :closable="false" />
    <ElButton ref="detailRefreshButton" data-testid="subscription-detail-refresh" :loading="detailLoading" :disabled="!canRead" @click="refreshDetail">{{ text('detailRefresh') }}</ElButton>
    <ElDescriptions v-if="detail" :column="1" border class="subscription-details">
      <ElDescriptionsItem :label="t('tenancy.tenantSubscriptions.status')"><span data-testid="subscription-detail-status">{{ statusLabel(detail.status) }}</span></ElDescriptionsItem>
      <ElDescriptionsItem :label="text('detailPeriodStart')"><time :datetime="detail.currentPeriodStartUtc">{{ formatDate(detail.currentPeriodStartUtc) }}</time></ElDescriptionsItem>
      <ElDescriptionsItem :label="t('tenancy.tenantSubscriptions.periodEnd')"><time :datetime="detail.currentPeriodEndUtc">{{ formatDate(detail.currentPeriodEndUtc) }}</time></ElDescriptionsItem>
      <ElDescriptionsItem :label="text('detailTrialEnd')"><time v-if="detail.trialEndsAtUtc" :datetime="detail.trialEndsAtUtc">{{ formatDate(detail.trialEndsAtUtc) }}</time><span v-else>—</span></ElDescriptionsItem>
      <ElDescriptionsItem :label="text('detailCancelledAt')"><time v-if="detail.cancelledAtUtc" :datetime="detail.cancelledAtUtc">{{ formatDate(detail.cancelledAtUtc) }}</time><span v-else>—</span></ElDescriptionsItem>
      <ElDescriptionsItem :label="text('detailPackageId')"><code>{{ detail.packageId ?? '—' }}</code></ElDescriptionsItem>
      <ElDescriptionsItem :label="text('detailPackageName')">{{ detailPackage }}</ElDescriptionsItem>
    </ElDescriptions>
    <SubscriptionInvoiceDetails v-if="detail && tenant" :key="tenant.id + ':' + detail.id" :tenant-id="tenant.id" :subscription-id="detail.id" @read-source="readRenewalSource" />
  </ArtFormDialog>
</template>

<style scoped>
.subscription-operations { display: flex; flex-wrap: wrap; align-items: center; gap: 12px; margin-top: 16px; }
.subscription-operations :deep(.el-select) { width: min(240px, 100%); }
/* 表头与空状态都是需要读取的信息，避免组件默认灰字在白色背景下对比不足。 */
.subscription-history :deep(th.el-table__cell), .subscription-history :deep(.el-table__empty-text) { color: var(--el-text-color-primary); }
.subscription-details { margin-top: 12px; }
.subscription-details code { overflow-wrap: anywhere; }
.subscription-status-filter { border: 0; padding: 0; margin: 12px 0 0; min-width: 0; }
.subscription-status-filter :deep(.el-radio-group) { display: flex; flex-wrap: wrap; gap: 0 16px; }
.subscription-status-filter :deep(.el-radio) { margin-right: 0; }
.subscription-lookup { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 12px; }
.subscription-lookup :deep(.el-input) { width: min(340px, 100%); }
</style>
