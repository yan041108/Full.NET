<script setup lang="ts">
import { computed, reactive, ref, shallowRef, toRaw, watch } from 'vue';
import {
  ElButton,
  ElCard,
  ElCheckbox,
  ElForm,
  ElFormItem,
  ElInput,
  ElOption,
  ElPagination,
  ElSelect,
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
  type NotificationBindingResponse,
  type NotificationBindingTargetInput,
  type NotificationProviderProfileResponse
} from '@fullnet/client-contracts';
import { useAuthorizedViewScope } from '../composables/useAuthorizedViewScope';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';
import { bindingBody, matchesPublication, readBindingDraft, stableKey, validBinding, validCondition, validTargets } from './notificationBindingDraft';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import PermissionGate from '../components/PermissionGate.vue';
import { useArtPagedTableInCard } from '../framework/art-design/composables/useArtPagedTableInCard';
import {
  createNotificationBinding,
  listNotificationBindings,
  listNotificationProviderProfiles,
  publishNotificationBinding,
  updateNotificationBinding
} from '../api/notification-platform';

/** FanOut 必须显式列出目标并确认；Enabled Profile 不会自动进入扇出列表。 */
const session = useSessionStore();
const { t } = useAdminI18n();
const items = shallowRef<NotificationBindingResponse[]>([]);
const profiles = ref<NotificationProviderProfileResponse[]>([]);
const page = ref(1);
const pageSize = 20;
const total = ref(0);
const nextProfilePage = ref<number>();
const loadingProfiles = ref(false);
const selected = shallowRef<NotificationBindingResponse>();
const savedBody = ref('');
const editorFormRef = ref<FormInstance>();
const editorForm = reactive({
  bindingKey: '',
  dispatchModeKey: 'single',
  producerKey: '',
  sceneKey: '',
  channelKey: '',
  targets: [] as NotificationBindingTargetInput[],
  fanOutAck: false
});
const targetProfileKey = ref('');
const loading = ref(false);
const { tableMainRef, tableHeight, syncTableLayout } = useArtPagedTableInCard(loading);
const changing = ref(false);
const problem = ref<FullNetProblemDetails>();
const stale = ref(false);
const canRead = computed(() => {
  const user = session.currentUser;
  if (!user || session.switching || !session.can('notifications.bindings.read')) return false;
  return user.tenantId === null ? user.scope === 'host'
    : isGuid(user.tenantId) && user.scope === 'tenant:' + user.tenantId.replaceAll('-', '').toLowerCase();
});
const canCreate = computed(() => canRead.value && session.can('notifications.bindings.create'));
const canUpdate = computed(() => canRead.value && session.can('notifications.bindings.update'));
const canPublish = computed(() => canRead.value && session.can('notifications.bindings.publish'));
const canListProfiles = computed(() => (canCreate.value || canUpdate.value) && session.can('notifications.provider_profiles.read'));
const isFanOut = computed(() => editorForm.dispatchModeKey === 'fan_out');
const isMatch = computed(() => editorForm.dispatchModeKey === 'match');
const busy = computed(() => loading.value || changing.value);
const showForm = computed(() => !loading.value && !problem.value &&
  (selected.value ? (canUpdate.value || canPublish.value) : canCreate.value));
const editable = computed(() => !stale.value && (selected.value ? canUpdate.value : canCreate.value));
const dirty = computed(() => !!selected.value && JSON.stringify(bindingBody(editorForm)) !== savedBody.value);
const publishReady = computed(() => canPublish.value && !!selected.value && !busy.value && !stale.value && !dirty.value
  && (!isFanOut.value || editorForm.fanOutAck) && (!isMatch.value || editorForm.targets.every(validCondition))
  && (editorForm.dispatchModeKey !== 'single' || editorForm.targets.length === 1));
const scope = useAuthorizedViewScope(session, resetView, load);
type ScopedRequest = NonNullable<ReturnType<typeof scope.begin>>;
let profileRequest: ScopedRequest | undefined;

