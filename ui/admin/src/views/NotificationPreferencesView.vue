<script setup lang="ts">
import { computed, nextTick, reactive, ref, shallowRef, toRaw, watch } from 'vue';
import {
  ElAlert,
  ElButton,
  ElCard,
  ElForm,
  ElFormItem,
  ElInput,
  ElOption,
  ElSelect,
  ElTable,
  ElTableColumn,
  ElTag,
  type FormInstance,
  type FormRules
} from 'element-plus';
import 'element-plus/theme-chalk/el-alert.css';
import { useAuthorizedViewScope } from '../composables/useAuthorizedViewScope';
import {
  isGuid,
  type NotificationProviderProfileResponse,
  type RecipientEndpointResponse
} from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import {
  createMyRecipientEndpoint,
  deleteMyRecipientEndpoint,
  listMyRecipientEndpoints,
  listNotificationProviderProfiles,
  sendMyRecipientEndpointVerification,
  verifyMyRecipientEndpoint
} from '../api/notification-platform';
import { useArtCrudTableLayout } from '../framework/art-design/composables/useArtCrudTableLayout';
import { showProblem, showSuccess } from '../feedback/fullNetMessage';

defineOptions({ name: 'NotificationPreferencesView' });

/** 收件端点登记与发送偏好分开建模；此页只承担地址验证和删除。 */
const session = useSessionStore();
const { t } = useAdminI18n();
const profiles = ref<NotificationProviderProfileResponse[]>([]);
const profilePageSize = 100;
const nextProfilePage = ref<number>();
const loadingProfiles = ref(false);
const endpoints = shallowRef<RecipientEndpointResponse[]>([]);
const registerFormRef = ref<FormInstance>();
const registerForm = reactive({
  providerProfileVersionId: '',
  rawValue: ''
});
const loading = ref(false);
const { tableMainRef, tableHeight, updateTableHeight, watchLoading } = useArtCrudTableLayout({
  bottomOffset: 8
});
watchLoading(loading);
type Action = 'create' | 'send' | 'verify' | 'delete';
const writing = ref<{ action: Action; id: string }>();
const busy = computed(() => loading.value || loadingProfiles.value || Boolean(writing.value));
const canRead = computed(() => {
  const user = session.currentUser;
  if (!user || session.switching || !session.can('notifications.preferences.read')) return false;
  return user.tenantId === null ? user.scope === 'host'
    : isGuid(user.tenantId) && user.scope === 'tenant:' + user.tenantId.replaceAll('-', '').toLowerCase();
});
const pendingDeleteId = ref<string>();
const verificationCodes = ref<Record<string, string>>({});
const resendAvailableAt = ref<Record<string, string>>({});
const clockNow = ref(Date.now());
const errorMessage = ref<string>();
let resendClockTimer: ReturnType<typeof setInterval> | undefined;
const canUpdate = computed(() => canRead.value && session.can('notifications.preferences.update'));
const publishedProfiles = computed(() => profiles.value.filter(profile =>
  (profile.providerTypeKey === 'email.smtp'
    || profile.providerTypeKey === 'sms.aliyun'
    || profile.providerTypeKey === 'im.dingtalk'
    || profile.providerTypeKey === 'im.wecom')
  && profile.isEnabled
  && isGuid(profile.latestPublishedVersionId)
));
const availableProfiles = computed(() => {
  const used = new Set(endpoints.value.map(item => item.providerProfileVersionId));
  return publishedProfiles.value.filter(profile => !used.has(profile.latestPublishedVersionId!));
});
const selectedProfile = computed(() =>
  availableProfiles.value.find(profile =>
    profile.latestPublishedVersionId === registerForm.providerProfileVersionId)
);
const registerRules = computed<FormRules>(() => {
  const message = t('notificationPreferences.validationRequired');
  const requiredTextRule = {
    validator: (_rule: unknown, value: unknown, callback: (error?: Error) => void) => {
      if (typeof value !== 'string' || !value.trim()) {
        callback(new Error(message));
        return;
      }
      callback();
    },
    trigger: ['blur', 'change'] as const
  };
  return {
    providerProfileVersionId: [requiredTextRule],
    rawValue: [{
      validator: (_rule: unknown, value: unknown, callback: (error?: Error) => void) => {
        if (typeof value !== 'string' || !value.trim()) {
          callback(new Error(message));
          return;
        }
        if (!validAddress(value.trim())) {
          callback(new Error(t('notificationPreferences.invalidAddress')));
          return;
        }
        callback();
      },
      trigger: ['change', 'blur'] as const
    }]
  };
});
const selectedEndpointKind = computed(() => {
  switch (selectedProfile.value?.providerTypeKey) {
    case 'sms.aliyun':
      return 'sms';
    case 'im.dingtalk':
      return 'dingtalk';
    case 'im.wecom':
      return 'wecom';
    default:
      return 'email';
  }
});
const selectedEndpointInputTestId = computed(() => {
  switch (selectedEndpointKind.value) {
    case 'sms':
      return 'notification-preferences-phone';
    case 'dingtalk':
      return 'notification-preferences-dingtalk-user-id';
    case 'wecom':
      return 'notification-preferences-wecom-user-id';
    default:
      return 'notification-preferences-email';
  }
});
const selectedEndpointInputType = computed(() => {
  switch (selectedEndpointKind.value) {
    case 'sms':
      return 'tel';
    case 'dingtalk':
    case 'wecom':
      return 'text';
    default:
      return 'email';
  }
});
const selectedEndpointPlaceholder = computed(() => {
  switch (selectedEndpointKind.value) {
    case 'sms':
      return t('notificationPreferences.phonePlaceholder');
    case 'dingtalk':
      return t('notificationPreferences.dingtalkUserIdPlaceholder');
    case 'wecom':
      return t('notificationPreferences.wecomUserIdPlaceholder');
    default:
      return t('notificationPreferences.emailPlaceholder');
  }
});

