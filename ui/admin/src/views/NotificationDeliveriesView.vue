<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue';
import {
  ElButton,
  ElCard,
  ElForm,
  ElFormItem,
  ElInput,
  ElMessage,
  ElMessageBox,
  ElPagination,
  ElTable,
  ElTableColumn,
  ElTag,
  type FormInstance,
  type FormRules
} from 'element-plus';
import {
  isFullNetProblemDetails,
  isGuid,
  type FullNetProblemDetails,
  type NotificationDeliveryReceiptResponse,
  type NotificationDeliveryResponse
} from '@fullnet/client-contracts';
import { useAdminI18n } from '../i18n/adminI18n';
import PermissionGate from '../components/PermissionGate.vue';
import { useArtPagedTableInCard } from '../framework/art-design/composables/useArtPagedTableInCard';
import {
  getNotificationDelivery,
  listNotificationDeliveries,
  retryNotificationDelivery,
  getNotificationDeliverySummary,
  reconcileNotificationDelivery,
  deadLetterNotificationDelivery
} from '../api/notification-platform';
import { useAuthorizedViewScope } from '../composables/useAuthorizedViewScope';
import { getNotificationIntent, revokeNotificationIntent, type NotificationIntentResponse } from '../api/notification-intents';
import { useSessionStore } from '../auth/session';

const statusKeys = [
  'persisted',
  'accepted',
  'sent',
  'delivered',
  'unknown',
  'read',
  'failed',
  'dead_lettered',
  'suppressed'
] as const;

type DeliveryStatusKey = typeof statusKeys[number];

/** Unknown 保留待对账语义；人工重试、转死信与业务撤回使用各自精确权限。 */
const { t, locale } = useAdminI18n();
const session = useSessionStore();
type IntentTarget = { id: string; revision: number; revoked: boolean };
const canRead = computed(() => {
  const user = session.currentUser;
  if (session.switching || !user || !session.can('notifications.deliveries.read')) return false;
  return user.tenantId === null ? user.scope === 'host'
    : isGuid(user.tenantId) && user.scope === 'tenant:' + user.tenantId.replaceAll('-', '').toLowerCase();
});
const canRevoke = computed(() => canRead.value && session.can('notifications.intents.read')
  && session.can('notifications.intents.revoke'));
// 手工查询和详情各自持有撤回目标，不共享版本号、按钮状态或查询结果。
const intentLookupId = ref('');
const lookupTarget = ref<IntentTarget>();
const detailTarget = ref<IntentTarget>();
const lookupLoading = ref(false);
const lookupProblem = ref<FullNetProblemDetails>();
const revocationResult = ref('');
const summaryLoading = ref(false);
const summary = ref<Array<{ channelKey: string; providerTypeKey: string; statusKey: string; count: number; receiptModeKey: string; oldestCreatedAtUtc: string }>>([]);
const summaryUnavailable = ref(false);
const items = ref<NotificationDeliveryResponse[]>([]);
const selectedId = ref<string>();
const selected = ref<NotificationDeliveryResponse>();
const tenantHoldMessage = computed(() => {
  switch (selected.value?.suppressionReasonCode) {
    case 'notifications.tenant_inactive':
      return t('notificationDeliveries.tenantInactive');
    case 'notifications.tenant_activity_unavailable':
      return t('notificationDeliveries.tenantActivityUnavailable');
    default:
      return undefined;
  }
});
const detailLoading = ref(false);
const page = ref(1);
const pageSize = ref(20);
const total = ref(0);
const retryFormRef = ref<FormInstance>();
const retryForm = reactive({ reason: '' });
const loading = ref(false);
const { tableMainRef, tableHeight, syncTableLayout } = useArtPagedTableInCard(loading);
const changing = ref(false);
const problem = ref<FullNetProblemDetails>();
const attachmentCount = ref<number | null>(null);

const retryRules = computed<FormRules>(() => {
  const message = t('notificationDeliveries.validationRequired');
  return {
    reason: [
      {
        validator: (_rule: unknown, value: unknown, callback: (error?: Error) => void) => {
          if (typeof value !== 'string' || !value.trim()) {
            callback(new Error(message));
            return;
          }
          if (!validReason(value) || value.includes('://')) {
            callback(new Error(t('notificationDeliveries.invalidRetryReason')));
            return;
          }
          callback();
        },
        trigger: ['blur', 'change'] as const
      }
    ]
  };
});