watch(() => session.switching, switching => {
  scope.invalidate();
  if (!switching) void load();
}, { flush: 'sync' });

// 扇出确认只覆盖当前路由和明确列出的目标，任何改动均需重新确认。
watch(() => JSON.stringify(bindingBody(editorForm)), () => { editorForm.fanOutAck = false; }, { flush: 'sync' });
const editorRules = computed<FormRules>(() => {
  const requiredMessage = t('notificationBindings.validationRequired');
  const requiredTextRule = {
    validator: (_rule: unknown, value: unknown, callback: (error?: Error) => void) => {
      if (typeof value !== 'string' || !value.trim()) {
        callback(new Error(requiredMessage));
        return;
      }
      callback();
    },
    trigger: ['blur', 'change'] as const
  };
  const rules: FormRules = {
    dispatchModeKey: [requiredTextRule],
    producerKey: [requiredTextRule],
    sceneKey: [requiredTextRule],
    channelKey: [requiredTextRule],
    targets: [
      {
        validator: (_rule: unknown, value: unknown, callback: (error?: Error) => void) => {
          if (!Array.isArray(value) || value.length === 0) {
            callback(new Error(t('notificationBindings.validationTargetsRequired')));
            return;
          }
          if (!validTargets(editorForm.targets) || (editorForm.dispatchModeKey === 'single' && value.length !== 1)) {
            callback(new Error(t('notificationBindings.validationTargetCount')));
            return;
          }
          if (isMatch.value && editorForm.targets.some(item => !validCondition(item))) {
            callback(new Error(t('notificationBindings.validationCondition')));
            return;
          }
          callback();
        },
        trigger: 'change' as const
      }
    ],
    fanOutAck: [
      {
        validator: (_rule: unknown, value: unknown, callback: (error?: Error) => void) => {
          if (editorForm.dispatchModeKey !== 'fan_out') {
            callback();
            return;
          }
          if (value !== true) {
            callback(new Error(t('notificationBindings.validationFanOutAck')));
            return;
          }
          callback();
        },
        trigger: 'change' as const
      }
    ]
  };
  if (!selected.value) {
    rules.bindingKey = [requiredTextRule];
  }
  return rules;
});

function resetView(): void {
  resetCreateForm();
  items.value = [];
  profiles.value = [];
  profileRequest = undefined;
  nextProfilePage.value = undefined;
  page.value = 1;
  total.value = 0;
  loading.value = changing.value = loadingProfiles.value = false;
  problem.value = undefined;
}

/** 读取渠道目录需要独立权限。目录故障不应阻止查看或发布已保存的路由。 */
async function loadProfiles(target: number): Promise<void> {
  if (!canListProfiles.value || loadingProfiles.value) return;
  const request = scope.begin('notifications.provider_profiles.read');
  if (!request) return;
  profileRequest = request;
  loadingProfiles.value = true;
  try {
    const result = await listNotificationProviderProfiles(target, 100, request.signal);
    if (!request.current()) return;
    const combined = [...profiles.value, ...result.items];
    if (result.page !== target || result.pageSize !== 100
      || new Set(combined.map(profile => profile.profileKey)).size !== combined.length
      || (!result.items.length && combined.length < result.total)) throw new Error('client.binding_profiles_mismatch');
    profiles.value = combined;
    nextProfilePage.value = target * 100 < result.total ? target + 1 : undefined;
  } catch (error) {
    if (request.current()) {
      nextProfilePage.value = target;
      showProblem(error, t('notificationBindings.profilesFailed'));
    }
  } finally {
    if (request.current()) loadingProfiles.value = false;
    request.finish();
  }
}

