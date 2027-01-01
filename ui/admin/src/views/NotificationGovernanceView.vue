<script setup lang="ts">
import { computed, h, reactive, ref, shallowRef, toRaw, watch } from 'vue';
import {
  ElAlert, ElButton, ElCard, ElDialog, ElForm, ElFormItem, ElInput,
  ElMessageBox, ElOption, ElPagination, ElSelect,
  ElSwitch, ElTable, ElTableColumn, ElTag
} from 'element-plus';
import 'element-plus/theme-chalk/el-alert.css';
import 'element-plus/theme-chalk/el-switch.css';
import { useAuthorizedViewScope } from '../composables/useAuthorizedViewScope';
import {
  isGuid, type NotificationProducerSceneResponse, type NotificationQuotaPolicyResponse, type NotificationQuotaOutstandingResponse
} from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';
import ArtTableActionGroup from '../framework/art-design/components/ArtTableActionGroup.vue';
import ArtTableActionButton from '../framework/art-design/components/ArtTableActionButton.vue';
import { ART_TABLE_ACTION_COLUMN_WIDTH } from '../framework/art-design/components/artTableActions';
import { useArtPagedTableInCard } from '../framework/art-design/composables/useArtPagedTableInCard';
import {
  listNotificationProducerScenes, createNotificationProducerScene, updateNotificationProducerScene,
  setNotificationProducerSceneEnabled, listNotificationQuotaPolicies, getNotificationQuotaOutstanding,
  createNotificationQuotaPolicy, updateNotificationQuotaPolicy, setNotificationQuotaPolicyEnabled
} from '../api/notification-platform';

/** 两个已发布控制面共享列表与 CAS 编辑交互，不共享业务身份或数据库访问。 */
const props = defineProps<{ kind: 'scenes' | 'quotas' }>();
type Row = NotificationProducerSceneResponse | NotificationQuotaPolicyResponse;
const session = useSessionStore();
const { t } = useAdminI18n();
const scenes = computed(() => props.kind === 'scenes');
const title = computed(() => t(scenes.value ? 'notificationGovernance.scenes' : 'notificationGovernance.quotas'));
const readPermission = computed(() => scenes.value ? 'notifications.producer_scenes.read' : 'notifications.quotas.read');
const createPermission = computed(() => scenes.value ? 'notifications.producer_scenes.create' : 'notifications.quotas.create');
const updatePermission = computed(() => scenes.value ? 'notifications.producer_scenes.update' : 'notifications.quotas.update');
const togglePermission = computed(() => scenes.value ? 'notifications.producer_scenes.set_enabled' : 'notifications.quotas.set_enabled');
const canRead = computed(() => {
  const user = session.currentUser;
  if (!user || session.switching || !session.can(readPermission.value)) return false;
  return user.tenantId === null ? user.scope === 'host'
    : isGuid(user.tenantId) && user.scope === 'tenant:' + user.tenantId.replaceAll('-', '').toLowerCase();
});
const canCreate = computed(() => canRead.value && session.can(createPermission.value));
const canUpdate = computed(() => canRead.value && session.can(updatePermission.value));
const canSetEnabled = computed(() => canRead.value && session.can(togglePermission.value));
const items = shallowRef<Row[]>([]);
const outstanding = ref<NotificationQuotaOutstandingResponse[]>([]);
const total = ref(0);
const page = ref(1);
const loading = ref(false);
const changing = ref(false);
const loadFailed = ref(false);
const open = ref(false);
const editing = shallowRef<Row>();
const stale = ref(false);
const busy = computed(() => loading.value || changing.value);
const canSave = computed(() => open.value && !stale.value && (editing.value ? canUpdate.value : canCreate.value));
const { tableMainRef, tableHeight, syncTableLayout } = useArtPagedTableInCard(loading);
const defaults = {
  key1: '', key2: '', category: 'transactional', channels: 'inbox', emergency: false,
  dimension: 'provider', value: '*', windowSeconds: '60', maxCount: '100'
};
const form = reactive({ ...defaults });
const scope = useAuthorizedViewScope(session, reset, load);
type RequestScope = NonNullable<ReturnType<typeof scope.begin>>;