const scope = useAuthorizedViewScope(session, resetView, load);
type RequestScope = NonNullable<ReturnType<typeof scope.begin>>;

watch(() => session.switching, switching => {
  scope.invalidate();
  if (!switching) void load();
}, { flush: 'sync' });
watch(() => registerForm.providerProfileVersionId, () => {
  // 地址只属于当前渠道配置，切换相同类型的配置也不能沿用。
  registerForm.rawValue = '';
  registerFormRef.value?.clearValidate(['rawValue']);
}, { flush: 'sync' });

function clearDrafts(): void {
  pendingDeleteId.value = undefined;
  verificationCodes.value = {};
  registerForm.providerProfileVersionId = '';
  registerForm.rawValue = '';
  registerFormRef.value?.clearValidate();
}

function resetView(): void {
  clearDrafts();
  endpoints.value = [];
  profiles.value = [];
  nextProfilePage.value = undefined;
  loadingProfiles.value = false;
  resendAvailableAt.value = {};
  stopClock();
  writing.value = undefined;
  loading.value = false;
  errorMessage.value = undefined;
}

function stopClock(): void {
  if (resendClockTimer !== undefined) clearInterval(resendClockTimer);
  resendClockTimer = undefined;
}

function updateClock(): void {
  clockNow.value = Date.now();
  if (!Object.keys(resendAvailableAt.value).some(isResendCooldown)) stopClock();
  else resendClockTimer ??= setInterval(updateClock, 1000);
}

function isOwned(row: RecipientEndpointResponse): boolean {
  return row.userId === session.currentUser?.id && isGuid(row.id) && isGuid(row.providerProfileVersionId);
}

/** 渠道目录按需续取。分页期间目录发生移动时拒绝重复行，不覆盖正在编辑的地址。 */
function appendProfiles(page: Awaited<ReturnType<typeof listNotificationProviderProfiles>>, target: number): void {
  const combined = [...profiles.value, ...page.items];
  if (page.page !== target || page.pageSize !== profilePageSize
    || new Set(combined.map(item => item.id)).size !== combined.length
    || (!page.items.length && combined.length < page.total)) {
    throw new Error('client.profile_page_mismatch');
  }
  profiles.value = combined;
  nextProfilePage.value = target * profilePageSize < page.total ? target + 1 : undefined;
  if (!selectedProfile.value) registerForm.providerProfileVersionId = availableProfiles.value[0]?.latestPublishedVersionId ?? '';
}

