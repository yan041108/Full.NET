<script setup lang="ts">
import { translateRuntimeMessage } from '../i18n/runtimeMessage';
import { computed, inject, reactive, ref, watch } from 'vue';
import { routeLocationKey } from 'vue-router';
import { isFullNetProblemDetails, isGuid } from '@fullnet/client-contracts';
import {
  ElAlert,
  ElButton,
  ElCard,
  ElForm,
  ElFormItem,
  ElInput,
  ElMessage,
  ElPagination,
  ElTable,
  ElTableColumn,
  ElTag,
  type FormInstance,
  type FormRules
} from 'element-plus';
import { useNotificationProviderPage } from '../composables/useNotificationProviderPage';
import { useAdminI18n } from '../i18n/adminI18n';
import PermissionGate from '../components/PermissionGate.vue';
import { usePermission } from '../auth/permission';
import { getWorkflowInstance } from '../api/workflow-instances';
import { useArtPagedTableInCard } from '../framework/art-design/composables/useArtPagedTableInCard';
import {
  createDingTalkApprovalSync,
  listDingTalkApprovalSync,
  reconcileDingTalkApprovalSync,
  retryDingTalkApprovalSync,
  type DingTalkApprovalSyncResponse
} from '../api/dingtalk-approval-sync';

defineOptions({ name: 'DingTalkApprovalSyncView' });

/** 钉钉审批镜像只用于可观测同步；Full.NET Workflow 保持流程权威，页面不伪装双向驱动。 */
const { t } = useAdminI18n();
const { can } = usePermission();
const workflowReadPermission = 'workflow.instances.read';
const createPermission = 'notifications.dingtalk_approval_sync.create';
const route = inject(routeLocationKey, undefined);
const routeInstanceId = computed(() => {
  const id = route?.name === 'notification-dingtalk-approval-sync' ? route.query.resourceId : undefined;
  return typeof id === 'string' && validWorkflowId(id) ? id.toLowerCase() : undefined;
});
const prefilling = ref(false);
let handledRouteId: string | undefined;
const saving = ref(false);
const retrying = ref(false);
const reconciling = ref(false);
const reconciliation = reactive({ processInstanceId: "", evidenceReference: "" });
const operationError = ref<string>();
const createFormRef = ref<FormInstance>();
const createForm = reactive({
  workflowInstanceId: '',
  originatorUserId: '',
  deptId: '',
  title: '',
  summary: ''
});
const { canRead, items, selectedId, selected, page, pageSize, total, loading, unavailable, failed, ready,
  load, selectItem, begin } = useNotificationProviderPage(
  'notifications.dingtalk_approval_sync.read', listDingTalkApprovalSync, () => {
    saving.value = retrying.value = reconciling.value = false;
    resetReconciliation();
    operationError.value = undefined;
    // 会话失效时撤掉旧深链草稿，避免回到同一 URL 后在新作用域自动重试。
    handledRouteId = routeInstanceId.value;
    cancelPrefill();
    resetCreateForm();
  }
);
let prefillRequest: ReturnType<typeof begin>;
const { tableMainRef, tableHeight } = useArtPagedTableInCard(loading);
const canCreate = computed(() => canRead.value && can(createPermission) && can(workflowReadPermission));
const writing = computed(() => saving.value || retrying.value || reconciling.value);
const errorMessage = computed(() => failed.value ? t('dingtalkApprovalSync.loadFailed') : operationError.value);

watch(routeInstanceId, (_, previous) => {
  handledRouteId = undefined;
  cancelPrefill();
  if (previous) {
    operationError.value = undefined;
    resetCreateForm();
  }
}, { flush: 'sync' });

watch([routeInstanceId, ready, canCreate, writing], ([id, listReady, allowed, busy]) => {
  if (id && listReady && allowed && !busy && id !== handledRouteId) void prefillFromWorkflow(id);
}, { flush: 'post' });

function cancelPrefill(): void {
  prefillRequest?.cancel();
  prefillRequest = undefined;
  prefilling.value = false;
}