// 两条路由共用同一组件。切换后即使又回到原页面，也不能完成旧确认或接收旧回执。
watch([() => props.kind, () => session.switching], () => {
  scope.invalidate();
  if (!session.switching) void load();
}, { flush: 'sync' });

function closeEditor(): void {
  open.value = stale.value = false;
  editing.value = undefined;
  Object.assign(form, defaults);
}

function reset(): void {
  closeEditor();
  items.value = [];
  outstanding.value = [];
  total.value = 0;
  page.value = 1;
  changing.value = loading.value = loadFailed.value = false;
}

function validRow(row: Row): boolean {
  return isGuid(row.id) && Number.isSafeInteger(row.version) && row.version > 0
    && ('producerKey' in row) === scenes.value;
}

function isCurrent(row: Row): boolean {
  return canRead.value && items.value.includes(toRaw(row));
}

async function load(target = page.value): Promise<void> {
  if (!canRead.value || busy.value) return;
  const request = scope.begin(readPermission.value);
  if (!request) return;
  closeEditor();
  loading.value = true;
  loadFailed.value = false;
  items.value = [];
  outstanding.value = [];
  try {
    const [result, ledger] = await Promise.all([
      scenes.value ? listNotificationProducerScenes(target, 20, request.signal)
        : listNotificationQuotaPolicies(target, 20, request.signal),
      scenes.value ? [] : getNotificationQuotaOutstanding(request.signal)
    ]);
    if (!request.current()) return;
    if (result.page !== target || result.pageSize !== 20 || result.items.some(row => !validRow(row))
      || new Set(result.items.map(row => row.id)).size !== result.items.length) {
      throw new Error('client.governance_page_mismatch');
    }
    page.value = target;
    items.value = result.items;
    total.value = result.total;
    outstanding.value = ledger;
  } catch {
    if (request.current()) {
      total.value = 0;
      page.value = 1;
      loadFailed.value = true;
    }
  } finally {
    if (request.current()) {
      loading.value = false;
      if (loadFailed.value) request.cancel();
      void syncTableLayout();
    }
    request.finish();
  }
}

function edit(row?: Row): void {
  if (open.value || busy.value || loadFailed.value || !(row ? canUpdate.value && isCurrent(row) : canCreate.value)) return;
  editing.value = row ? toRaw(row) : undefined;
  Object.assign(form, defaults);
  if (row && 'producerKey' in row) {
    Object.assign(form, { key1: row.producerKey, key2: row.sceneKey, category: row.policyCategoryKey,
      channels: row.allowedChannelKeys.join(', '), emergency: row.emergencyOverrideAllowed });
  } else if (row) {
    Object.assign(form, { dimension: row.dimensionKey, value: row.dimensionValue,
      windowSeconds: String(row.windowSeconds), maxCount: String(row.maxCount) });
  }
  open.value = true;
}

// 保留输入原文到提交时再转换，避免数字组件把小数或越界值自动改成有效配额。
function positiveInt(value: string): boolean {
  return /^[0-9]+$/.test(value.trim()) && Number(value) > 0 && Number(value) <= 2147483647;
}

function stableKey(value: string): boolean {
  return /^[^\s/\\]{1,128}$/.test(value.trim());
}

function sameIdentity(left: Row, right: Row): boolean {
  if ('producerKey' in left) return 'producerKey' in right && left.producerKey === right.producerKey && left.sceneKey === right.sceneKey;
  return 'dimensionKey' in right && left.dimensionKey === right.dimensionKey && left.dimensionValue === right.dimensionValue;
}

function identity(row: Row): string {
  return 'producerKey' in row ? row.producerKey + ' / ' + row.sceneKey : row.dimensionKey + ' / ' + row.dimensionValue;
}

class ReceiptMismatch extends Error {}