async function loadMoreProfiles(): Promise<void> {
  const target = nextProfilePage.value;
  if (!target || busy.value || !canUpdate.value) return;
  const request = scope.begin('notifications.provider_profiles.read');
  if (!request) return;
  pendingDeleteId.value = undefined;
  loadingProfiles.value = true;
  try {
    const page = await listNotificationProviderProfiles(target, profilePageSize, request.signal);
    if (request.current()) appendProfiles(page, target);
  } catch (error) {
    if (request.current()) showProblem(error, t('notificationPreferences.loadProfilesFailed'));
  } finally {
    if (request.current()) loadingProfiles.value = false;
    request.finish();
  }
}

/** 刷新后只采用当前会话的完整结果。保留仍在冷却中的端点，但不复用验证码或删除确认。 */
async function load(): Promise<void> {
  if (!canRead.value || busy.value) return;
  const request = scope.begin('notifications.preferences.read');
  if (!request) return;
  loading.value = true;
  errorMessage.value = undefined;
  clearDrafts();
  profiles.value = [];
  nextProfilePage.value = undefined;
  endpoints.value = [];
  try {
    const [page, items] = await Promise.all([
      session.can('notifications.provider_profiles.read')
        ? listNotificationProviderProfiles(1, profilePageSize, request.signal)
        : undefined,
      listMyRecipientEndpoints(request.signal)
    ]);
    if (!request.current()) return;
    if (items.some(item => !isOwned(item)) || new Set(items.map(item => item.id)).size !== items.length) {
      throw new Error('client.endpoint_list_mismatch');
    }
    endpoints.value = items;
    if (page) appendProfiles(page, 1);
    const pending = new Set(items.filter(endpointNeedsCodeVerification).map(item => item.id));
    for (const id of Object.keys(resendAvailableAt.value)) {
      if (!pending.has(id)) delete resendAvailableAt.value[id];
    }
    updateClock();
  } catch {
    if (request.current()) {
      endpoints.value = [];
      errorMessage.value = t('notificationPreferences.loadFailed');
    }
  } finally {
    if (request.current()) {
      loading.value = false;
      if (errorMessage.value) request.cancel();
      void nextTick(updateTableHeight);
    }
    request.finish();
  }
}

function validAddress(value: string): boolean {
  if (!value || value.length > 256 || /\p{Cc}/u.test(value)) return false;
  switch (selectedEndpointKind.value) {
    case 'sms': return /^1[3-9][0-9]{9}$/.test(value);
    case 'dingtalk':
    case 'wecom': return /^[a-zA-Z0-9][a-zA-Z0-9_-]{0,63}$/.test(value);
    default: return /^[^\s@<>]+@[^\s@<>]+$/.test(value);
  }
}

/** 从校验开始串行处理，旧会话的响应不能改动当前表单或弹出结果提示。 */
async function change(action: Action, id: string, success: string, work: (request: RequestScope) => Promise<boolean>): Promise<void> {
  if (!canUpdate.value || busy.value || errorMessage.value) return;
  const request = scope.begin('notifications.preferences.update');
  if (!request) return;
  pendingDeleteId.value = undefined;
  writing.value = { action, id };
  try {
    const done = await work(request);
    if (request.current() && done) showSuccess(success);
  } catch (error) {
    if (request.current()) showProblem(error, t('notificationPreferences.operationFailed'));
  } finally {
    if (request.current()) writing.value = undefined;
    request.finish();
  }
}