const scope = useAuthorizedViewScope(session, resetView, resume);
type ViewRequest = NonNullable<ReturnType<typeof scope.begin>>;
let listRequest: ViewRequest | undefined;
let summaryRequest: ViewRequest | undefined;
let detailRequest: ViewRequest | undefined;
let lookupRequest: ViewRequest | undefined;
const busy = computed(() => changing.value || loading.value || detailLoading.value || lookupLoading.value);

watch(intentLookupId, resetLookup, { flush: 'sync' });
watch(() => session.switching, switching => {
  scope.invalidate();
  if (!switching) resume();
}, { flush: 'sync' });

function resetLookup(): void {
  lookupRequest?.cancel();
  lookupRequest = undefined;
  lookupLoading.value = false;
  lookupTarget.value = undefined;
  lookupProblem.value = undefined;
}

function clearDetail(): void {
  detailRequest?.cancel();
  detailRequest = undefined;
  detailLoading.value = false;
  selected.value = undefined;
  selectedId.value = undefined;
  detailTarget.value = undefined;
  attachmentCount.value = null;
  retryForm.reason = '';
  retryFormRef.value?.clearValidate();
}

function resetView(): void {
  clearDetail();
  resetLookup();
  listRequest = summaryRequest = undefined;
  items.value = [];
  summary.value = [];
  summaryLoading.value = summaryUnavailable.value = false;
  intentLookupId.value = revocationResult.value = '';
  changing.value = loading.value = false;
  problem.value = undefined;
  page.value = 1;
  total.value = 0;
}

function resume(): void {
  void load();
  void loadSummary();
}

async function loadSummary(): Promise<void> {
  if (!canRead.value) return;
  const request = scope.begin('notifications.deliveries.read');
  if (!request) return;
  summaryRequest?.cancel();
  summaryRequest = request;
  summaryLoading.value = true;
  try {
    const data = await getNotificationDeliverySummary(request.signal);
    if (!request.current()) return;
    summary.value = [...data];
    summaryUnavailable.value = false;
  } catch {
    if (!request.current()) return;
    summary.value = [];
    summaryUnavailable.value = true;
  } finally {
    if (request.current()) summaryLoading.value = false;
    request.finish();
  }
}

async function load(target = page.value, keepUpdated = false): Promise<void> {
  if (!canRead.value) return;
  const request = scope.begin('notifications.deliveries.read');
  if (!request) return;
  listRequest?.cancel();
  listRequest = request;
  if (!keepUpdated) clearDetail();
  loading.value = true;
  problem.value = undefined;
  try {
    const result = await listNotificationDeliveries(target, pageSize.value, request.signal);
    if (!request.current()) return;
    if (result.page !== target || result.pageSize !== pageSize.value) throw new Error('client.delivery_page_mismatch');
    items.value = result.items;
    page.value = result.page;
    total.value = result.total;
    const current = selected.value;
    if (current) {
      const row = result.items.find(item => item.id === current.id);
      if (!row || row.intentId !== current.intentId || row.revision !== current.revision || row.statusKey !== current.statusKey) {
        clearDetail();
      }
    }
  } catch (error) {
    if (!request.current()) return;
    items.value = [];
    total.value = 0;
    clearDetail();
    problem.value = toProblem(error, 'notificationDeliveries.loadFailed');
  } finally {
    if (request.current()) {
      loading.value = false;
      void syncTableLayout();
    }
    request.finish();
  }
}

function validRevision(value: number | undefined): value is number {
  return value !== undefined && Number.isSafeInteger(value) && value > 0;
}

function targetOf(intent: NotificationIntentResponse, id: string): IntentTarget | undefined {
  if (intent.id.toLowerCase() !== id.toLowerCase() || !validRevision(intent.revision)) return undefined;
  return { id: intent.id, revision: intent.revision, revoked: intent.statusKey === 'revoked' };
}

