<script setup lang="ts">
import { computed, reactive, ref, shallowRef, toRaw, watch } from 'vue';
import {
  ElButton,
  ElCard,
  ElCheckbox,
  ElInput,
  ElMessageBox,
  ElForm,
  ElFormItem,
  ElTable,
  ElTableColumn,
  ElOption,
  ElPagination,
  ElSelect,
  ElTag
} from 'element-plus';
import {
  isFullNetProblemDetails,
  isGuid,
  type FullNetProblemDetails,
  type NotificationProviderProfileResponse,
  type NotificationProviderTypeDescriptor
} from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { useAuthorizedViewScope } from '../composables/useAuthorizedViewScope';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';
import { useArtPagedTableInCard } from '../framework/art-design/composables/useArtPagedTableInCard';
import PermissionGate from '../components/PermissionGate.vue';
import {
  buildNonSecretConfig,
  createNotificationProviderProfile,
  disableNotificationProviderProfile,
  enableNotificationProviderProfile,
  listNotificationProviderProfiles,
  listNotificationProviderTypes,
  parseNonSecretConfigJson,
  publishNotificationProviderProfile,
  updateNotificationProviderProfile
} from '../api/notification-platform';

type Profile = NotificationProviderProfileResponse;
type Action = 'create' | 'update' | 'publish' | 'enable' | 'disable';
const session = useSessionStore();
const { t } = useAdminI18n();
const types = shallowRef<NotificationProviderTypeDescriptor[]>([]);
const items = shallowRef<Profile[]>([]);
const page = ref(1);
const pageSize = 20;
const total = ref(0);
const selected = shallowRef<Profile>();
const form = reactive({
  profileKey: '',
  providerTypeKey: '',
  secretReference: '',
  fields: {} as Record<string, string | number | boolean>
});
const savedConfig = ref('');
const configError = ref<'notificationProfiles.unknownType' | 'notificationProfiles.unknownField'>();
const validating = ref(false);
// 同一页可能有多个版本冲突，切换行或新建不能绕过刷新要求。
const staleIds = reactive(new Set<string>());
const stale = computed(() => !!selected.value && staleIds.has(selected.value.id));
const loading = ref(false);
const changing = ref(false);
const problem = ref<FullNetProblemDetails>();
const { tableMainRef, tableHeight, syncTableLayout } = useArtPagedTableInCard(loading);
const canRead = computed(() => {
  const user = session.currentUser;
  if (!user || session.switching || !session.can('notifications.provider_profiles.read')) return false;
  return user.tenantId === null ? user.scope === 'host'
    : isGuid(user.tenantId) && user.scope === 'tenant:' + user.tenantId.replaceAll('-', '').toLowerCase();
});
const busy = computed(() => loading.value || changing.value);
const canCreate = computed(() => canRead.value && session.can('notifications.provider_profiles.create'));
const showForm = computed(() => canRead.value && !loading.value && !problem.value &&
  (!!selected.value || (types.value.length > 0 && canCreate.value)));
const editable = computed(() => showForm.value && !configError.value && !stale.value &&
  (selected.value ? session.can('notifications.provider_profiles.update') : canCreate.value));
const descriptor = computed(() => types.value.find(type => type.providerTypeKey === form.providerTypeKey));
const dirty = computed(() => {
  if (!selected.value || !descriptor.value || configError.value) return false;
  if (form.secretReference.trim()) return true;
  try {
    // 数字输入框返回字符串，恢复原值时应与已保存的数字视为同一份配置。
    return savedConfig.value !== JSON.stringify(buildNonSecretConfig(descriptor.value, form.fields));
  } catch {
    return true;
  }
});
const invalidKey = computed(() => !/^[^\s/\\]{1,128}$/.test(form.profileKey.trim()));
const invalidReference = computed(() => {
  const value = form.secretReference.trim();
  return !!value && (value.length > 256 || /\s/.test(value) || !value.includes('://'));
});
const scope = useAuthorizedViewScope(session, resetView, load);
watch(() => session.switching, switching => {
  scope.invalidate();
  if (!switching) void load();
}, { flush: 'sync' });

function resetView(): void {
  staleIds.clear();
  types.value = [];
  items.value = [];
  page.value = 1;
  total.value = 0;
  loading.value = changing.value = false;
  problem.value = undefined;
  openEditor();
}