/** 只提交已校验的同一份草稿，不携带用户、租户或验证状态。 */
async function createEndpoint(): Promise<void> {
  const providerProfileVersionId = selectedProfile.value?.latestPublishedVersionId;
  if (!providerProfileVersionId) return;
  const endpointKindKey = selectedEndpointKind.value;
  const rawValue = registerForm.rawValue.trim();
  await change('create', providerProfileVersionId, t('notificationPreferences.createSuccess'), async request => {
    const valid = await registerFormRef.value?.validate().catch(() => false);
    if (!valid || !request.current() || selectedProfile.value?.latestPublishedVersionId !== providerProfileVersionId
      || rawValue !== registerForm.rawValue.trim() || !validAddress(rawValue)) return false;
    const created = await createMyRecipientEndpoint({ providerProfileVersionId, endpointKindKey, rawValue }, request.signal);
    if (!request.current()) return false;
    const status = endpointKindKey === 'sms' || endpointKindKey === 'email' ? 'pending' : 'verified';
    if (!isOwned(created) || created.providerProfileVersionId !== providerProfileVersionId
      || created.endpointKindKey !== endpointKindKey || created.verificationStatusKey !== status
      || endpoints.value.some(item => item.id === created.id)) throw new Error('client.endpoint_receipt_mismatch');
    endpoints.value = [created, ...endpoints.value];
    registerForm.providerProfileVersionId = availableProfiles.value[0]?.latestPublishedVersionId ?? '';
    return true;
  });
}

function isCurrent(row: RecipientEndpointResponse): boolean {
  return canUpdate.value && !busy.value && isOwned(row) && endpoints.value.includes(toRaw(row));
}

/** 只有同一次读取中的当前行可以二次确认删除；刷新、其他写操作或切换上下文均使确认失效。 */
async function removeEndpoint(row: RecipientEndpointResponse): Promise<void> {
  if (!isCurrent(row)) return;
  const id = row.id;
  if (pendingDeleteId.value !== id) {
    pendingDeleteId.value = id;
    return;
  }
  await change('delete', id, t('notificationPreferences.deleteSuccess'), async request => {
    await deleteMyRecipientEndpoint(id, request.signal);
    if (!request.current()) return false;
    endpoints.value = endpoints.value.filter(item => item.id !== id);
    delete verificationCodes.value[id];
    delete resendAvailableAt.value[id];
    updateClock();
    if (!selectedProfile.value) registerForm.providerProfileVersionId = availableProfiles.value[0]?.latestPublishedVersionId ?? '';
    return true;
  });
}

/** 计算指定端点距离允许重发还剩多少秒；未进入冷却时返回 0。 */
function resendRemainingSeconds(endpointId: string): number {
  const availableAt = resendAvailableAt.value[endpointId];
  if (!availableAt) {
    return 0;
  }
  const remaining = Math.ceil((Date.parse(availableAt) - clockNow.value) / 1000);
  return Math.max(0, remaining);
}

/** 发送按钮在冷却窗口内禁用，避免客户端绕过服务端 1 分钟限流。 */
function isResendCooldown(endpointId: string): boolean {
  return resendRemainingSeconds(endpointId) > 0;
}

/** 首次发送与冷却结束后的重发使用不同文案，冷却中展示倒计时。 */
function sendCodeLabel(endpointId: string): string {
  const remaining = resendRemainingSeconds(endpointId);
  if (remaining > 0) {
    return t('notificationPreferences.resendCountdown', { seconds: remaining });
  }
  return resendAvailableAt.value[endpointId]
    ? t('notificationPreferences.resendCode')
    : t('notificationPreferences.sendCode');
}

function validCode(id: string): boolean {
  return /^[0-9]{6}$/.test(verificationCodes.value[id]?.trim() ?? '');
}

async function sendVerification(row: RecipientEndpointResponse): Promise<void> {
  if (!isCurrent(row) || !endpointNeedsCodeVerification(row) || isResendCooldown(row.id)) return;
  const id = row.id;
  await change('send', id, t('notificationPreferences.sendCodeSuccess'), async request => {
    const response = await sendMyRecipientEndpointVerification(id, request.signal);
    if (!request.current()) return false;
    if (!Number.isFinite(Date.parse(response.resendAvailableAtUtc))) throw new Error('client.invalid_cooldown');
    delete verificationCodes.value[id];
    resendAvailableAt.value[id] = response.resendAvailableAtUtc;
    updateClock();
    return true;
  });
}