async function selectItem(item: NotificationDeliveryResponse): Promise<void> {
  if (!canRead.value || changing.value || loading.value || !items.value.includes(item)) return;
  const request = scope.begin('notifications.deliveries.read');
  if (!request) return;
  clearDetail();
  detailRequest = request;
  selectedId.value = item.id;
  detailLoading.value = true;
  problem.value = undefined;
  try {
    const result = await getNotificationDelivery(item.id, request.signal);
    if (!request.current()) return;
    if (result.id !== item.id || result.intentId !== item.intentId || !validRevision(result.revision)
      || result.revision < item.revision) throw new Error('client.delivery_identity_mismatch');
    if (session.can('notifications.intents.read')) {
      const intent = await getNotificationIntent(result.intentId, request.signal);
      if (!request.current()) return;
      if (intent.id !== result.intentId) throw new Error('client.intent_identity_mismatch');
      attachmentCount.value = intent.attachments.length;
      detailTarget.value = targetOf(intent, result.intentId);
    }
    selected.value = result;
  } catch (error) {
    if (request.current()) {
      selectedId.value = undefined;
      problem.value = toProblem(error);
    }
  } finally {
    if (request.current()) detailLoading.value = false;
    request.finish();
  }
}

async function loadIntentForRevocation(): Promise<void> {
  if (changing.value || !canRevoke.value) return;
  resetLookup();
  const id = intentLookupId.value.trim().toLowerCase();
  if (!isGuid(id) || id === '00000000-0000-0000-0000-000000000000') {
    lookupProblem.value = { status: 400, code: 'client.invalid_intent_id', title: t('notificationDeliveries.invalidIntentId') };
    return;
  }
  const request = scope.begin('notifications.intents.read');
  if (!request) return;
  lookupRequest = request;
  lookupLoading.value = true;
  try {
    const intent = await getNotificationIntent(id, request.signal);
    if (!request.current()) return;
    const target = targetOf(intent, id);
    if (!target) throw new Error('client.intent_identity_mismatch');
    lookupTarget.value = target;
  } catch (error) {
    if (request.current()) lookupProblem.value = toProblem(error);
  } finally {
    if (request.current()) lookupLoading.value = false;
    request.finish();
  }
}

function validReason(value: string): boolean {
  const text = value.trim();
  return text.length > 0 && text.length <= 128 && !/\p{Cc}/u.test(text);
}

async function askReason(title: string, message: string, id: string): Promise<string | undefined> {
  const answer = await ElMessageBox.prompt(message + ' ' + id, title, {
    inputValidator: value => validReason(value ?? '') || t('notificationDeliveries.invalidReason')
  }).catch(() => undefined);
  return answer && validReason(answer.value) ? answer.value.trim() : undefined;
}

