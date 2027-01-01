<script setup lang="ts">
import { translateRuntimeMessage } from '../i18n/runtimeMessage';
import { computed, onMounted, ref } from 'vue';
import { useRoute } from 'vue-router';
import { ElAlert, ElButton, ElCard, ElInput, ElOption, ElSelect, ElTag } from 'element-plus';
import { isFullNetProblemDetails, type FullNetProblemDetails } from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import PermissionGate from '../components/PermissionGate.vue';
import {
  cancelDataApprovalRequest,
  createDataApprovalRequest,
  getDataApprovalRequest,
  listDataApprovalRequests,
  retryDataApprovalRequest,
  retryDataApprovalApplyRequest,
  type DataApprovalRequestResponse
} from '../api/data-approval-requests';
import { listDataApprovalScenarios, type DataApprovalScenarioResponse } from '../api/data-approval-scenarios';

const session = useSessionStore();
const route = useRoute();
const { t } = useAdminI18n();
const requests = ref<DataApprovalRequestResponse[]>([]);
const scenarios = ref<DataApprovalScenarioResponse[]>([]);
const selectedRequestId = ref<string>();
const selectedRequest = ref<DataApprovalRequestResponse>();
const scenarioKey = ref('');
const targetEntityId = ref('');
const proposedChangeJson = ref('');
const changeExample = computed(() => ['serial_numbers.host_rule.disable', 'serial_numbers.host_rule.enable'].includes(scenarioKey.value)
  ? '{"version":1}'
  : '{"displayName":"Updated rule","description":null,"scope":0,"resetInterval":1,"pattern":"INV-{sequence:5}","minimumValue":1,"maximumValue":99999,"displayOrder":10,"isEnabled":true,"version":1}');
const idempotencyKey = ref('');
const loading = ref(false);
const changing = ref(false);
const problem = ref<FullNetProblemDetails>();
const canCreate = computed(() => session.can('data_approvals.requests.create'));
const targetValid = computed(() => {
  const id = targetEntityId.value.trim();
  return /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(id) && id !== '00000000-0000-0000-0000-000000000000';
});
const changeValid = computed(() => {
  const json = proposedChangeJson.value.trim();
  if (json.length > 65536) return false;
  try {
    const value: unknown = JSON.parse(json);
    return !!value && typeof value === 'object' && !Array.isArray(value);
  } catch {
    return false;
  }
});
const canSubmit = computed(() => canCreate.value && !loading.value && !changing.value &&
  scenarios.value.some(item => item.scenarioKey === scenarioKey.value) && targetValid.value && changeValid.value);
const canCancel = computed(() => session.can('data_approvals.requests.cancel'));
const canRetry = computed(() => session.can('data_approvals.requests.retry'));
const canRetryApply = computed(() => session.can('data_approvals.requests.retry_apply'));

onMounted(async () => {
  await load();
  const requestId = typeof route.query.requestId === 'string' ? route.query.requestId : undefined;
  if (requestId) {
    await selectRequest(requestId);
  }
});

async function load(): Promise<void> {
  loading.value = true;
  problem.value = undefined;
  try {
    const [result, scenarioList] = await Promise.all([
      listDataApprovalRequests({ page: 1, pageSize: 20 }),
      listDataApprovalScenarios()
    ]);
    requests.value = result.items;
    scenarios.value = scenarioList.filter(item => item.isRegistered && item.isEnabled);
    if (!scenarios.value.some(item => item.scenarioKey === scenarioKey.value)) {
      scenarioKey.value = scenarios.value.length === 1 ? scenarios.value[0].scenarioKey : '';
    }
  } catch (error: unknown) {
    problem.value = toProblem(error, 'dataApprovalRequests.loadFailed');
  } finally {
    loading.value = false;
  }
}