async function verifyEndpoint(row: RecipientEndpointResponse): Promise<void> {
  if (!isCurrent(row) || !endpointNeedsCodeVerification(row) || !validCode(row.id)) return;
  const id = row.id;
  const code = verificationCodes.value[id]!.trim();
  await change('verify', id, t('notificationPreferences.verifySuccess'), async request => {
    const verified = await verifyMyRecipientEndpoint(id, code, request.signal);
    if (!request.current()) return false;
    if (!isOwned(verified) || verified.id !== id || verified.providerProfileVersionId !== row.providerProfileVersionId
      || verified.endpointKindKey !== row.endpointKindKey || verified.verificationStatusKey !== 'verified') {
      throw new Error('client.endpoint_receipt_mismatch');
    }
    endpoints.value = endpoints.value.map(item => item.id === id ? verified : item);
    delete verificationCodes.value[id];
    delete resendAvailableAt.value[id];
    updateClock();
    return true;
  });
}

/** 将服务端稳定状态键映射为本地化文案，未知值保持可识别而不显示成功色。 */
function statusText(status: string): string {
  switch (status) {
    case 'pending':
      return t('notificationPreferences.status.pending');
    case 'verified':
      return t('notificationPreferences.status.verified');
    case 'failed':
      return t('notificationPreferences.status.failed');
    default:
      return status;
  }
}

/** 通过不可变 ProfileVersion 找到用户可识别的渠道配置名称。 */
function profileLabel(profileVersionId: string): string {
  return profiles.value.find(profile =>
    profile.latestPublishedVersionId === profileVersionId
  )?.profileKey ?? profileVersionId;
}

function endpointNeedsCodeVerification(endpoint: RecipientEndpointResponse): boolean {
  return endpoint.verificationStatusKey === 'pending'
    && (endpoint.endpointKindKey === 'email' || endpoint.endpointKindKey === 'sms');
}
</script>