// 从打开确认框或开始表单校验起串行执行，换号、切换租户或离开页面会取消原请求。
async function change(permission: string, action: (request: ViewRequest) => Promise<void>): Promise<void> {
  if (!canRead.value || busy.value) return;
  const request = scope.begin(permission);
  if (!request) return;
  changing.value = true;
  problem.value = undefined;
  try {
    await action(request);
  } catch (error) {
    if (request.current()) problem.value = toProblem(error);
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
}

async function revokeIntent(source: 'lookup' | 'detail'): Promise<void> {
  const owner = source === 'lookup' ? lookupTarget : detailTarget;
  const target = owner.value;
  if (!target || target.revoked || !canRevoke.value) return;
  await change('notifications.intents.revoke', async request => {
    const reason = await askReason(t('notificationDeliveries.revoke'), t('notificationDeliveries.revokePrompt'), target.id);
    if (!reason || !request.current() || owner.value !== target || !canRevoke.value) return;
    // 请求送出后，两个入口指向同一意图的旧版本都不能再用。失败时必须重新读取。
    if (lookupTarget.value?.id === target.id) resetLookup();
    if (detailTarget.value?.id === target.id) clearDetail();
    revocationResult.value = '';
    const result = await revokeNotificationIntent(target.id, target.revision, reason, request.signal);
    if (!request.current()) return;
    revocationResult.value = target.id + ' · ' + t('notificationDeliveries.revokedResult', { count: result.crossedSendBoundary });
    await Promise.all([load(page.value, true), loadSummary()]);
  });
}

function canRetryStatus(statusKey: string): boolean {
  return statusKey === 'failed' || statusKey === 'dead_lettered';
}

type Disposition = 'retry' | 'dead_letter' | 'confirmed_accepted' | 'confirmed_not_called';

async function changeDelivery(action: Disposition): Promise<void> {
  const row = selected.value;
  if (!row || !validRevision(row.revision)) return;
  const retry = action === 'retry';
  const stop = action === 'dead_letter';
  if (retry && (!canRetryStatus(row.statusKey) || detailTarget.value?.revoked)) return;
  if (stop && row.statusKey !== 'unknown' && row.statusKey !== 'failed') return;
  if (!retry && !stop && row.statusKey !== 'unknown' && row.statusKey !== 'dead_lettered') return;
  const permission = retry ? 'notifications.deliveries.retry'
    : stop ? 'notifications.deliveries.dead_letter' : 'notifications.deliveries.reconcile';
  await change(permission, async request => {
    let reason: string | undefined;
    if (retry) {
      const valid = await retryFormRef.value?.validate().catch(() => false);
      reason = retryForm.reason.trim();
      if (!valid || !validReason(reason) || reason.includes('://')) return;
    } else {
      const title = stop ? t('notificationDeliveries.deadLetter')
        : t(action === 'confirmed_accepted' ? 'notificationDeliveries.confirmCalled' : 'notificationDeliveries.confirmNotCalled');
      reason = await askReason(title, t(stop ? 'notificationDeliveries.deadLetterPrompt' : 'notificationDeliveries.reconcilePrompt'), row.id);
    }
    if (!reason || !request.current() || selected.value !== row) return;
    try {
      const updated = action === 'retry'
        ? await retryNotificationDelivery(row.id, { revision: row.revision, reason }, request.signal)
        : action === 'dead_letter'
          ? await deadLetterNotificationDelivery(row.id, row.revision, reason, request.signal)
          : await reconcileNotificationDelivery(row.id, row.revision, action, reason, request.signal);
      if (!request.current()) return;
      const expected = retry ? 'accepted' : stop ? 'dead_lettered' : action === 'confirmed_accepted' ? 'sent' : 'failed';
      if (updated.id !== row.id || updated.intentId !== row.intentId || updated.statusKey !== expected
        || !validRevision(updated.revision) || updated.revision <= row.revision) {
        throw new Error('client.delivery_receipt_mismatch');
      }
      selected.value = updated;
      retryForm.reason = '';
      if (retry) ElMessage.success(t('notificationDeliveries.retrySuccess'));
      await Promise.all([load(page.value, true), loadSummary()]);
    } catch (error) {
      if (!request.current()) return;
      // 结果不明或版本冲突时撤下旧操作入口，重新读取后才能再次操作。
      clearDetail();
      throw error;
    }
  });
}

function receiptLabel(receipt: NotificationDeliveryReceiptResponse): string {
  const mapped = t(`notificationDeliveries.receipt.mapped.${receipt.mappedStatusKey}` as 'notificationDeliveries.receipt.mapped.failed');
  const external = t(`notificationDeliveries.receipt.external.${receipt.externalStatusKey}` as 'notificationDeliveries.receipt.external.bounced');
  if (external !== receipt.externalStatusKey) {
    return `${mapped} · ${external}`;
  }
  return `${mapped} · ${receipt.externalStatusKey}`;
}

function receiptTone(mappedStatusKey: string): 'success' | 'warning' | 'info' | 'danger' | undefined {
  switch (mappedStatusKey) {
    case 'delivered':
    case 'accepted':
      return 'success';
    case 'sent':
      return 'warning';
    case 'failed':
      return 'danger';
    default:
      return 'info';
  }
}

function latestBounceReason(receipts: NotificationDeliveryReceiptResponse[]): string | undefined {
  const bounce = [...receipts]
    .reverse()
    .find(item => item.mappedStatusKey === 'failed'
      && (item.externalStatusKey === 'bounced' || item.externalStatusKey === 'rejected'));
  return bounce ? receiptLabel(bounce) : undefined;
}

function statusLabel(statusKey: string): string {
  return statusKeys.includes(statusKey as DeliveryStatusKey)
    ? t(`notificationDeliveries.status.${statusKey}` as 'notificationDeliveries.status.unknown')
    : statusKey;
}

function statusTone(statusKey: string): 'success' | 'warning' | 'info' | 'danger' | undefined {
  switch (statusKey) {
    case 'delivered':
    case 'read':
      return 'success';
    case 'sent':
      return 'warning';
    case 'accepted':
    case 'persisted':
      return 'info';
    case 'failed':
    case 'dead_lettered':
    case 'unknown':
      return 'danger';
    default:
      return undefined;
  }
}

function showsSmsSentNotice(delivery: NotificationDeliveryResponse): boolean {
  return delivery.channelKey === 'sms' && delivery.statusKey === 'sent';
}

function showsEmailSentNotice(delivery: NotificationDeliveryResponse): boolean {
  return delivery.channelKey === 'email' && delivery.statusKey === 'sent';
}

function formatDateTime(value: string): string {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) {
    return value;
  }
  return date.toLocaleString(locale.value, {
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hour12: false
  });
}