async function load(target = page.value, saved?: NotificationBindingResponse): Promise<void> {
  if (!canRead.value || busy.value) return;
  const request = scope.begin('notifications.bindings.read');
  if (!request) return;
  loading.value = true;
  problem.value = undefined;
  items.value = [];
  resetCreateForm();
  if (!saved) {
    profileRequest?.cancel();
    loadingProfiles.value = false;
    profiles.value = [];
    nextProfilePage.value = undefined;
    void loadProfiles(1);
  }
  try {
    const result = await listNotificationBindings(target, pageSize, request.signal);
    if (!request.current()) return;
    if (result.page !== target || result.pageSize !== pageSize || result.items.some(row => !validBinding(row))
      || new Set(result.items.map(row => row.id)).size !== result.items.length) {
      throw new Error('client.binding_list_mismatch');
    }
    items.value = result.items;
    page.value = target;
    total.value = result.total;
    // 写后只重新选中刚确认过的版本；并发更新和跨页不会替旧草稿换上新版本。
    if (saved && (canUpdate.value || canPublish.value)) {
      const row = result.items.find(item => item.id === saved.id);
      if (row && row.version === saved.version && row.bindingKey === saved.bindingKey
        && row.draftJson === saved.draftJson && row.draftDispatchModeKey === saved.draftDispatchModeKey) applySelection(row);
    }
  } catch (error) {
    if (!request.current()) return;
    page.value = 1;
    total.value = 0;
    problem.value = toProblem(error, 'notificationBindings.loadFailed');
  } finally {
    if (request.current()) {
      loading.value = false;
      void syncTableLayout();
    }
    request.finish();
  }
}

function selectItem(item: NotificationBindingResponse): void {
  if (busy.value || !(canUpdate.value || canPublish.value) || !items.value.includes(toRaw(item))) return;
  applySelection(toRaw(item));
}

function applySelection(item: NotificationBindingResponse): void {
  resetCreateForm();
  const draft = readBindingDraft(item);
  if (!draft) {
    showWarning(t('notificationBindings.invalidDraft'));
    return;
  }
  selected.value = item;
  editorForm.bindingKey = item.bindingKey;
  Object.assign(editorForm, draft);
  initializeConditions();
  savedBody.value = JSON.stringify(bindingBody(editorForm));
  clearEditorValidation();
}

function resetCreateForm(): void {
  selected.value = undefined;
  savedBody.value = '';
  stale.value = false;
  editorForm.bindingKey = '';
  editorForm.dispatchModeKey = 'single';
  editorForm.producerKey = '';
  editorForm.sceneKey = '';
  editorForm.channelKey = '';
  editorForm.targets = [];
  editorForm.fanOutAck = false;
  targetProfileKey.value = '';
  clearEditorValidation();
}

function onDispatchModeChange(): void {
  editorForm.fanOutAck = false;
  initializeConditions();
  editorFormRef.value?.clearValidate(['fanOutAck']);
}

/** 条件只引用声明过的模板参数和常量；页面不接受表达式或脚本。 */
function initializeConditions(): void {
  if (!isMatch.value) {
    editorForm.targets = editorForm.targets.map(({ profileKey, order }) => ({ profileKey, order }));
    return;
  }
  editorForm.targets = editorForm.targets.map(item => item.condition ? item
    : { ...item, condition: { parameterName: '', operatorKey: 'equals', expectedValue: '' } });
}

function passesEditorValidation(): boolean {
  if (![editorForm.bindingKey, editorForm.producerKey, editorForm.sceneKey, editorForm.channelKey].every(stableKey)
    || !['single', 'match', 'failover', 'fan_out'].includes(editorForm.dispatchModeKey)
    || !validTargets(editorForm.targets) || (editorForm.dispatchModeKey === 'single' && editorForm.targets.length !== 1)) return false;
  if (isMatch.value && editorForm.targets.some(item => !validCondition(item))) return false;
  if (editorForm.dispatchModeKey === 'fan_out' && !editorForm.fanOutAck) {
    return false;
  }
  return true;
}