async function prefillFromWorkflow(id: string): Promise<void> {
  const request = begin(createPermission);
  if (!request) return;
  handledRouteId = id;
  prefillRequest = request;
  prefilling.value = true;
  operationError.value = undefined;
  resetCreateForm();

  try {
    const instance = await getWorkflowInstance(id, request.signal);
    if (!request.current() || prefillRequest !== request || !canCreate.value) return;
    const title = instance.businessTitle?.trim();
    createForm.workflowInstanceId = id;
    createForm.title = title && title.length <= 256 ? title : '';
  } catch {
    if (request.current() && prefillRequest === request) {
      operationError.value = t('dingtalkApprovalSync.workflowUnavailable');
    }
  } finally {
    if (prefillRequest === request) {
      prefillRequest = undefined;
      prefilling.value = false;
    }
    request.finish();
  }
}

function validWorkflowId(value: string): boolean {
  return isGuid(value) && value !== '00000000-0000-0000-0000-000000000000';
}

// API 使用 Int64，浏览器只提交可无损表示的十进制正整数。
function validDepartment(value: string): boolean {
  return /^\d+$/.test(value) && Number.isSafeInteger(Number(value)) && Number(value) > 0;
}

function validOriginator(value: string): boolean {
  return /^[a-zA-Z0-9][a-zA-Z0-9_-]{0,63}$/.test(value);
}

const createRules = computed<FormRules>(() => {
  const textRule = (valid: (text: string) => boolean, message: string) => ({
    validator: (_: unknown, value: string, done: (error?: Error) => void) => {
      const text = value.trim();
      if (!text) done(new Error(t('dingtalkApprovalSync.validationRequired')));
      else if (!valid(text)) done(new Error(message));
      else done();
    },
    trigger: ['blur', 'change'] as const
  });
  return {
    workflowInstanceId: [textRule(validWorkflowId, t('dingtalkApprovalSync.invalidWorkflow'))],
    originatorUserId: [textRule(validOriginator, t('dingtalkApprovalSync.invalidOriginator'))],
    deptId: [textRule(validDepartment, t('dingtalkApprovalSync.validationDeptId'))],
    title: [textRule(value => value.length <= 256, t('dingtalkApprovalSync.formInvalid'))],
    summary: [{ max: 2000, message: t('dingtalkApprovalSync.formInvalid'), trigger: 'change' }]
  };
});

function refresh(target = page.value): void {
  if (writing.value) return;
  operationError.value = undefined;
  void load(target);
}

function choose(row: DingTalkApprovalSyncResponse): void {
  if (writing.value) return;
  if (selectedId.value !== row.id) resetReconciliation();
  selectItem(row);
}

function resetCreateForm(): void {
  Object.assign(createForm, { workflowInstanceId: '', originatorUserId: '', deptId: '', title: '', summary: '' });
  createFormRef.value?.clearValidate();
}

async function createSync(): Promise<void> {
  const form = createFormRef.value;
  if (!form || !canCreate.value || !ready.value || writing.value || prefilling.value) return;
  const request = begin(createPermission);
  if (!request) return;
  // 在异步表单校验前锁定，避免双击或切换会话后再次提交。
  saving.value = true;
  operationError.value = undefined;
  try {
    const valid = await form.validate().catch(() => false);
    if (!request.current() || !valid || !ready.value) return;
    const input = {
      workflowInstanceId: createForm.workflowInstanceId.trim().toLowerCase(),
      originatorUserId: createForm.originatorUserId.trim(),
      deptId: Number(createForm.deptId.trim()),
      title: createForm.title.trim(),
      summary: createForm.summary.trim() || null
    };
    if (!validWorkflowId(input.workflowInstanceId) || !validOriginator(input.originatorUserId)
      || !validDepartment(createForm.deptId.trim()) || !input.title || input.title.length > 256
      || (input.summary?.length ?? 0) > 2000) {
      operationError.value = t('dingtalkApprovalSync.formInvalid');
      return;
    }
    const created = await createDingTalkApprovalSync(input, request.signal);
    if (!request.current()) return;
    // 只接受与本次提交一致的登记回执。
    if (created.workflowInstanceId.toLowerCase() !== input.workflowInstanceId
      || created.originatorUserId !== input.originatorUserId || created.deptId !== input.deptId
      || created.title !== input.title || (created.summary || null) !== input.summary) {
      operationError.value = t('dingtalkApprovalSync.receiptMismatch');
      await load(1);
      return;
    }
    resetCreateForm();
    ElMessage.success(t('dingtalkApprovalSync.createSuccess'));
    await load(1, created.id);
  } catch (error) {
    if (request.current()) {
      if (isFullNetProblemDetails(error) && error.status === 409
        && error.code === 'notifications.dingtalk_approval_sync.registration_conflict') {
        operationError.value = t('dingtalkApprovalSync.registrationConflict');
        await load(1);
      } else {
        operationError.value = isFullNetProblemDetails(error) && (error.status === 403 || error.status === 404)
          ? t('dingtalkApprovalSync.workflowUnavailable')
          : t('dingtalkApprovalSync.operationFailed');
      }
    }
  } finally {
    if (request.current()) saving.value = false;
    request.finish();
  }
}