/** 切换类型时即使字段同名也不能跨渠道复用原配置或密钥引用。 */
function changeType(key: string): void {
  form.providerTypeKey = key;
  form.secretReference = '';
  form.fields = {};
  validating.value = false;
  configError.value = undefined;
  const type = descriptor.value;
  if (!type) {
    if (key) configError.value = 'notificationProfiles.unknownType';
    return;
  }
  if (type.nonSecretFields.some(field => type.secretFieldKeys.includes(field.name)
    || !['string', 'integer', 'boolean'].includes(field.typeKey))) {
    configError.value = 'notificationProfiles.unknownField';
    return;
  }
  for (const field of type.nonSecretFields) {
    if (field.required && field.typeKey === 'boolean') form.fields[field.name] = false;
  }
}

function openEditor(item?: Profile): void {
  selected.value = item;
  form.profileKey = item?.profileKey ?? '';
  changeType(item?.providerTypeKey ?? types.value[0]?.providerTypeKey ?? '');
  if (item && descriptor.value && !configError.value) {
    try {
      form.fields = parseNonSecretConfigJson(item.nonSecretConfigJson, descriptor.value);
    } catch {
      configError.value = 'notificationProfiles.unknownField';
    }
  }
  savedConfig.value = JSON.stringify(form.fields);
}

function selectItem(row: Profile): void {
  const item = toRaw(row);
  if (stale.value && item === selected.value) return;
  if (!busy.value && canRead.value && items.value.includes(item)) openEditor(item);
}

async function load(target = page.value, saved?: Profile): Promise<void> {
  if (!canRead.value || loading.value || (changing.value && !saved)) return;
  const request = scope.begin('notifications.provider_profiles.read');
  if (!request) return;
  loading.value = true;
  problem.value = undefined;
  openEditor();
  try {
    const [catalog, result] = await Promise.all([
      listNotificationProviderTypes(request.signal),
      listNotificationProviderProfiles(target, pageSize, request.signal)
    ]);
    if (!request.current()) return;
    types.value = catalog;
    items.value = result.items;
    staleIds.clear();
    page.value = result.page;
    total.value = result.total;
    // 只恢复本次提交的版本，避免把他人的后续修改当成刚保存的内容继续发布。
    openEditor(saved && result.items.find(row => row.id === saved.id && row.version === saved.version));
  } catch (error) {
    if (!request.current()) return;
    types.value = [];
    items.value = [];
    total.value = 0;
    problem.value = isFullNetProblemDetails(error) ? error
      : { status: 500, code: 'notificationProfiles.loadFailed', title: t('notificationProfiles.loadFailed') };
  } finally {
    if (request.current()) {
      loading.value = false;
      void syncTableLayout();
    }
    request.finish();
  }
}

function canSubmit(action: Action): boolean {
  if (!showForm.value || busy.value || stale.value || !session.can('notifications.provider_profiles.' + action)) return false;
  const current = selected.value;
  if (action === 'create') return !current && editable.value;
  if (!current || !items.value.includes(current) || !isGuid(current.id)
    || !Number.isSafeInteger(current.version) || current.version < 1) return false;
  if (action === 'update') return editable.value;
  if (dirty.value) return false;
  // 缺少适配器时仍允许停用已启用的配置，禁止发布或重新启用。
  if (action === 'disable') return current.isEnabled;
  return !configError.value && (action === 'publish' || !current.isEnabled);
}

function draftConfig() {
  validating.value = true;
  if (invalidKey.value || invalidReference.value || !descriptor.value) {
    showWarning(t(invalidKey.value ? 'notificationProfiles.invalidKey' : 'notificationProfiles.invalidReference'));
    return;
  }
  try {
    return buildNonSecretConfig(descriptor.value, form.fields);
  } catch {
    showWarning(t('notificationProfiles.invalidConfig'));
  }
}

const versionActions = {
  publish: publishNotificationProviderProfile,
  enable: enableNotificationProviderProfile,
  disable: disableNotificationProviderProfile
};
const successKeys = {
  create: 'notificationProfiles.createSuccess',
  update: 'notificationProfiles.saveSuccess',
  publish: 'notificationProfiles.publishSuccess',
  enable: 'notificationProfiles.enableSuccess',
  disable: 'notificationProfiles.disableSuccess'
} as const;