async function validateEditorForm(request: ScopedRequest): Promise<boolean> {
  const form = editorFormRef.value;
  if (!form) return false;
  const valid = await form.validate().catch(() => false);
  if (!request.current()) return false;
  if (!valid || !passesEditorValidation()) {
    showWarning(t('notificationBindings.invalidForm'));
    return false;
  }
  return true;
}

function clearEditorValidation(): void {
  editorFormRef.value?.clearValidate();
}

function addTarget(): void {
  const profileKey = targetProfileKey.value.trim();
  if (busy.value || !editable.value || !canListProfiles.value || !profiles.value.some(item => item.profileKey === profileKey)
    || editorForm.targets.length >= 16 || !profileKey || editorForm.targets.some(item => item.profileKey === profileKey)) {
    return;
  }
  editorForm.targets = [...editorForm.targets, { profileKey, order: 0 }]
    .map((target, index) => ({ ...target, order: index + 1 }));
  initializeConditions();
  targetProfileKey.value = '';
  void editorFormRef.value?.validateField('targets').catch(() => undefined);
}

function removeTarget(profileKey: string): void {
  if (busy.value || !editable.value) return;
  editorForm.targets = editorForm.targets
    .filter(item => item.profileKey !== profileKey)
    .map((item, index) => ({ ...item, order: index + 1 }));
  void editorFormRef.value?.validateField('targets').catch(() => undefined);
}

type Operation = 'create' | 'update' | 'publish';