<template>
  <section class="notification-preferences-view art-page-stack art-full-height">
    <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t('navigation.notificationRecipientEndpoints.title') }}</h1>
    <p class="art-sr-heading">{{ t('notificationPreferences.description') }}</p>

    <ElAlert
      v-if="errorMessage"
      type="error"
      :title="errorMessage"
      :closable="false"
      show-icon
      class="notification-preferences-error"
    />

    <div v-if="canRead" class="notification-preferences-layout art-split-layout">
      <ElCard class="notification-preferences-list art-table-card" shadow="never">
        <template #header>
          <div class="notification-preferences-list__header">
            <div>
              <h2>{{ t('notificationPreferences.endpointTitle') }}</h2>
              <p class="art-muted">{{ t('notificationPreferences.endpointHint') }}</p>
            </div>
            <ElButton :disabled="busy" :loading="loading" data-testid="notification-preferences-load" @click="load">
              {{ t('notificationPreferences.refresh') }}
            </ElButton>
          </div>
        </template>

        <div class="notification-preferences-notices">
          <ElAlert
            type="warning"
            :title="t('notificationPreferences.pendingWarning')"
            :closable="false"
            show-icon
          />
          <ElAlert
            type="info"
            :title="t('notificationPreferences.externalAuthNotice')"
            :closable="false"
            show-icon
          />
        </div>

        <div
          ref="tableMainRef"
          data-testid="notification-preferences-endpoint-list"
          class="art-crud-table-main notification-preferences-table-wrap"
        >
          <ElTable
            v-loading="loading"
            :data="endpoints"
            :height="tableHeight"
            class="notification-preferences-table"
            row-key="id"
            empty-text=""
          >
            <ElTableColumn :label="t('notificationPreferences.fieldEndpoint')" min-width="140">
              <template #default="{ row }">
                <strong translate="no">{{ row.maskedValue }}</strong>
              </template>
            </ElTableColumn>

            <ElTableColumn :label="t('notificationPreferences.profile')" min-width="120" show-overflow-tooltip>
              <template #default="{ row }">
                <span translate="no">{{ profileLabel(row.providerProfileVersionId) }}</span>
              </template>
            </ElTableColumn>

            <ElTableColumn :label="t('users.status')" width="100" align="center">
              <template #default="{ row }">
                <ElTag
                  size="small"
                  :type="row.verificationStatusKey === 'verified' ? 'success' : 'warning'"
                >
                  {{ statusText(row.verificationStatusKey) }}
                </ElTag>
              </template>
            </ElTableColumn>

            <ElTableColumn
              v-if="canUpdate"
              :label="t('notificationPreferences.actions')"
              min-width="320"
              class-name="notification-preferences-actions-col"
            >
              <template #default="{ row }">
                <div class="recipient-endpoint-actions">
                  <div
                    v-if="endpointNeedsCodeVerification(row as RecipientEndpointResponse)"
                    class="recipient-endpoint-verify"
                  >
                    <ElInput
                      v-model="verificationCodes[row.id]"
                      data-testid="notification-preferences-code"
                      maxlength="6"
                      :disabled="busy"
                      autocomplete="one-time-code"
                      :aria-label="t('notificationPreferences.codePlaceholder')"
                      inputmode="numeric"
                      :placeholder="t('notificationPreferences.codePlaceholder')"
                    />
                    <ElButton
                      :loading="writing?.action === 'send' && writing.id === row.id"
                      :disabled="busy || isResendCooldown(row.id)"
                      data-testid="notification-preferences-send-code"
                      @click="sendVerification(row as RecipientEndpointResponse)"
                    >
                      {{ sendCodeLabel(row.id) }}
                    </ElButton>
                    <ElButton
                      type="primary"
                      :loading="writing?.action === 'verify' && writing.id === row.id"
                      :disabled="busy || !validCode(row.id)"
                      data-testid="notification-preferences-verify"
                      @click="verifyEndpoint(row as RecipientEndpointResponse)"
                    >
                      {{ t('notificationPreferences.verifyCode') }}
                    </ElButton>
                  </div>
                  <ElButton
                    text
                    type="danger"
                    :loading="writing?.action === 'delete' && writing.id === row.id"
                    :disabled="busy"
                    data-testid="notification-preferences-delete"
                    @click="removeEndpoint(row as RecipientEndpointResponse)"
                  >
                    {{ pendingDeleteId === row.id
                      ? t('notificationPreferences.confirmDelete')
                      : t('notificationPreferences.delete') }}
                  </ElButton>
                </div>
              </template>
            </ElTableColumn>

            <template #empty>
              <p v-if="!loading && !errorMessage" class="art-empty-state">{{ t('notificationPreferences.empty') }}</p>
            </template>
          </ElTable>
        </div>
      </ElCard>

      <div v-if="canUpdate && !loading && !errorMessage" class="notification-preferences-side">
        <ElCard class="notification-preferences-register art-form-card" shadow="never">
          <template #header>
            <h2>{{ t('notificationPreferences.registerTitle') }}</h2>
          </template>

          <ElForm
            v-if="availableProfiles.length > 0"
            ref="registerFormRef"
            :model="registerForm"
            :disabled="busy"
            :rules="registerRules"
            label-position="top"
            class="notification-preferences-register__form"
            @submit.prevent
          >
            <ElFormItem prop="providerProfileVersionId" :label="t('notificationPreferences.profile')" required>
              <ElSelect
                v-model="registerForm.providerProfileVersionId"
                data-testid="notification-preferences-profile"
                :teleported="false"
              >
                <ElOption
                  v-for="profileItem in availableProfiles"
                  :key="profileItem.latestPublishedVersionId!"
                  :label="profileItem.profileKey"
                  :value="profileItem.latestPublishedVersionId!"
                />
              </ElSelect>
            </ElFormItem>
            <ElFormItem prop="rawValue" :label="t('notificationPreferences.fieldEndpoint')" required>
              <ElInput
                v-model="registerForm.rawValue"
                :data-testid="selectedEndpointInputTestId"
                :type="selectedEndpointInputType"
                :placeholder="selectedEndpointPlaceholder"
                @keyup.enter="createEndpoint"
              />
            </ElFormItem>
            <ElFormItem>
              <ElButton
                type="primary"
                :loading="writing?.action === 'create'"
                data-testid="notification-preferences-save"
                @click="createEndpoint"
              >
                {{ t('notificationPreferences.register') }}
              </ElButton>
            </ElFormItem>
          </ElForm>

          <ElAlert
            v-else-if="!nextProfilePage"
            data-testid="notification-preferences-no-profile"
            type="info"
            :title="t(publishedProfiles.length ? 'notificationPreferences.allRegistered' : 'notificationPreferences.noProfile')"
            :closable="false"
          />
          <ElButton v-if="nextProfilePage" :loading="loadingProfiles" :disabled="busy"
            data-testid="notification-preferences-more-profiles" @click="loadMoreProfiles">
            {{ t('notificationPreferences.moreProfiles') }}
          </ElButton>
        </ElCard>

      </div>
    </div>
  </section>