function toProblem(
  error: unknown,
  fallbackCode: 'notificationDeliveries.loadFailed' | 'notificationDeliveries.operationFailed'
    = 'notificationDeliveries.operationFailed'
): FullNetProblemDetails {
  return isFullNetProblemDetails(error)
    ? error
    : { status: 500, code: fallbackCode, title: t(fallbackCode) };
}
</script>

<template>
  <section v-if="canRead" class="notification-deliveries-view art-page-stack art-full-height" :aria-busy="busy">
    <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t('notificationDeliveries.title') }}</h1>
    <p class="art-sr-heading">{{ t('notificationDeliveries.description') }}</p>
    <ElCard class="delivery-summary">
      <div class="delivery-heading">
        <h2>{{ t('notificationDeliveries.summary') }}</h2>
        <ElButton :loading="summaryLoading" :disabled="changing" @click="loadSummary">{{ t('notificationDeliveries.refreshSummary') }}</ElButton>
      </div>
      <p v-if="revocationResult" data-testid="notification-revocation-result" role="status">{{ revocationResult }}</p>
      <p v-if="summaryUnavailable" role="status">{{ t('notificationDeliveries.summaryUnavailable') }}</p>
      <ElTable :data="summary">
        <ElTableColumn prop="channelKey" :label="t('notificationDeliveries.fieldChannel')" />
        <ElTableColumn prop="providerTypeKey" :label="t('notificationDeliveries.provider')" />
        <ElTableColumn :label="t('notificationDeliveries.fieldStatus')"><template #default="{ row }">{{ statusLabel(row.statusKey) }}</template></ElTableColumn>
        <ElTableColumn prop="count" :label="t('notificationDeliveries.count')" />
        <ElTableColumn prop="oldestCreatedAtUtc" :label="t('notificationDeliveries.oldest')" />
        <ElTableColumn prop="receiptModeKey" :label="t('notificationDeliveries.receiptCoverage')" />
      </ElTable>
      <p>{{ t('notificationDeliveries.receiptCoverageHint') }}</p>
      <div v-if="canRevoke">
        <div class="intent-lookup">
          <ElInput v-model="intentLookupId" data-testid="notification-intent-id" clearable :disabled="changing"
            :aria-label="t('notificationDeliveries.intentLookup')" :placeholder="t('notificationDeliveries.intentLookup')"
            @keyup.enter="loadIntentForRevocation" />
          <ElButton data-testid="notification-intent-load" :loading="lookupLoading" :disabled="changing"
            @click="loadIntentForRevocation">{{ t('notificationDeliveries.loadIntent') }}</ElButton>
          <ElButton data-testid="notification-intent-revoke" :disabled="busy || !lookupTarget || lookupTarget.revoked"
            @click="revokeIntent('lookup')">{{ t('notificationDeliveries.revoke') }}</ElButton>
        </div>
        <p v-if="lookupProblem" class="art-inline-alert" role="alert">{{ lookupProblem.title }}</p>
        <p v-if="lookupTarget" role="status" data-testid="notification-intent-target">
          {{ t('notificationDeliveries.intentTarget') }} <code translate="no">{{ lookupTarget.id }}</code>
          · {{ lookupTarget.revoked ? t('notificationDeliveries.alreadyRevoked') : 'v' + lookupTarget.revision }}
        </p>
      </div>
    </ElCard>

    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
    </div>

    <div class="notification-deliveries-layout art-split-layout">
      <ElCard class="notification-deliveries-list art-table-card" shadow="never">
        <template #header>
          <div class="delivery-heading">
            <h2>{{ t('notificationDeliveries.listTitle') }}</h2>
            <ElButton data-testid="notification-deliveries-refresh" :loading="loading" :disabled="changing"
              @click="load()">{{ t('common.refresh') }}</ElButton>
          </div>
        </template>

        <div ref="tableMainRef" class="art-crud-table-main">
        <ElTable
          v-loading="loading"
          :data="items"
          :height="tableHeight"
          class="notification-deliveries-table"
          highlight-current-row
          row-key="id"
          empty-text=""
          :current-row-key="selectedId"
          @row-click="row => void selectItem(row)"
        >
          <ElTableColumn
            :label="t('notificationDeliveries.fieldDeliveryId')"
            min-width="200"
            show-overflow-tooltip
          >
            <template #default="{ row }">
              <button
                type="button"
                class="notification-deliveries-table__id"
                data-testid="notification-deliveries-load"
                translate="no"
                :disabled="changing || loading"
                @click.stop="void selectItem(row as NotificationDeliveryResponse)"
              >
                {{ row.id }}
              </button>
            </template>
          </ElTableColumn>

          <ElTableColumn :label="t('notificationDeliveries.fieldChannel')" width="100" show-overflow-tooltip>
            <template #default="{ row }">
              <span translate="no">{{ row.channelKey }}</span>
            </template>
          </ElTableColumn>

          <ElTableColumn :label="t('notificationDeliveries.fieldStatus')" width="120" align="center">
            <template #default="{ row }">
              <ElTag
                size="small"
                :type="statusTone(row.statusKey)"
                :data-testid="`notification-deliveries-status-${row.statusKey}`"
                :class="{ 'delivery-status--unknown': row.statusKey === 'unknown' }"
              >
                {{ statusLabel(row.statusKey) }}
              </ElTag>
            </template>
          </ElTableColumn>

          <ElTableColumn :label="t('notificationDeliveries.fieldCreatedAt')" width="168">
            <template #default="{ row }">
              <span translate="no">{{ formatDateTime(row.createdAtUtc) }}</span>
            </template>
          </ElTableColumn>

          <template #empty>
            <p class="art-empty-state">{{ t('notificationDeliveries.emptyList') }}</p>
          </template>
        </ElTable>

        <ElPagination
          v-if="total > 0"
          class="art-table-pagination"
          background
          layout="prev, pager, next, total"
          :current-page="page"
          :page-size="pageSize"
          :total="total"
          :disabled="changing"
          @current-change="value => !changing && load(value)"
        />
        </div>
      </ElCard>

      <ElCard
        class="notification-deliveries-detail art-form-card"
        shadow="never"
        :aria-busy="detailLoading || changing"
      >
        <template #header>
          <h2>{{ t('notificationDeliveries.detailTitle') }}</h2>
        </template>

        <p v-if="!selected && !detailLoading" class="art-empty-state notification-deliveries-detail__empty">
          {{ t('notificationDeliveries.selectDetail') }}
        </p>

        <div v-else-if="selected" class="notification-deliveries-detail__body">
          <p>{{ t('notificationDeliveries.fieldDeliveryId') }} <code translate="no">{{ selected.id }}</code></p>
          <div v-if="canRevoke && detailTarget" data-testid="notification-delivery-target">
            <p>{{ t('notificationDeliveries.intentTarget') }} <code translate="no">{{ detailTarget.id }}</code></p>
            <span v-if="detailTarget.revoked">{{ t('notificationDeliveries.alreadyRevoked') }}</span>
            <ElButton v-else data-testid="notification-delivery-revoke" :disabled="busy"
              @click="revokeIntent('detail')">{{ t('notificationDeliveries.revoke') }}</ElButton>
          </div>
          <PermissionGate v-if="selected.statusKey === 'unknown' || selected.statusKey === 'failed'" code="notifications.deliveries.dead_letter">
            <ElButton data-testid="notification-delivery-dead-letter" :disabled="busy" @click="changeDelivery('dead_letter')">{{ t('notificationDeliveries.deadLetter') }}</ElButton>
          </PermissionGate>
          <PermissionGate v-if="selected.statusKey === 'unknown' || selected.statusKey === 'dead_lettered'" code="notifications.deliveries.reconcile">
            <ElButton data-testid="notification-reconcile-accepted" :disabled="busy" @click="changeDelivery('confirmed_accepted')">{{ t('notificationDeliveries.confirmCalled') }}</ElButton>
            <ElButton data-testid="notification-reconcile-not-called" :disabled="busy" @click="changeDelivery('confirmed_not_called')">{{ t('notificationDeliveries.confirmNotCalled') }}</ElButton>
          </PermissionGate>
          <div v-if="tenantHoldMessage" class="art-inline-alert" role="status" data-testid="notification-deliveries-tenant-hold">
            <span>{{ tenantHoldMessage }}</span>
            <span v-if="selected.nextAttemptAtUtc">
              {{ t('notificationDeliveries.nextTenantCheck', { time: formatDateTime(selected.nextAttemptAtUtc) }) }}
            </span>
            <code translate="no">{{ selected.suppressionReasonCode }}</code>
          </div>
          <p v-else-if="selected.suppressionReasonCode" translate="no">{{ selected.suppressionReasonCode }}</p>
          <dl class="notification-deliveries-detail__meta">
            <div>
              <dt>{{ t('notificationDeliveries.fieldStatus') }}</dt>
              <dd>
                <ElTag
                  :type="statusTone(selected.statusKey)"
                  :data-testid="`notification-deliveries-detail-status-${selected.statusKey}`"
                  :class="{ 'delivery-status--unknown': selected.statusKey === 'unknown' }"
                >
                  {{ statusLabel(selected.statusKey) }}
                </ElTag>
              </dd>
            </div>
            <div>
              <dt>{{ t('notificationDeliveries.fieldChannel') }}</dt>
              <dd translate="no">{{ selected.channelKey }}</dd>
            </div>
            <div v-if="attachmentCount !== null">
              <dt>{{ t('notificationDeliveries.fieldAttachmentCount') }}</dt>
              <dd data-testid="notification-deliveries-attachment-count">{{ attachmentCount }}</dd>
            </div>
          </dl>

          <p
            v-if="showsEmailSentNotice(selected)"
            class="art-inline-alert"
            data-testid="notification-deliveries-email-sent-notice"
          >
            {{ t('notificationDeliveries.emailSentNotice') }}
          </p>
          <p
            v-if="showsSmsSentNotice(selected)"
            class="art-inline-alert"
            data-testid="notification-deliveries-sms-sent-notice"
          >
            {{ t('notificationDeliveries.smsSentNotice') }}
          </p>

          <section v-if="selected.attempts.length > 0" class="notification-deliveries-attempts">
            <h3>{{ t('notificationDeliveries.attemptsTitle') }}</h3>
            <ul class="notification-deliveries-attempt-list">
              <li v-for="attempt in selected.attempts" :key="attempt.id" data-testid="notification-deliveries-attempt">
                <span>#{{ attempt.attemptNumber }}</span>
                <ElTag size="small">{{ attempt.resultCategoryKey ?? attempt.statusKey }}</ElTag>
              </li>
            </ul>
          </section>

          <p
            v-if="latestBounceReason(selected.receipts ?? [])"
            data-testid="notification-deliveries-bounce-reason"
          >
            {{ t('notificationDeliveries.bounceReason') }}:
            {{ latestBounceReason(selected.receipts ?? []) }}
          </p>

          <section v-if="(selected.receipts ?? []).length > 0" class="delivery-receipts">
            <h3>{{ t('notificationDeliveries.receiptTimeline') }}</h3>
            <ul class="notification-deliveries-receipt-list">
              <li
                v-for="receipt in selected.receipts ?? []"
                :key="receipt.id"
                data-testid="notification-deliveries-receipt"
              >
                <time translate="no">{{ formatDateTime(receipt.receivedAtUtc) }}</time>
                <ElTag size="small" :type="receiptTone(receipt.mappedStatusKey)">
                  {{ receiptLabel(receipt) }}
                </ElTag>
                <span translate="no">{{ receipt.processStatusKey }}</span>
              </li>
            </ul>
          </section>

          <PermissionGate v-if="canRetryStatus(selected.statusKey) && !detailTarget?.revoked" code="notifications.deliveries.retry">
            <ElForm
              ref="retryFormRef"
              :model="retryForm"
              :rules="retryRules"
              :disabled="busy"
              label-position="top"
              class="notification-deliveries-retry-form"
              @submit.prevent
            >
              <ElFormItem prop="reason" :label="t('notificationDeliveries.fieldReason')" required>
                <ElInput
                  v-model="retryForm.reason"
                  data-testid="notification-deliveries-retry-reason"
                  maxlength="128"
                  type="textarea"
                  :rows="2"
                />
              </ElFormItem>
              <ElFormItem>
                <ElButton
                  data-testid="notification-deliveries-retry"
                  type="primary"
                  :disabled="changing"
                  @click="changeDelivery('retry')"
                >
                  {{ t('notificationDeliveries.retry') }}
                </ElButton>
              </ElFormItem>
            </ElForm>
          </PermissionGate>
        </div>
      </ElCard>
    </div>
  </section>