/** 发布只引用服务端已保存版本。表单校验和写入共用同一会话与操作锁。 */
async function submit(action: Operation): Promise<void> {
  const current = selected.value;
  if (busy.value || !showForm.value || stale.value || (current && !items.value.includes(current))) return;
  if (action === 'publish' && !publishReady.value) return;
  if (action === 'create' && (current || !canCreate.value)) return;
  if (action === 'update' && (!current || !canUpdate.value)) return;
  const permission = action === 'create' ? 'notifications.bindings.create'
    : action === 'update' ? 'notifications.bindings.update' : 'notifications.bindings.publish';
  const request = scope.begin(permission);
  if (!request) return;
  const key = editorForm.bindingKey.trim();
  const body = bindingBody(editorForm);
  const snapshot = JSON.stringify(body);
  changing.value = true;
  let saved: NotificationBindingResponse | undefined;
  try {
    if (action !== 'publish' && !(await validateEditorForm(request))) return;
    if (!request.current() || current !== selected.value || key !== editorForm.bindingKey.trim()
      || snapshot !== JSON.stringify(bindingBody(editorForm)) || (isFanOut.value && !editorForm.fanOutAck)) return;
    const result = !current
      ? await createNotificationBinding({ bindingKey: key, ...body }, request.signal)
      : action === 'publish'
        ? await publishNotificationBinding(current.id, current.version, request.signal)
        : await updateNotificationBinding(current.id, { ...body, version: current.version }, request.signal);
    if (!request.current()) return;
    const draft = readBindingDraft(result);
    if (!validBinding(result) || result.bindingKey !== key || !draft || JSON.stringify(bindingBody(draft)) !== snapshot
      || (current && (result.id !== current.id || result.version <= current.version))
      || (current && action === 'update' && result.draftRevision <= current.draftRevision)
      || (current && action === 'publish' && (result.draftRevision !== current.draftRevision || !matchesPublication(result, body)))) {
      stale.value = true;
      throw new Error('client.binding_receipt_mismatch');
    }
    saved = result;
    showSuccess(t(action === 'create' ? 'notificationBindings.createSuccess'
      : action === 'publish' ? 'notificationBindings.publishSuccess' : 'notificationBindings.saveSuccess'));
  } catch (error) {
    if (!request.current()) return;
    if (current && isFullNetProblemDetails(error) && (error.code === 'notifications.binding_concurrency_conflict'
      || error.code === 'notifications.binding_not_found')) stale.value = true;
    showProblem(error, t('notificationBindings.operationFailed'));
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
  if (saved && request.current()) await load(current ? page.value : 1, saved);
}

function modeLabel(modeKey: string): string {
  switch (modeKey) {
    case 'single':
      return t('notificationBindings.modeSingle');
    case 'fan_out':
      return t('notificationBindings.modeFanOut');
    case 'failover':
      return t('notificationBindings.modeFailover');
    case 'match':
      return t('notificationBindings.modeMatch');
    default:
      return modeKey;
  }
}

function publishStateLabel(item: NotificationBindingResponse): string {
  if (!item.latestPublishedVersionId) return t('notificationTemplates.draftState');
  const label = t('notificationTemplates.publishedState');
  return item.latestPublishedVersionNumber == null ? label : label + ' v' + item.latestPublishedVersionNumber;
}

function toProblem(
  error: unknown,
  fallbackCode: 'notificationBindings.loadFailed' | 'notificationBindings.operationFailed'
    = 'notificationBindings.operationFailed'
): FullNetProblemDetails {
  return isFullNetProblemDetails(error)
    ? error
    : { status: 500, code: fallbackCode, title: t(fallbackCode) };
}
</script>

<template>
  <section class="notification-bindings-view art-page-stack art-full-height" :aria-busy="loading">
    <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t('notificationBindings.title') }}</h1>
    <p class="art-sr-heading">{{ t('notificationBindings.description') }}</p>

    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
    </div>

    <div
      v-if="canRead"
      class="notification-bindings-layout art-split-layout"
      :class="{ 'is-list-only': !showForm }"
    >
      <ElCard class="notification-bindings-list art-table-card" shadow="never">
        <template #header>
          <div class="notification-bindings-list__header">
            <h2>{{ t('notificationBindings.listTitle') }}</h2>
            <ElButton size="small" :loading="loading" :disabled="busy" data-testid="notification-bindings-refresh" @click="load()">
              {{ t('notificationPreferences.refresh') }}
            </ElButton>
            <PermissionGate code="notifications.bindings.create">
              <ElButton plain size="small" :disabled="busy || !!problem" data-testid="notification-bindings-reset" @click="resetCreateForm">
                {{ t('notificationBindings.reset') }}
              </ElButton>
            </PermissionGate>
          </div>
        </template>

        <div ref="tableMainRef" class="art-crud-table-main">
        <ElTable
          v-loading="loading"
          :data="items"
          :height="tableHeight"
          class="notification-bindings-table"
          highlight-current-row
          row-key="id"
          empty-text=""
          @row-click="selectItem"
        >
          <ElTableColumn :label="t('notificationBindings.fieldKey')" min-width="180" show-overflow-tooltip>
            <template #default="{ row }">
              <button
                type="button"
                :disabled="busy || !(canUpdate || canPublish)"
                class="notification-bindings-table__key"
                data-testid="notification-bindings-load"
                translate="no"
                @click.stop="selectItem(row as NotificationBindingResponse)"
              >
                {{ row.bindingKey }}
              </button>
            </template>
          </ElTableColumn>

          <ElTableColumn :label="t('notificationBindings.fieldMode')" min-width="140">
            <template #default="{ row }">
              {{ modeLabel(row.draftDispatchModeKey) }}
            </template>
          </ElTableColumn>

          <ElTableColumn :label="t('users.status')" width="120" align="center">
            <template #default="{ row }">
              <ElTag
                size="small"
                :type="!row.latestPublishedVersionId ? 'info' : 'success'"
              >
                {{ publishStateLabel(row as NotificationBindingResponse) }}
              </ElTag>
            </template>
          </ElTableColumn>

          <template #empty>
            <p v-if="!loading && !problem" class="art-empty-state">{{ t('notificationBindings.emptyList') }}</p>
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
          :disabled="busy"
          @current-change="load"
        />
        </div>
      </ElCard>

      <ElCard v-if="showForm" class="notification-bindings-editor art-form-card" shadow="never" :aria-busy="changing">
        <template #header>
          <h2>{{ selected ? t('notificationBindings.editTitle') : t('notificationBindings.createTitle') }}</h2>
        </template>

        <ElForm
          ref="editorFormRef"
          :model="editorForm"
          :rules="editorRules"
          :disabled="busy || stale"
          label-position="top"
          class="notification-bindings-editor__grid"
          @submit.prevent
        >
          <ElFormItem
            v-if="selected"
            :label="t('notificationBindings.fieldKey')"
          >
            <ElInput
              v-model="editorForm.bindingKey"
              data-testid="notification-bindings-key"
              disabled
              maxlength="128"
            />
          </ElFormItem>
          <ElFormItem
            v-else
            prop="bindingKey"
            :label="t('notificationBindings.fieldKey')"
            required
          >
            <ElInput v-model="editorForm.bindingKey" data-testid="notification-bindings-key" maxlength="128" />
          </ElFormItem>
          <ElFormItem prop="dispatchModeKey" :label="t('notificationBindings.fieldMode')" required>
            <ElSelect
              v-model="editorForm.dispatchModeKey" :disabled="busy || !editable"
              data-testid="notification-bindings-mode"
              :teleported="false"
              @change="onDispatchModeChange"
            >
              <ElOption :label="t('notificationBindings.modeSingle')" value="single" />
              <ElOption :label="t('notificationBindings.modeFanOut')" value="fan_out" />
              <ElOption :label="t('notificationBindings.modeFailover')" value="failover" />
              <ElOption :label="t('notificationBindings.modeMatch')" value="match" />
            </ElSelect>
          </ElFormItem>
          <ElFormItem prop="producerKey" :label="t('notificationBindings.fieldProducer')" required>
            <ElInput v-model="editorForm.producerKey" :disabled="busy || !editable" data-testid="notification-bindings-producer" maxlength="128" />
          </ElFormItem>
          <ElFormItem prop="sceneKey" :label="t('notificationBindings.fieldScene')" required>
            <ElInput v-model="editorForm.sceneKey" :disabled="busy || !editable" data-testid="notification-bindings-scene" maxlength="128" />
          </ElFormItem>
          <ElFormItem prop="channelKey" :label="t('notificationBindings.fieldChannel')" required>
            <ElInput v-model="editorForm.channelKey" :disabled="busy || !editable" data-testid="notification-bindings-channel" maxlength="64" />
          </ElFormItem>

          <p class="notification-bindings-editor__full notification-bindings-editor__hint art-muted">
            {{ t('notificationBindings.modeHint') }}
          </p>

          <ElFormItem
            class="notification-bindings-editor__full notification-bindings-targets"
            prop="targets"
            :label="t('notificationBindings.addTarget')"
            required
          >
            <div v-if="editable && canListProfiles" class="notification-bindings-targets__row">
              <ElSelect
                v-model="targetProfileKey"
                data-testid="notification-bindings-target"
                :teleported="false"
                clearable
                filterable
              >
                <ElOption
                  v-for="item in profiles"
                  :key="item.id"
                  :label="item.profileKey"
                  :value="item.profileKey"
                />
              </ElSelect>
              <ElButton :disabled="busy || !targetProfileKey || editorForm.targets.length >= 16" data-testid="notification-bindings-target-add" @click="addTarget">
                {{ t('notificationBindings.addTarget') }}
              </ElButton>
            </div>
            <ElButton v-if="editable && canListProfiles && nextProfilePage" :loading="loadingProfiles"
              data-testid="notification-bindings-more-profiles" @click="loadProfiles(nextProfilePage)">
              {{ t('notificationBindings.moreProfiles') }}
            </ElButton>
            <p v-if="editable && !canListProfiles" class="art-muted">{{ t('notificationBindings.profilesDenied') }}</p>
            <ul v-if="editorForm.targets.length" class="notification-bindings-target-list">
              <li v-for="item in editorForm.targets" :key="item.profileKey">
                <span translate="no">{{ item.order }}. {{ item.profileKey }}</span>
                <ElButton v-if="editable" link data-testid="notification-bindings-target-remove" @click="removeTarget(item.profileKey)">
                  {{ t('notificationBindings.removeTarget') }}
                </ElButton>
                <div v-if="isMatch && item.condition" class="notification-bindings-condition">
                  <ElInput v-model="item.condition.parameterName" :disabled="busy || !editable" :aria-label="t('notificationBindings.conditionParameter')"
                    :placeholder="t('notificationBindings.conditionParameter')" maxlength="32" data-testid="notification-condition-parameter" />
                  <ElSelect v-model="item.condition.operatorKey" :disabled="busy || !editable" :aria-label="t('notificationBindings.conditionOperator')"
                    :teleported="false" data-testid="notification-condition-operator">
                    <ElOption :label="t('notificationBindings.conditionEquals')" value="equals" />
                    <ElOption :label="t('notificationBindings.conditionNotEquals')" value="not_equals" />
                    <ElOption :label="t('notificationBindings.conditionExists')" value="exists" />
                  </ElSelect>
                  <ElInput v-if="item.condition.operatorKey !== 'exists'" v-model="item.condition.expectedValue" :disabled="busy || !editable"
                    :aria-label="t('notificationBindings.conditionValue')" :placeholder="t('notificationBindings.conditionValue')"
                    maxlength="256" data-testid="notification-condition-value" />
                </div>
              </li>
            </ul>
            <p v-if="isMatch" class="art-muted">{{ t('notificationBindings.conditionHint') }}</p>
          </ElFormItem>

          <div
            v-if="isFanOut"
            class="notification-bindings-editor__full art-inline-alert"
            data-testid="notification-bindings-fanout"
          >
            <p>{{ t('notificationBindings.fanOutWarning') }}</p>
            <ElFormItem prop="fanOutAck" required class="notification-bindings-fanout-ack">
              <ElCheckbox v-model="editorForm.fanOutAck" data-testid="notification-bindings-fanout-ack">
                {{ t('notificationBindings.fanOutAck') }}
              </ElCheckbox>
            </ElFormItem>
          </div>

          <p v-if="stale" role="alert" class="notification-bindings-editor__full">{{ t('notificationBindings.stale') }}</p>
          <p v-else-if="dirty && canPublish" class="notification-bindings-editor__full art-muted" role="status">
            {{ t('notificationBindings.unsaved') }}
          </p>
          <div class="notification-bindings-editor__full art-form-actions">
            <PermissionGate code="notifications.bindings.create">
              <ElButton
                v-if="!selected"
                data-testid="notification-bindings-create"
                type="primary"
                :disabled="busy || !editable"
                @click="submit('create')"
              >
                {{ t('notificationBindings.create') }}
              </ElButton>
            </PermissionGate>
            <PermissionGate code="notifications.bindings.update">
              <ElButton
                v-if="selected"
                data-testid="notification-bindings-save"
                type="primary"
                :disabled="busy || !editable"
                @click="submit('update')"
              >
                {{ t('notificationBindings.save') }}
              </ElButton>
            </PermissionGate>
            <PermissionGate code="notifications.bindings.publish">
              <ElButton
                v-if="selected"
                data-testid="notification-bindings-publish"
                :disabled="!publishReady"
                @click="submit('publish')"
              >
                {{ t('notificationBindings.publish') }}
              </ElButton>
            </PermissionGate>
            <ElButton v-if="canCreate" plain data-testid="notification-bindings-reset-form" @click="resetCreateForm">
              {{ t('notificationBindings.reset') }}
            </ElButton>
          </div>
        </ElForm>
      </ElCard>
    </div>
  </section>