</template>

<style scoped>
.notification-preferences-view {
  min-height: 0;
}

.notification-preferences-error {
  margin-bottom: 0;
}

.notification-preferences-layout {
  display: flex;
  flex: 1;
  gap: 12px;
  min-height: 0;
}

.notification-preferences-list {
  flex: 1 1 0;
  display: flex;
  flex-direction: column;
  min-width: 0;
  min-height: 0;
}

.notification-preferences-list :deep(.el-card__body) {
  display: flex;
  flex: 1;
  flex-direction: column;
  gap: 12px;
  min-height: 0;
  padding-top: 0;
}

.notification-preferences-list :deep(.el-card__header) {
  padding: 12px 16px;
}

.notification-preferences-list__header {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
}

.notification-preferences-list__header h2 {
  margin: 0;
  font-size: 16px;
  font-weight: 600;
}

.notification-preferences-list__header p {
  margin: 4px 0 0;
  font-size: 12px;
}

.notification-preferences-notices {
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.notification-preferences-notices :deep(.el-alert) {
  padding: 8px 12px;
}

.notification-preferences-table-wrap {
  flex: 1;
  min-height: 200px;
}

.notification-preferences-table {
  width: 100%;
}

.recipient-endpoint-actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}

.recipient-endpoint-verify {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}

.recipient-endpoint-verify .el-input {
  width: 120px;
}

.notification-preferences-side {
  flex: 0 0 320px;
  display: flex;
  flex-direction: column;
  gap: 12px;
  min-width: 280px;
  max-width: 380px;
}

.notification-preferences-register :deep(.el-card__header),
.notification-preferences-policy :deep(.el-card__header) {
  padding: 12px 16px;
}

.notification-preferences-register :deep(.el-card__header) h2,
.notification-preferences-policy :deep(.el-card__header) h2 {
  margin: 0;
  font-size: 16px;
  font-weight: 600;
}

.notification-preferences-register :deep(.el-card__body) {
  padding: 12px 16px 16px;
}

.notification-preferences-register__form :deep(.el-form-item) {
  margin-bottom: 18px;
}

.notification-preferences-register__form :deep(.el-form-item:last-child) {
  margin-bottom: 0;
}

.notification-preferences-policy :deep(.el-card__body) {
  padding: 12px 16px 16px;
}

.notification-preferences-policy p {
  margin: 0;
  font-size: 13px;
  line-height: 1.5;
}

@media (max-width: 960px) {
  .notification-preferences-layout {
    flex-direction: column;
    overflow-y: auto;
  }

  .notification-preferences-list {
    flex: none;
  }

  .notification-preferences-table-wrap {
    flex: none;
    height: 240px;
  }

  .notification-preferences-side {
    min-width: 0;
    flex: none;
    max-width: none;
    width: 100%;
  }
}
</style>