</template>

<style scoped>
.notification-deliveries-view {
  min-height: 0;
  overflow: auto;
  overflow-wrap: anywhere;
}

.delivery-summary {
  flex: none;
}

.delivery-heading, .intent-lookup {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
}

.delivery-heading {
  justify-content: space-between;
}

.delivery-heading h2 {
  margin: 0;
  font-size: 16px;
}

.intent-lookup .el-input {
  flex: 1 1 320px;
  min-width: 0;
}

.intent-lookup .el-button {
  margin: 0;
}

.notification-deliveries-layout {
  display: flex;
  flex: 1;
  gap: 12px;
  min-height: 0;
}

.notification-deliveries-list {
  flex: 1 1 0;
  display: flex;
  flex-direction: column;
  min-width: 0;
  min-height: 0;
}

.notification-deliveries-list :deep(.el-card__body) {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-height: 0;
  padding-top: 0;
}

.notification-deliveries-list :deep(.el-card__header) {
  padding: 12px 16px;
}

.notification-deliveries-list :deep(.el-card__header) h2 {
  margin: 0;
  font-size: 16px;
  font-weight: 600;
}

.notification-deliveries-table {
  flex: 1;
  min-height: 200px;
}

.notification-deliveries-table :deep(.el-table__row) {
  cursor: pointer;
}