</template>

<style scoped>
.notification-bindings-view {
  min-height: 0;
}

.notification-bindings-layout {
  display: flex;
  flex: 1;
  gap: 12px;
  min-height: 0;
}

.notification-bindings-layout.is-list-only .notification-bindings-list {
  flex: 1;
}

.notification-bindings-list {
  flex: 1 1 0;
  display: flex;
  flex-direction: column;
  min-width: 0;
  min-height: 0;
}

.notification-bindings-list :deep(.el-card__body) {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-height: 0;
  padding-top: 0;
}

.notification-bindings-list :deep(.el-card__header) {
  padding: 12px 16px;
}

.notification-bindings-list__header {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 12px;
}

.notification-bindings-list__header h2 {
  margin: 0;
  margin-right: auto;
  font-size: 16px;
  font-weight: 600;
}

.notification-bindings-table {
  flex: 1;
  min-height: 200px;
}

.notification-bindings-table :deep(.el-table__row) {
  cursor: pointer;
}

.notification-bindings-table__key {
  padding: 0;
  border: none;
  background: none;
  color: var(--el-color-primary);
  font: inherit;
  text-align: left;
  cursor: pointer;
}

.notification-bindings-list__pagination {
  display: flex;
  justify-content: flex-end;
  padding-top: 12px;
}