async function submit(action: Action): Promise<void> {
  if (!canSubmit(action)) return;
  const request = scope.begin('notifications.provider_profiles.' + action);
  if (!request) return;
  const current = selected.value;
  changing.value = true;
  try {
    let saved: Profile;
    if (action === 'create' || action === 'update') {
      const nonSecretConfig = draftConfig();
      if (!nonSecretConfig) return;
      // null 由服务端保留已保存的密钥引用，不能把空输入当作删除指令。
      const body = { nonSecretConfig, secretReference: form.secretReference.trim() || null };
      saved = current
        ? await updateNotificationProviderProfile(current.id, { ...body, version: current.version }, request.signal)
        : await createNotificationProviderProfile({
            ...body, profileKey: form.profileKey.trim(), providerTypeKey: form.providerTypeKey
          }, request.signal);
    } else {
      if (!current) return;
      if (action !== 'publish') {
        const confirmed = await ElMessageBox.confirm(
          t(action === 'enable' ? 'notificationProfiles.enableConfirm' : 'notificationProfiles.disableConfirm'),
          t(action === 'enable' ? 'notificationProfiles.enable' : 'notificationProfiles.disable'),
          { type: 'warning', confirmButtonText: t('notificationProfiles.confirm'), cancelButtonText: t('notificationProfiles.cancel') }
        ).then(() => true, () => false);
        if (!confirmed || !request.current() || current !== selected.value || dirty.value) return;
      }
      saved = await versionActions[action](current.id, current.version, request.signal);
    }
    if (!request.current()) return;
    form.secretReference = '';
    showSuccess(t(successKeys[action]));
    await load(current ? page.value : 1, saved);
  } catch (error) {
    if (!request.current()) return;
    if (current && isFullNetProblemDetails(error) && [404, 409].includes(error.status)) {
      staleIds.add(current.id);
      form.secretReference = '';
    }
    showProblem(error, t('notificationProfiles.operationFailed'));
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
}

function receiptModeLabel(receiptModeKey: string): string {
  return receiptModeKey === 'none' || receiptModeKey === 'signed'
    ? t(`notificationProfiles.receiptMode.${receiptModeKey}` as 'notificationProfiles.receiptMode.none')
    : receiptModeKey;
}

function receiptModeTone(receiptModeKey: string): 'success' | 'info' | undefined {
  return receiptModeKey === 'signed' ? 'success' : 'info';
}
</script>

<template>
  <section class="notification-profiles-view art-page-stack art-full-height" :aria-busy="loading">
    <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t('notificationProfiles.title') }}</h1>
    <p class="art-sr-heading">{{ t('notificationProfiles.description') }}</p>

    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
    </div>

    <p v-if="canRead && !loading && !problem && !types.length" class="art-empty-state" data-testid="notification-profiles-empty-catalog">
      {{ t('notificationProfiles.emptyCatalog') }}
    </p>
    <div
      v-if="canRead"
      class="notification-profiles-layout art-split-layout"
      :class="{ 'is-list-only': !showForm }"
    >
      <ElCard class="notification-profiles-list art-table-card" shadow="never">
        <template #header>
          <div class="notification-profiles-list__header">
            <h2>{{ t('notificationProfiles.listTitle') }}</h2>
            <ElButton size="small" :loading="loading" :disabled="busy" data-testid="notification-profiles-refresh" @click="load()">
              {{ t('notificationPreferences.refresh') }}
            </ElButton>
            <PermissionGate code="notifications.provider_profiles.create">
              <ElButton plain size="small" :disabled="busy || !!problem || !types.length" data-testid="notification-profiles-reset" @click="openEditor()">
                {{ t('notificationProfiles.reset') }}
              </ElButton>
            </PermissionGate>
          </div>
        </template>

        <div ref="tableMainRef" class="art-crud-table-main">
          <ElTable
            v-loading="loading"
            :data="items"
            :height="tableHeight"
            class="notification-profiles-table"
            highlight-current-row
            row-key="id"
            empty-text=""
            :current-row-key="selected?.id"
            @row-click="selectItem"
          >
            <ElTableColumn :label="t('notificationProfiles.fieldKey')" min-width="180" show-overflow-tooltip>
              <template #default="{ row }">
                <button
                  type="button"
                  :disabled="busy"
                  class="notification-profiles-table__key"
                  data-testid="notification-profiles-load"
                  translate="no"
                  @click.stop="selectItem(row as Profile)"
                >
                  {{ row.profileKey }}
                </button>
              </template>
            </ElTableColumn>

            <ElTableColumn :label="t('notificationProfiles.fieldType')" min-width="140">
              <template #default="{ row }">
                {{ row.providerTypeKey }}
              </template>
            </ElTableColumn>

            <ElTableColumn :label="t('users.status')" width="120" align="center">
              <template #default="{ row }">
                <ElTag
                  size="small"
                  :type="!row.isEnabled ? 'info' : 'success'"
                >
                  {{ t(row.isEnabled ? 'notificationProfiles.statusEnabled' : 'notificationProfiles.statusDisabled') }}
                </ElTag>
              </template>
            </ElTableColumn>

            <template #empty>
              <p v-if="!loading && !problem" class="art-empty-state">{{ t('notificationProfiles.emptyList') }}</p>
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

      <ElCard v-if="showForm" class="notification-profiles-editor art-form-card" shadow="never" :aria-busy="changing">
        <template #header>
          <h2>{{ selected ? t('notificationProfiles.editTitle') : t('notificationProfiles.createTitle') }}</h2>
        </template>

        <ElForm :model="form" label-position="top" class="notification-profiles-editor__grid" @submit.prevent>
          <ElFormItem :label="t('notificationProfiles.fieldKey')" :required="!selected"
            :error="validating && invalidKey ? t('notificationProfiles.invalidKey') : ''">
            <ElInput v-model="form.profileKey" data-testid="notification-profiles-key"
              :disabled="busy || !!selected" maxlength="128" />
          </ElFormItem>
          <ElFormItem :label="t('notificationProfiles.fieldType')" :required="!selected">
            <ElSelect :model-value="form.providerTypeKey" data-testid="notification-profiles-type"
              :disabled="busy || !!selected" :teleported="false" @change="changeType">
              <ElOption v-for="item in types" :key="item.providerTypeKey"
                :label="item.providerTypeKey" :value="item.providerTypeKey" />
            </ElSelect>
          </ElFormItem>
          <ElFormItem v-if="descriptor" :label="t('notificationProfiles.fieldReceiptMode')">
            <ElTag data-testid="notification-profiles-receipt-mode" :type="receiptModeTone(descriptor.receiptModeKey)">
              {{ receiptModeLabel(descriptor.receiptModeKey) }}
            </ElTag>
          </ElFormItem>
          <ElFormItem v-if="selected" :label="t('notificationProfiles.secretStatus')">
            <ElTag data-testid="notification-profiles-secret-status" :type="selected.secretStatus === 'configured' ? 'success' : 'info'">
              {{ selected.secretStatus }}
            </ElTag>
          </ElFormItem>
          <p v-if="configError" role="alert" class="notification-profiles-editor__full">{{ t(configError) }}</p>
          <template v-else-if="descriptor">
            <ElFormItem v-for="field in descriptor.nonSecretFields" :key="field.name"
              :label="field.name" :required="editable && field.required"
              :error="validating && field.required && !String(form.fields[field.name] ?? '') ? t('notificationProfiles.invalidConfig') : ''">
              <ElCheckbox v-if="field.typeKey === 'boolean'" :model-value="form.fields[field.name] === true"
                :disabled="busy || !editable" :data-testid="'notification-profiles-field-' + field.name"
                @update:model-value="value => form.fields[field.name] = value === true" />
              <ElInput v-else :model-value="String(form.fields[field.name] ?? '')"
                :type="field.typeKey === 'integer' ? 'number' : 'text'" maxlength="512"
                :disabled="busy || !editable" :data-testid="'notification-profiles-field-' + field.name"
                @update:model-value="value => form.fields[field.name] = value" />
            </ElFormItem>
          </template>
          <ElFormItem v-if="editable" :label="t('notificationProfiles.fieldSecretReference')" class="notification-profiles-editor__full"
            :error="validating && invalidReference ? t('notificationProfiles.invalidReference') : ''">
            <ElInput v-model="form.secretReference" data-testid="notification-profiles-secret-reference"
              type="password" autocomplete="new-password" :disabled="busy" maxlength="256"
              :placeholder="t('notificationProfiles.secretReferencePlaceholder')" />
          </ElFormItem>
          <p v-if="stale" role="alert" class="notification-profiles-editor__full">{{ t('notificationProfiles.stale') }}</p>
          <p v-else-if="dirty" class="notification-profiles-editor__full">{{ t('notificationProfiles.dirty') }}</p>
          <div class="art-form-actions notification-profiles-editor__full">
            <PermissionGate code="notifications.provider_profiles.create">
              <ElButton v-if="!selected" data-testid="notification-profiles-create" type="primary"
                :disabled="!canSubmit('create')" @click="submit('create')">
                {{ t('notificationProfiles.create') }}
              </ElButton>
            </PermissionGate>
            <PermissionGate code="notifications.provider_profiles.update">
              <ElButton v-if="selected" data-testid="notification-profiles-save" type="primary"
                :disabled="!canSubmit('update')" @click="submit('update')">
                {{ t('notificationProfiles.save') }}
              </ElButton>
            </PermissionGate>
            <PermissionGate code="notifications.provider_profiles.publish">
              <ElButton v-if="selected" data-testid="notification-profiles-publish"
                :disabled="!canSubmit('publish')" @click="submit('publish')">
                {{ t('notificationProfiles.publish') }}
              </ElButton>
            </PermissionGate>
            <PermissionGate code="notifications.provider_profiles.enable">
              <ElButton v-if="selected && !selected.isEnabled" data-testid="notification-profiles-enable"
                :disabled="!canSubmit('enable')" @click="submit('enable')">
                {{ t('notificationProfiles.enable') }}
              </ElButton>
            </PermissionGate>
            <PermissionGate code="notifications.provider_profiles.disable">
              <ElButton v-if="selected?.isEnabled" data-testid="notification-profiles-disable" type="warning" plain
                :disabled="!canSubmit('disable')" @click="submit('disable')">
                {{ t('notificationProfiles.disable') }}
              </ElButton>
            </PermissionGate>
          </div>
        </ElForm>
      </ElCard>
    </div>
  </section>