async function selectRequest(id: string): Promise<void> {
  selectedRequestId.value = id;
  loading.value = true;
  problem.value = undefined;
  try {
    selectedRequest.value = await getDataApprovalRequest(id);
  } catch (error: unknown) {
    problem.value = toProblem(error, 'dataApprovalRequests.loadFailed');
  } finally {
    loading.value = false;
  }
}

async function submitCreate(): Promise<void> {
  if (!canSubmit.value) return;
  changing.value = true;
  problem.value = undefined;
  try {
    const created = await createDataApprovalRequest({
      scenarioKey: scenarioKey.value,
      targetEntityId: targetEntityId.value.trim(),
      proposedChangeJson: proposedChangeJson.value,
      idempotencyKey: idempotencyKey.value.trim() || crypto.randomUUID()
    });
    await load();
    await selectRequest(created.id);
  } catch (error: unknown) {
    problem.value = toProblem(error, 'dataApprovalRequests.operationFailed');
  } finally {
    changing.value = false;
  }
}

async function submitCancel(): Promise<void> {
  if (!selectedRequest.value) return;
  changing.value = true;
  problem.value = undefined;
  try {
    selectedRequest.value = await cancelDataApprovalRequest(selectedRequest.value.id, {
      idempotencyKey: crypto.randomUUID()
    });
    await load();
  } catch (error: unknown) {
    problem.value = toProblem(error, 'dataApprovalRequests.operationFailed');
  } finally {
    changing.value = false;
  }
}

async function submitRetry(): Promise<void> {
  if (!selectedRequest.value) return;
  changing.value = true;
  problem.value = undefined;
  try {
    selectedRequest.value = await retryDataApprovalRequest(selectedRequest.value.id, {
      version: selectedRequest.value.version
    });
    await load();
  } catch (error: unknown) {
    problem.value = toProblem(error, 'dataApprovalRequests.operationFailed');
  } finally {
    changing.value = false;
  }
}

async function submitRetryApply(): Promise<void> {
  if (!selectedRequest.value) return;
  changing.value = true;
  problem.value = undefined;
  try {
    selectedRequest.value = await retryDataApprovalApplyRequest(selectedRequest.value.id, {
      version: selectedRequest.value.version
    });
    await load();
  } catch (error: unknown) {
    problem.value = toProblem(error, 'dataApprovalRequests.operationFailed');
  } finally {
    changing.value = false;
  }
}

function showRecovery(request: DataApprovalRequestResponse): boolean {
  return request.recoveryStatusKey !== 'none' || (request.statusKey === 'pending' && !request.workflowInstanceId);
}

function canShowRetry(request: DataApprovalRequestResponse): boolean {
  return request.statusKey === 'pending'
    && !request.workflowInstanceId
    && request.recoveryStatusKey !== 'none'
    && request.recoveryStatusKey !== 'failed_terminal';
}

function applicationStatusLabel(applicationStatusKey: string): string {
  const key = `dataApprovalRequests.applicationStatus.${applicationStatusKey}`;
  const translated = translateRuntimeMessage(t, key);
  return translated === key ? applicationStatusKey : translated;
}

function showApplication(request: DataApprovalRequestResponse): boolean {
  return request.applicationStatusKey !== 'none' && request.applicationStatusKey !== 'applied';
}

function canShowRetryApply(request: DataApprovalRequestResponse): boolean {
  return request.statusKey === 'in_review'
    && (request.applicationStatusKey === 'pending_apply' || request.applicationStatusKey === 'failed_retryable');
}

function recoveryStatusLabel(recoveryStatusKey: string): string {
  const key = `dataApprovalRequests.recoveryStatus.${recoveryStatusKey}`;
  const translated = translateRuntimeMessage(t, key);
  return translated === key ? recoveryStatusKey : translated;
}

function statusTagType(statusKey: string): 'success' | 'warning' | 'danger' | 'info' {
  if (statusKey === 'approved') return 'success';
  if (statusKey === 'rejected' || statusKey === 'cancelled') return 'danger';
  if (statusKey === 'in_review') return 'warning';
  return 'info';
}