.notification-bindings-editor {
  flex: 1 1 0;
  min-width: 0;
  min-height: 0;
  overflow: auto;
}

.notification-bindings-editor :deep(.el-card__header) {
  padding: 12px 16px;
}

.notification-bindings-editor :deep(.el-card__body) {
  padding: 12px 16px 16px;
}

.notification-bindings-editor__grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 10px 12px;
  align-items: start;
}

.notification-bindings-editor__grid :deep(.el-form-item) {
  margin-bottom: 0;
}

.notification-bindings-editor__grid :deep(.el-form-item__error) {
  position: static;
  width: 100%;
  line-height: 1.4;
}

.notification-bindings-editor__grid :deep(.el-form-item__label) {
  padding-bottom: 4px;
  line-height: 1.3;
}

.notification-bindings-editor__full {
  grid-column: 1 / -1;
}

.notification-bindings-targets :deep(.el-form-item__content) {
  width: 100%;
}

.notification-bindings-fanout-ack {
  margin-bottom: 0;
}

.notification-bindings-fanout-ack :deep(.el-form-item__content) {
  margin-left: 0 !important;
}

.notification-bindings-editor__hint {
  margin: 0;
  font-size: 12px;
  line-height: 1.5;
}

.notification-bindings-targets__row {
  display: flex;
  flex-direction: row;
  align-items: center;
  gap: 8px;
  width: 100%;
}

.notification-bindings-targets__row :deep(.el-select) {
  flex: 1;
  min-width: 0;
}

.notification-bindings-targets__row .el-button {
  flex-shrink: 0;
}

.notification-bindings-target-list {
  margin: 10px 0 0;
  padding: 0;
  list-style: none;
}

.notification-bindings-target-list li {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  padding: 4px 0;
  border-bottom: 1px solid var(--el-border-color-lighter);
}

.notification-bindings-condition {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 8px;
  width: 100%;
}

@media (max-width: 768px) {
  .notification-bindings-layout { flex-direction: column; overflow-y: auto; }
  .notification-bindings-list { width: 100%; flex: none; height: 360px; }
  .notification-bindings-layout:not(.is-list-only) .notification-bindings-editor { flex: none; overflow: visible; }
  .notification-bindings-editor__grid .art-form-actions { flex-wrap: wrap; }
  .notification-bindings-fanout-ack :deep(.el-checkbox) { white-space: normal; height: auto; }
  .notification-bindings-editor__grid { grid-template-columns: 1fr; }
  .notification-bindings-condition { grid-template-columns: 1fr; }
}

.notification-bindings-editor__grid .art-form-actions {
  margin-top: 4px;
  gap: 8px;
}
</style>