</template>

<style scoped>
.notification-profiles-view {
  min-height: 0;
}

.notification-profiles-layout {
  display: flex;
  flex: 1;
  gap: 12px;
  min-height: 0;
}

.notification-profiles-layout.is-list-only .notification-profiles-list {
  flex: 1;
}

.notification-profiles-list {
  flex: 1 1 0;
  display: flex;
  flex-direction: column;
  min-width: 0;
  min-height: 0;
}

.notification-profiles-list :deep(.el-card__body) {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-height: 0;
  padding-top: 0;
}

.notification-profiles-list :deep(.el-card__header) {
  padding: 12px 16px;
}

.notification-profiles-list__header {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 12px;
}

.notification-profiles-list__header h2 {
  margin: 0;
  margin-right: auto;
  font-size: 16px;
  font-weight: 600;
}

.notification-profiles-table {
  flex: 1;
  min-height: 200px;
}

.notification-profiles-table :deep(.el-table__row) {
  cursor: pointer;
}

.notification-profiles-table__key {
  padding: 0;
  border: none;
  background: none;
  color: var(--el-color-primary);
  font: inherit;
  text-align: left;
  cursor: pointer;
}

.notification-profiles-editor {
  flex: 1 1 0;
  min-width: 0;
  min-height: 0;
  overflow: auto;
}

.notification-profiles-editor :deep(.el-card__header) {
  padding: 12px 16px;
}

.notification-profiles-editor :deep(.el-card__body) {
  padding: 12px 16px 16px;
}

.notification-profiles-editor__grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 10px 12px;
  align-items: start;
}

.notification-profiles-editor__grid :deep(.el-form-item) {
  margin-bottom: 0;
}

.notification-profiles-editor__grid :deep(.el-form-item__error) {
  position: static;
  width: 100%;
  line-height: 1.4;
}

.notification-profiles-editor__grid :deep(.el-form-item__label) {
  padding-bottom: 4px;
  line-height: 1.3;
}

.notification-profiles-editor__full {
  grid-column: 1 / -1;
}

.notification-profiles-editor__grid .art-form-actions {
  flex-wrap: wrap;
  gap: 8px;
}

@media (max-width: 768px) {
  .notification-profiles-layout { flex-direction: column; overflow-y: auto; }
  .notification-profiles-list { width: 100%; flex: none; height: 360px; }
  .notification-profiles-layout:not(.is-list-only) .notification-profiles-editor { flex: none; overflow: visible; }
  .notification-profiles-editor__grid { grid-template-columns: 1fr; }
}
</style>