function dismiss(): void {
  if (busy.value) return;
  if (stale.value) void load();
  else closeEditor();
}

/** 确认、写入和版本检查属于同一次操作；失败或迟到的请求不得释放新会话的操作锁。 */
async function change(permission: string, row: Row | undefined, work: (request: RequestScope) => Promise<Row | undefined>): Promise<void> {
  if (!canRead.value || busy.value || (row && !isCurrent(row))) return;
  const request = scope.begin(permission);
  if (!request) return;
  changing.value = true;
  let refresh = false;
  try {
    const saved = await work(request);
    if (!request.current() || !saved) return;
    if (!validRow(saved) || (row && (saved.id !== row.id || saved.version <= row.version || !sameIdentity(saved, row)))) {
      throw new ReceiptMismatch('client.governance_receipt_mismatch');
    }
    closeEditor();
    showSuccess(t('notificationGovernance.saved'));
    refresh = true;
  } catch (error) {
    if (!request.current()) return;
    // 保留冲突草稿供核对，但不能反复提交已作废的版本。启停失败时直接重新读取。
    const conflict = typeof error === 'object' && error !== null && 'status' in error
      && (error.status === 409 || error.status === 404);
    if (row && open.value && conflict) stale.value = true;
    else if (!open.value || error instanceof ReceiptMismatch) refresh = true;
    showProblem(error, t('notificationGovernance.failed'));
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
  if (refresh && request.current()) await load(row ? page.value : 1);
}

async function save(): Promise<void> {
  if (!canSave.value || busy.value) return;
  const row = editing.value;
  const channels = form.channels.split(',').map(value => value.trim());
  const producerKey = form.key1.trim();
  const sceneKey = form.key2.trim();
  const dimensionValue = form.value.trim();
  if (scenes.value && (!stableKey(producerKey) || !stableKey(sceneKey))) {
    showWarning(t('notificationGovernance.invalidKey'));
    return;
  }
  if (scenes.value && (channels.some(channel => !channel) || new Set(channels).size !== channels.length)) {
    showWarning(t('notificationGovernance.invalidChannels'));
    return;
  }
  if (!scenes.value && (!dimensionValue || dimensionValue.length > 128)) {
    showWarning(t('notificationGovernance.invalidDimension'));
    return;
  }
  if (!scenes.value && (!positiveInt(form.windowSeconds) || !positiveInt(form.maxCount))) {
    showWarning(t('notificationGovernance.invalidQuota'));
    return;
  }
  await change(row ? updatePermission.value : createPermission.value, row, async request => {
    if (scenes.value) {
      const body = { policyCategoryKey: form.category, allowedChannelKeys: channels, emergencyOverrideAllowed: form.emergency };
      const saved = row
        ? await updateNotificationProducerScene(row.id, { ...body, version: row.version }, request.signal)
        : await createNotificationProducerScene({ ...body, producerKey, sceneKey }, request.signal);
      if (saved.producerKey !== producerKey || saved.sceneKey !== sceneKey
        || saved.policyCategoryKey !== body.policyCategoryKey || saved.emergencyOverrideAllowed !== body.emergencyOverrideAllowed
        || saved.allowedChannelKeys.length !== channels.length || !channels.every(key => saved.allowedChannelKeys.includes(key))) {
        throw new ReceiptMismatch('client.governance_receipt_mismatch');
      }
      return saved;
    }
    const body = { windowSeconds: Number(form.windowSeconds), maxCount: Number(form.maxCount) };
    const dimensionKey = form.dimension;
    const saved = row
      ? await updateNotificationQuotaPolicy(row.id, { ...body, version: row.version }, request.signal)
      : await createNotificationQuotaPolicy({ dimensionKey, dimensionValue, ...body }, request.signal);
    if (saved.dimensionKey !== dimensionKey || saved.dimensionValue !== dimensionValue
      || saved.windowSeconds !== body.windowSeconds || saved.maxCount !== body.maxCount) {
      throw new ReceiptMismatch('client.governance_receipt_mismatch');
    }
    return saved;
  });
}

async function toggle(row: Row): Promise<void> {
  if (!canSetEnabled.value || open.value) return;
  await change(togglePermission.value, row, async request => {
    const action = t(row.isEnabled ? 'notificationGovernance.disable' : 'notificationGovernance.enable');
    try {
      await ElMessageBox.confirm(() => h('span', isCurrent(row) && request.current()
        ? t('notificationGovernance.confirmToggle', { action, name: identity(row) })
        : t('notificationGovernance.expired')), title.value, {
        confirmButtonText: action, cancelButtonText: t('notificationGovernance.cancel')
      });
    } catch { return; }
    if (!request.current() || !isCurrent(row)) return;
    const body = { isEnabled: !row.isEnabled, version: row.version };
    const saved = scenes.value
      ? await setNotificationProducerSceneEnabled(row.id, body, request.signal)
      : await setNotificationQuotaPolicyEnabled(row.id, body, request.signal);
    if (saved.isEnabled !== body.isEnabled) throw new ReceiptMismatch('client.governance_receipt_mismatch');
    return saved;
  });
}
</script>

<template>
  <section class="art-page-stack art-full-height notification-governance">
    <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ title }}</h1>
    <ElAlert :title="t(scenes ? 'notificationGovernance.sceneHint' : 'notificationGovernance.quotaHint')" type="info" :closable="false" />
    <ElAlert v-if="loadFailed" :title="t('notificationGovernance.loadFailed')" type="error" :closable="false" />
    <ElCard class="art-table-card" shadow="never">
      <template #header>
        <ElButton v-if="canRead" :loading="loading" :disabled="busy" data-testid="governance-refresh" @click="load()">{{ t('notificationPreferences.refresh') }}</ElButton>
        <ElButton v-if="canRead && canCreate" type="primary" :disabled="busy || loadFailed" data-testid="governance-create" @click="edit()">{{ t('notificationGovernance.create') }}</ElButton>
      </template>
      <p v-if="!scenes" class="art-muted">{{ t('notificationGovernance.ledgerHint') }}</p>
      <div v-if="!scenes" class="ledger">
        <ElTag v-for="entry in outstanding" :key="`${entry.dimensionKey}:${entry.stateKey}`" type="info">
          <span translate="no">{{ entry.dimensionKey }} / {{ entry.stateKey }}: {{ entry.count }}</span>
        </ElTag>
      </div>
      <div ref="tableMainRef" class="art-crud-table-main">
        <ElTable :data="items" :empty-text="loading || loadFailed ? ' ' : undefined" :height="tableHeight" row-key="id">
          <ElTableColumn :label="t('notificationGovernance.identity')" min-width="220">
            <template #default="{ row }"><span translate="no">{{ scenes ? `${row.producerKey} / ${row.sceneKey}` : `${row.dimensionKey} / ${row.dimensionValue}` }}</span></template>
          </ElTableColumn>
          <ElTableColumn :label="t('notificationGovernance.policy')" min-width="220">
            <template #default="{ row }"><span translate="no">{{ scenes ? `${row.policyCategoryKey}: ${row.allowedChannelKeys.join(', ')}` : `${row.maxCount} / ${row.windowSeconds}s` }}</span></template>
          </ElTableColumn>
          <ElTableColumn :label="t('notificationGovernance.enabled')" width="100">
            <template #default="{ row }">{{ row.isEnabled ? t('notificationGovernance.yes') : t('notificationGovernance.no') }}</template>
          </ElTableColumn>
          <ElTableColumn v-if="canRead && (canUpdate || canSetEnabled)" :label="t('notificationPreferences.actions')" :width="ART_TABLE_ACTION_COLUMN_WIDTH">
            <template #default="{ row }">
              <ArtTableActionGroup>
                <ArtTableActionButton v-if="canUpdate" type="edit" :title="t('notificationGovernance.edit')" :disabled="busy" test-id="governance-edit" @click="edit(row as Row)" />
                <ArtTableActionButton v-if="canSetEnabled" type="view" :title="t('notificationGovernance.toggle')" :disabled="busy" test-id="governance-toggle" @click="toggle(row as Row)" />
              </ArtTableActionGroup>
            </template>
          </ElTableColumn>
        </ElTable>
        <ElPagination v-if="canRead" :current-page="page" :total="total" :page-size="20" :disabled="changing || loading"
          layout="prev, pager, next" class="art-table-pagination" @current-change="load" />
      </div>
    </ElCard>
    <ElDialog :model-value="open" :title="title" width="min(520px, 94vw)" :close-on-click-modal="!changing"
      :close-on-press-escape="!changing" :show-close="!changing" destroy-on-close @update:model-value="dismiss">
      <ElAlert v-if="stale" type="warning" :title="t('notificationGovernance.stale')" :closable="false" />
      <ElForm label-position="top" :disabled="changing || !canSave" @submit.prevent="save">
        <template v-if="scenes">
          <ElFormItem :label="t('notificationGovernance.producer')" :required="!editing"><ElInput v-model="form.key1" :disabled="Boolean(editing)" data-testid="governance-producer" /></ElFormItem>
          <ElFormItem :label="t('notificationGovernance.scene')" :required="!editing"><ElInput v-model="form.key2" :disabled="Boolean(editing)" data-testid="governance-scene" /></ElFormItem>
          <ElFormItem :label="t('notificationGovernance.category')" required>
            <ElSelect v-model="form.category" data-testid="governance-category"><ElOption v-for="category in ['mandatory', 'transactional', 'informational', 'marketing']" :key="category" :value="category" :label="category" /></ElSelect>
          </ElFormItem>
          <p v-if="form.key1 === 'workflow'">{{ t('notificationGovernance.workflowHint') }}</p>
          <ElFormItem :label="t('notificationGovernance.channels')" required><ElInput v-model="form.channels" data-testid="governance-channels" /></ElFormItem>
          <ElFormItem :label="t('notificationGovernance.emergency')"><ElSwitch v-model="form.emergency" data-testid="governance-emergency" /></ElFormItem>
        </template>
        <template v-else>
          <ElFormItem :label="t('notificationGovernance.dimension')" :required="!editing">
            <ElSelect v-model="form.dimension" data-testid="governance-dimension" :disabled="Boolean(editing)"><ElOption v-for="dimension in ['provider', 'tenant', 'producer', 'scene']" :key="dimension" :value="dimension" :label="dimension" /></ElSelect>
          </ElFormItem>
          <ElFormItem :label="t('notificationGovernance.value')" :required="!editing"><ElInput v-model="form.value" :disabled="Boolean(editing)" data-testid="governance-value" /></ElFormItem>
          <ElFormItem :label="t('notificationGovernance.window')" required><ElInput v-model="form.windowSeconds" inputmode="numeric" data-testid="governance-window" /></ElFormItem>
          <ElFormItem :label="t('notificationGovernance.limit')" required><ElInput v-model="form.maxCount" inputmode="numeric" data-testid="governance-limit" /></ElFormItem>
        </template>
      </ElForm>
      <template #footer>
        <ElButton :disabled="changing" data-testid="governance-cancel" @click="dismiss">{{ t(stale ? 'notificationPreferences.refresh' : 'notificationGovernance.cancel') }}</ElButton>
        <ElButton v-if="canSave" :loading="changing" type="primary" data-testid="governance-save" @click="save">{{ t('notificationGovernance.save') }}</ElButton>
      </template>
    </ElDialog>
  </section>
</template>

<style scoped>
.notification-governance > .el-card { flex: 1; min-height: 0; }
.notification-governance :deep(.el-card__body) { display: flex; flex-direction: column; min-height: 0; }
.notification-governance .ledger { display: flex; gap: 8px; flex-wrap: wrap; margin-bottom: 8px; }
</style>