function toProblem(error: unknown, fallbackCode: string): FullNetProblemDetails {
  if (isFullNetProblemDetails(error)) return error;
  return { type: 'about:blank', status: 500, code: fallbackCode, title: fallbackCode };
}
</script>

<template>
  <section class="page-shell">
    <header class="page-header">
      <p class="eyebrow">{{ t('dataApprovalRequests.eyebrow') }}</p>
      <h1>{{ t('dataApprovalRequests.title') }}</h1>
      <p>{{ t('dataApprovalRequests.description') }}</p>
    </header>

    <p v-if="problem" role="alert" class="problem-banner">{{ problem.code }}</p>

    <ElCard>
      <template #header>{{ t('dataApprovalRequests.listTitle') }}</template>
      <div v-if="loading && !requests.length">{{ t('common.loading') }}</div>
      <div v-else-if="!requests.length">{{ t('dataApprovalRequests.emptyList') }}</div>
      <ul v-else class="request-list">
        <li v-for="item in requests" :key="item.id">
          <button
            type="button"
            data-testid="data-approval-load"
            @click="selectRequest(item.id)"
          >
            <strong>{{ item.scenarioKey }}</strong>
            <ElTag :type="statusTagType(item.statusKey)" data-testid="data-approval-status">
              {{ item.statusKey }}
            </ElTag>
          </button>
        </li>
      </ul>
    </ElCard>

    <PermissionGate code="data_approvals.requests.create">
      <ElCard>
        <template #header>{{ t('dataApprovalRequests.createTitle') }}</template>
        <ElAlert
          v-if="!loading && !problem && !scenarios.length"
          data-testid="data-approval-no-scenario" type="info" :closable="false"
          :title="t('dataApprovalRequests.noScenario')"
        />
        <div v-if="scenarios.length" class="form-grid">
          <label>{{ t('dataApprovalRequests.fieldScenario') }}
            <ElSelect v-model="scenarioKey" :disabled="changing" data-testid="data-approval-scenario">
              <ElOption
                v-for="item in scenarios"
                :key="item.scenarioKey"
                :value="item.scenarioKey"
                :label="item.scenarioKey === 'serial_numbers.host_rule.update'
                  ? t('dataApprovalRequests.scenarioSerialRuleUpdate')
                  : item.scenarioKey === 'serial_numbers.host_rule.enable'
                    ? t('dataApprovalRequests.scenarioSerialRuleEnable')
                  : item.scenarioKey === 'serial_numbers.host_rule.disable'
                    ? t('dataApprovalRequests.scenarioSerialRuleDisable')
                    : item.scenarioKey"
              />
            </ElSelect>
          </label>
          <label>{{ t('dataApprovalRequests.fieldTargetEntityId') }}
            <ElInput v-model="targetEntityId" data-testid="data-approval-target-id" :aria-invalid="!targetValid" />
            <small v-if="!targetValid">{{ t('dataApprovalRequests.targetHint') }}</small>
          </label>
          <label>{{ t('dataApprovalRequests.fieldProposedChangeJson') }}
            <ElInput v-model="proposedChangeJson" type="textarea" :rows="6" :placeholder="changeExample" data-testid="data-approval-proposed-json" :aria-invalid="!changeValid" />
            <small v-if="!changeValid">{{ t('dataApprovalRequests.jsonHint') }}</small>
          </label>
          <label>{{ t('dataApprovalRequests.fieldIdempotencyKey') }}
            <ElInput v-model="idempotencyKey" maxlength="128" data-testid="data-approval-idempotency-key" />
          </label>
        </div>
        <ElButton
          v-if="canCreate"
          type="primary"
          data-testid="data-approval-create"
          :disabled="!canSubmit"
          :loading="changing"
          @click="submitCreate"
        >
          {{ t('dataApprovalRequests.create') }}
        </ElButton>
      </ElCard>
    </PermissionGate>

    <ElCard v-if="selectedRequest">
      <template #header>{{ t('dataApprovalRequests.detailTitle') }}</template>
      <p data-testid="data-approval-detail-status">
        {{ t('dataApprovalRequests.fieldStatus') }}:
        <ElTag :type="statusTagType(selectedRequest.statusKey)">{{ selectedRequest.statusKey }}</ElTag>
      </p>
      <p data-testid="data-approval-detail-workflow">
        {{ t('dataApprovalRequests.fieldWorkflowInstanceId') }}: {{ selectedRequest.workflowInstanceId ?? '—' }}
      </p>
      <template v-if="showRecovery(selectedRequest)">
        <p data-testid="data-approval-detail-recovery">
          {{ t('dataApprovalRequests.fieldRecoveryStatus') }}:
          {{ recoveryStatusLabel(selectedRequest.recoveryStatusKey) }}
        </p>
        <p
          v-if="selectedRequest.lastFailureCode || selectedRequest.lastFailureMessage"
          data-testid="data-approval-detail-failure"
        >
          {{ t('dataApprovalRequests.fieldLastFailure') }}:
          {{ selectedRequest.lastFailureCode ?? '—' }}
          <span v-if="selectedRequest.lastFailureMessage"> — {{ selectedRequest.lastFailureMessage }}</span>
        </p>
      </template>
      <template v-if="showApplication(selectedRequest)">
        <p data-testid="data-approval-detail-application">
          {{ t('dataApprovalRequests.fieldApplicationStatus') }}:
          {{ applicationStatusLabel(selectedRequest.applicationStatusKey) }}
        </p>
        <p
          v-if="selectedRequest.lastApplicationFailureCode || selectedRequest.lastApplicationFailureMessage"
          data-testid="data-approval-detail-application-failure"
        >
          {{ t('dataApprovalRequests.fieldLastApplicationFailure') }}:
          {{ selectedRequest.lastApplicationFailureCode ?? '—' }}
          <span v-if="selectedRequest.lastApplicationFailureMessage"> — {{ selectedRequest.lastApplicationFailureMessage }}</span>
        </p>
      </template>
      <pre data-testid="data-approval-before">{{ selectedRequest.beforeSnapshotJson ?? '—' }}</pre>
      <pre data-testid="data-approval-after">{{ selectedRequest.afterSnapshotJson }}</pre>
      <PermissionGate code="data_approvals.requests.retry">
        <ElButton
          v-if="canRetry && canShowRetry(selectedRequest)"
          type="warning"
          data-testid="data-approval-retry"
          :loading="changing"
          @click="submitRetry"
        >
          {{ t('dataApprovalRequests.retry') }}
        </ElButton>
      </PermissionGate>
      <PermissionGate code="data_approvals.requests.retry_apply">
        <ElButton
          v-if="canRetryApply && canShowRetryApply(selectedRequest)"
          type="warning"
          data-testid="data-approval-retry-apply"
          :loading="changing"
          @click="submitRetryApply"
        >
          {{ t('dataApprovalRequests.retryApply') }}
        </ElButton>
      </PermissionGate>
      <PermissionGate code="data_approvals.requests.cancel">
        <ElButton
          v-if="canCancel && (selectedRequest.statusKey === 'pending' || selectedRequest.statusKey === 'in_review')"
          type="danger"
          data-testid="data-approval-cancel"
          :loading="changing"
          @click="submitCancel"
        >
          {{ t('dataApprovalRequests.cancel') }}
        </ElButton>
      </PermissionGate>
    </ElCard>
  </section>
</template>

<style scoped>
.request-list { list-style: none; padding: 0; margin: 0; }
.request-list button { display: flex; gap: 0.75rem; align-items: center; width: 100%; text-align: left; padding: 0.5rem 0; background: none; border: 0; cursor: pointer; }
.form-grid { display: grid; gap: 1rem; margin-bottom: 1rem; }
pre { white-space: pre-wrap; background: var(--el-fill-color-light); padding: 0.75rem; border-radius: 0.5rem; }
</style>