.notification-deliveries-table__id {
  padding: 0;
  border: none;
  background: none;
  color: var(--el-color-primary);
  font: inherit;
  text-align: left;
  cursor: pointer;
}

.notification-deliveries-list__pagination {
  display: flex;
  justify-content: flex-end;
  padding-top: 12px;
}

.notification-deliveries-detail {
  flex: 1 1 0;
  min-width: 0;
  min-height: 0;
  overflow: auto;
}

.notification-deliveries-detail :deep(.el-card__header) {
  padding: 12px 16px;
}

.notification-deliveries-detail :deep(.el-card__header) h2 {
  margin: 0;
  font-size: 16px;
  font-weight: 600;
}

.notification-deliveries-detail :deep(.el-card__body) {
  padding: 12px 16px 16px;
}

.notification-deliveries-detail__empty {
  margin: 24px 0;
}

.notification-deliveries-detail__meta {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 10px 16px;
  margin: 0 0 16px;
}

.notification-deliveries-detail__meta div {
  margin: 0;
}

.notification-deliveries-detail__meta dt {
  margin: 0 0 4px;
  color: var(--el-text-color-secondary);
  font-size: 12px;
  font-weight: 400;
}

.notification-deliveries-detail__meta dd {
  margin: 0;
  font-size: 14px;
}