async function retrySelected(): Promise<void> {
  const current = selected.value;
  if (!canRead.value || !ready.value || writing.value || !current || !canRetryStatus(current.statusKey)) return;
  const request = begin('notifications.dingtalk_approval_sync.retry');
  if (!request) return;
  retrying.value = true;
  operationError.value = undefined;
  try {
    const updated = await retryDingTalkApprovalSync(current.id, request.signal);
    if (!request.current()) return;
    if (updated.id !== current.id || updated.workflowInstanceId !== current.workflowInstanceId) {
      operationError.value = t('dingtalkApprovalSync.receiptMismatch');
    } else {
      ElMessage.success(t('dingtalkApprovalSync.retrySuccess'));
    }
    await load();
  } catch {
    if (!request.current()) return;
    operationError.value = t('dingtalkApprovalSync.operationFailed');
    await load();
  } finally {
    if (request.current()) retrying.value = false;
    request.finish();
  }
}

function resetReconciliation(): void {
  reconciliation.processInstanceId = '';
  reconciliation.evidenceReference = '';
}

async function reconcileSelected(): Promise<void> {
  const current = selected.value;
  if (!canRead.value || !ready.value || writing.value || !current?.canReconcile) return;

  const request = begin('notifications.dingtalk_approval_sync.reconcile');
  if (!request) return;
  const body = {
    processInstanceId: reconciliation.processInstanceId.trim(),
    evidenceReference: reconciliation.evidenceReference.trim()
  };
  reconciling.value = true;
  operationError.value = undefined;
  try {
    if (!/^[!-~]{1,128}$/.test(body.processInstanceId) || !/^[a-zA-Z0-9_.:/#-]{1,160}$/.test(body.evidenceReference)) {
      operationError.value = t('dingtalkApprovalSync.reconcileInvalid');
      return;
    }

    const result = await reconcileDingTalkApprovalSync(current.id, body, request.signal);
    if (!request.current()) return;
    if (result.id !== current.id || result.workflowInstanceId !== current.workflowInstanceId
      || result.dingTalkProcessInstanceId !== body.processInstanceId) {
      operationError.value = t('dingtalkApprovalSync.receiptMismatch');
    } else {
      resetReconciliation();
      ElMessage.success(t('dingtalkApprovalSync.reconcileSuccess'));
    }
    await load(page.value, current.id);
  } catch (error) {
    if (!request.current()) return;
    operationError.value = typeof error === 'object' && error !== null && 'status' in error && error.status === 409
      ? t('dingtalkApprovalSync.reconcileConflict') : t('dingtalkApprovalSync.operationFailed');
    await load(page.value, current.id);
  } finally {
    if (request.current()) reconciling.value = false;
    request.finish();
  }
}

function canRetryStatus(statusKey: string): boolean {
  return statusKey === 'pending_outbound' || statusKey === 'outbound_failed';
}

function statusText(statusKey: string): string {
  const key = `dingtalkApprovalSync.status.${statusKey}`;
  const translated = translateRuntimeMessage(t, key);
  return translated === key ? statusKey : translated;
}

function statusTone(statusKey: string): 'success' | 'warning' | 'info' | 'danger' | undefined {
  switch (statusKey) {
    case 'completed':
      return 'success';
    case 'running':
    case 'outbound_unknown':
      return 'warning';
    case 'outbound_failed':
    case 'terminated':
      return 'danger';
    case 'pending_outbound':
      return 'info';
    default:
      return undefined;
  }
}
</script>

<template>
  <section v-if="canRead" class="dingtalk-approval-sync-view art-page-stack art-full-height" :aria-busy="loading || writing || prefilling">
    <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t('dingtalkApprovalSync.title') }}</h1>
    <p class="art-sr-heading">{{ t('dingtalkApprovalSync.description') }}</p>

    <ElAlert
      type="info"
      class="dingtalk-sync-notice"
      :title="t('dingtalkApprovalSync.authorityNotice')"
      :closable="false"
      show-icon
    />

    <ElAlert
      v-if="errorMessage"
      type="error"
      :title="errorMessage"
      :closable="false"
      show-icon
    />

    <div v-if="unavailable" data-testid="dingtalk-sync-unavailable">
      <ElAlert type="info" :closable="false" :title="t('dingtalkApprovalSync.unavailable')" />
      <ElButton :loading="loading" @click="refresh()">{{ t('common.refresh') }}</ElButton>
    </div>
    <div v-else class="dingtalk-sync-layout art-split-layout">
      <ElCard class="dingtalk-sync-list art-table-card" shadow="never">
        <template #header>
          <div class="dingtalk-sync-list__header">
            <h2>{{ t('dingtalkApprovalSync.listTitle') }}</h2>
            <ElButton :loading="loading" data-testid="dingtalk-sync-load" :disabled="writing" @click="refresh()">
              {{ t('dingtalkApprovalSync.refresh') }}
            </ElButton>
          </div>
        </template>

        <div ref="tableMainRef" data-testid="dingtalk-sync-list" class="art-crud-table-main dingtalk-sync-table-wrap">
          <ElTable
            v-loading="loading"
            :data="items"
            :height="tableHeight"
            class="dingtalk-sync-table"
            highlight-current-row
            row-key="id"
            empty-text=""
            :current-row-key="selectedId"
            @row-click="choose"
          >
            <ElTableColumn
              :label="t('dingtalkApprovalSync.fields.title')"
              min-width="160"
              show-overflow-tooltip
            >
              <template #default="{ row }">
                <button
                  type="button"
                  class="dingtalk-sync-table__title"
                  translate="no"
                  :disabled="writing || loading"
                  @click.stop="choose(row as DingTalkApprovalSyncResponse)"
                >
                  {{ row.title }}
                </button>
              </template>
            </ElTableColumn>

            <ElTableColumn
              :label="t('dingtalkApprovalSync.fields.workflowInstanceId')"
              min-width="200"
              show-overflow-tooltip
            >
              <template #default="{ row }">
                <span translate="no">{{ row.workflowInstanceId }}</span>
              </template>
            </ElTableColumn>

            <ElTableColumn :label="t('dingtalkApprovalSync.fields.status')" width="120" align="center">
              <template #default="{ row }">
                <ElTag size="small" :type="statusTone(row.statusKey)">
                  {{ statusText(row.statusKey) }}
                </ElTag>
              </template>
            </ElTableColumn>

            <template #empty>
              <p v-if="ready" class="art-empty-state">{{ t('dingtalkApprovalSync.emptyList') }}</p>
            </template>
          </ElTable>
        <ElPagination
          v-if="total > 0"
          class="art-table-pagination"
          background
          layout="total, prev, pager, next"
          :current-page="page"
          :page-size="pageSize"
          :total="total"
          :disabled="writing"
          @current-change="value => refresh(value)"
        />
        </div>
      </ElCard>

      <div class="dingtalk-sync-side">
        <template v-if="canCreate">
          <ElCard class="dingtalk-sync-create art-form-card" shadow="never">
            <template #header>
              <h2>{{ t('dingtalkApprovalSync.createTitle') }}</h2>
            </template>

            <ElForm
              ref="createFormRef"
              :model="createForm"
              :rules="createRules"
              :disabled="writing || !ready || prefilling"
              label-position="top"
              class="dingtalk-sync-create__grid"
              @submit.prevent
            >
              <ElFormItem
                prop="workflowInstanceId"
                :label="t('dingtalkApprovalSync.fields.workflowInstanceId')"
                required
              >
                <ElInput
                  v-model="createForm.workflowInstanceId"
                  data-testid="dingtalk-sync-workflow-instance-id"
                  :placeholder="t('dingtalkApprovalSync.workflowInstanceIdPlaceholder')"
                />
              </ElFormItem>
              <ElFormItem
                prop="originatorUserId"
                :label="t('dingtalkApprovalSync.fields.originatorUserId')"
                required
              >
                <ElInput
                  v-model="createForm.originatorUserId"
                  data-testid="dingtalk-sync-originator-user-id"
                  :placeholder="t('dingtalkApprovalSync.originatorUserIdPlaceholder')"
                />
              </ElFormItem>
              <ElFormItem
                prop="deptId"
                :label="t('dingtalkApprovalSync.fields.deptId')"
                required
              >
                <ElInput
                  v-model="createForm.deptId"
                  data-testid="dingtalk-sync-dept-id"
                  inputmode="numeric"
                  :placeholder="t('dingtalkApprovalSync.deptIdPlaceholder')"
                />
              </ElFormItem>
              <ElFormItem prop="title" :label="t('dingtalkApprovalSync.fields.title')" required>
                <ElInput
                  v-model="createForm.title"
                  maxlength="256"
                  data-testid="dingtalk-sync-title"
                  :placeholder="t('dingtalkApprovalSync.titlePlaceholder')"
                />
              </ElFormItem>
              <ElFormItem
                class="dingtalk-sync-create__full"
                prop="summary"
                :label="t('dingtalkApprovalSync.fields.summary')"
              >
                <ElInput
                  v-model="createForm.summary"
                  maxlength="2000"
                  data-testid="dingtalk-sync-summary"
                  type="textarea"
                  :rows="2"
                  :placeholder="t('dingtalkApprovalSync.summaryPlaceholder')"
                />
              </ElFormItem>
              <ElFormItem class="dingtalk-sync-create__full">
                <ElButton
                  type="primary"
                  :loading="saving || prefilling"
                  data-testid="dingtalk-sync-create"
                  @click="createSync"
                >
                  {{ t('dingtalkApprovalSync.register') }}
                </ElButton>
              </ElFormItem>
            </ElForm>
          </ElCard>
        </template>

        <ElCard
          class="dingtalk-sync-detail art-form-card"
          shadow="never"
          data-testid="dingtalk-sync-detail"
        >
          <template #header>
            <h2>{{ t('dingtalkApprovalSync.detailTitle') }}</h2>
          </template>

          <p v-if="!selected" class="art-empty-state dingtalk-sync-detail__empty">
            {{ t('dingtalkApprovalSync.selectDetail') }}
          </p>

          <template v-else>
            <dl class="sync-detail">
              <dt>{{ t('dingtalkApprovalSync.fields.status') }}</dt>
              <dd>
                <ElTag size="small" :type="statusTone(selected.statusKey)">
                  {{ statusText(selected.statusKey) }}
                </ElTag>
              </dd>
              <dt>{{ t('dingtalkApprovalSync.fields.processInstanceId') }}</dt>
              <dd translate="no">{{ selected.dingTalkProcessInstanceId ?? '—' }}</dd>
              <dt>{{ t('dingtalkApprovalSync.fields.externalStatus') }}</dt>
              <dd translate="no">{{ selected.externalStatusKey ?? '—' }}</dd>
              <dt>{{ t('dingtalkApprovalSync.fields.externalResult') }}</dt>
              <dd translate="no">{{ selected.externalResultKey ?? '—' }}</dd>
              <dt>{{ t('dingtalkApprovalSync.fields.lastError') }}</dt>
              <dd translate="no">{{ selected.lastErrorCode ?? '—' }}</dd>
            </dl>
            <PermissionGate code="notifications.dingtalk_approval_sync.reconcile">
              <ElForm
                v-if="selected.canReconcile"
                data-testid="dingtalk-reconcile-form"
                label-position="top"
                :disabled="writing || !ready"
                @submit.prevent="reconcileSelected"
              >
                <ElFormItem :label="t('dingtalkApprovalSync.fields.processInstanceId')" required>
                  <ElInput v-model="reconciliation.processInstanceId" maxlength="128" data-testid="dingtalk-reconcile-instance" />
                </ElFormItem>
                <ElFormItem :label="t('dingtalkApprovalSync.evidenceReference')" required>
                  <ElInput v-model="reconciliation.evidenceReference" maxlength="160" data-testid="dingtalk-reconcile-evidence" />
                </ElFormItem>
                <ElButton
                  type="primary"
                  native-type="submit"
                  :loading="reconciling"
                  :disabled="writing || !ready"
                  data-testid="dingtalk-reconcile-submit"
                >{{ t('dingtalkApprovalSync.reconcile') }}</ElButton>
              </ElForm>
            </PermissionGate>
            <PermissionGate code="notifications.dingtalk_approval_sync.retry">
              <ElButton
                v-if="canRetryStatus(selected.statusKey)"
                type="warning"
                :loading="retrying"
                :disabled="writing || !ready"
                data-testid="dingtalk-sync-retry"
                @click="retrySelected"
              >
                {{ t('dingtalkApprovalSync.retry') }}
              </ElButton>
            </PermissionGate>
          </template>
        </ElCard>
      </div>
    </div>
  </section>