.notification-deliveries-attempts h3,
.delivery-receipts h3 {
  margin: 16px 0 8px;
  font-size: 14px;
  font-weight: 600;
}

.notification-deliveries-attempt-list,
.notification-deliveries-receipt-list {
  margin: 0;
  padding: 0;
  list-style: none;
}

.notification-deliveries-attempt-list li,
.notification-deliveries-receipt-list li {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  padding: 6px 0;
  border-bottom: 1px solid var(--el-border-color-lighter);
}

.notification-deliveries-retry-form {
  margin-top: 16px;
  padding-top: 16px;
  border-top: 1px solid var(--el-border-color-lighter);
}

.notification-deliveries-retry-form :deep(.el-form-item) {
  margin-bottom: 12px;
}

.notification-deliveries-retry-form :deep(.el-form-item:last-child) {
  margin-bottom: 0;
}

@media (max-width: 960px) {
  .notification-deliveries-layout {
    flex: none;
    flex-direction: column;
  }

  .notification-deliveries-list {
    flex: none;
    height: 390px;
  }

  .notification-deliveries-detail {
    flex: none;
  }
}

.delivery-status--unknown {
  --el-tag-bg-color: var(--el-fill-color-dark);
  --el-tag-border-color: var(--el-color-warning);
  --el-tag-text-color: var(--el-color-warning);
}
</style>