</template>

<style scoped>
.dingtalk-approval-sync-view {
  min-height: 0;
  overflow: auto;
}

.dingtalk-sync-notice {
  margin-bottom: 0;
}

.dingtalk-sync-layout {
  display: flex;
  flex: 1;
  gap: 12px;
  min-height: 0;
}

.dingtalk-sync-list {
  flex: 1 1 0;
  display: flex;
  flex-direction: column;
  min-width: 0;
  min-height: 0;
}

.dingtalk-sync-list :deep(.el-card__body) {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-height: 0;
  padding-top: 0;
}

.dingtalk-sync-list :deep(.el-card__header) {
  padding: 12px 16px;
}

.dingtalk-sync-list__header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}

.dingtalk-sync-list__header h2 {
  margin: 0;
  font-size: 16px;
  font-weight: 600;
}

.dingtalk-sync-table-wrap {
  flex: 1;
  min-height: 200px;
}

.dingtalk-sync-table :deep(.el-table__row) {
  cursor: pointer;
}

.dingtalk-sync-table__title {
  padding: 0;
  border: none;
  background: none;
  color: var(--el-color-primary);
  font: inherit;
  text-align: left;
  cursor: pointer;
}

.dingtalk-sync-list__pagination {
  display: flex;
  justify-content: flex-end;
  padding-top: 12px;
}

.dingtalk-sync-side {
  flex: 0 0 360px;
  display: flex;
  flex-direction: column;
  gap: 12px;
  min-width: 0;
  overflow: auto;
  max-width: 420px;
}

.dingtalk-sync-create :deep(.el-card__header),
.dingtalk-sync-detail :deep(.el-card__header) {
  padding: 12px 16px;
}

.dingtalk-sync-create :deep(.el-card__header) h2,
.dingtalk-sync-detail :deep(.el-card__header) h2 {
  margin: 0;
  font-size: 16px;
  font-weight: 600;
}

.dingtalk-sync-create :deep(.el-card__body),
.dingtalk-sync-detail :deep(.el-card__body) {
  padding: 12px 16px 16px;
}

.dingtalk-sync-create__grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 10px 12px;
  align-items: start;
}

.dingtalk-sync-create__grid :deep(.el-form-item) {
  margin-bottom: 0;
}

.dingtalk-sync-create__grid :deep(.el-form-item__label) {
  padding-bottom: 4px;
  line-height: 1.3;
}

.dingtalk-sync-create__grid :deep(.el-form-item__error) {
  position: static;
  flex-basis: 100%;
  line-height: 1.4;
}

.dingtalk-sync-create, .dingtalk-sync-detail {
  flex-shrink: 0;
}

.dingtalk-sync-create__full {
  grid-column: 1 / -1;
}

.dingtalk-sync-detail__empty {
  margin: 16px 0;
}

.sync-detail {
  display: grid;
  grid-template-columns: 120px 1fr;
  gap: 8px 12px;
  margin: 0 0 16px;
}

.sync-detail dt {
  margin: 0;
  color: var(--el-text-color-secondary);
  font-size: 12px;
  font-weight: 400;
}

.sync-detail dd {
  margin: 0;
  overflow-wrap: anywhere;
  font-size: 14px;
}

@media (max-width: 960px) {
  .dingtalk-sync-layout {
    flex-direction: column;
    overflow-y: auto;
  }

  .dingtalk-sync-list {
    flex: none;
    min-height: 320px;
  }

  .dingtalk-sync-side {
    overflow: visible;
    flex: none;
    max-width: none;
    width: 100%;
  }

  .dingtalk-sync-create__grid {
    grid-template-columns: 1fr;
  }
}
</style>
