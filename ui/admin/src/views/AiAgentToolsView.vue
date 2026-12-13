<script setup lang="ts">
import { computed, onActivated, onBeforeUnmount, onDeactivated, ref, watch } from 'vue';
import {
  ElAlert,
  ElCard,
  ElInput,
  ElOption,
  ElPagination,
  ElSelect,
  ElTable,
  ElTableColumn,
  ElTabPane,
  ElTabs,
  ElTag
} from 'element-plus';
import type { AiAgentToolCallListItem, AiAgentToolCatalogItem, FullNetProblemDetails } from '@fullnet/client-contracts';
import { isFullNetProblemDetails } from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import { isEffectiveSessionContext } from '../auth/tenant-session-context';
import PermissionGate from '../components/PermissionGate.vue';
import ArtTableHeader from '../framework/art-design/components/ArtTableHeader.vue';
import { useArtCrudTableLayout } from '../framework/art-design/composables/useArtCrudTableLayout';
import { useAdminI18n } from '../i18n/adminI18n';
import { listAiAgentToolCalls, listAiAgentTools } from '../api/ai-agent-tools';

defineOptions({ name: 'AiAgentToolsView' });

const { t } = useAdminI18n();
const session = useSessionStore();
const canRead = computed(() => session.state === 'authenticated' && !session.switching
  && isEffectiveSessionContext(session.currentUser) && session.can('ai.tools.catalog.read'));
const canAudit = computed(() => canRead.value && session.currentUser?.scope === 'host'
  && session.can('ai.tools.calls.read'));
const active = ref(true);
let request: AbortController | undefined;
const activeTab = ref('catalog');
const catalogItems = ref<AiAgentToolCatalogItem[]>([]);
const callItems = ref<AiAgentToolCallListItem[]>([]);
const callTotal = ref(0);
const callPage = ref(1);
const callPageSize = ref(20);
const loading = ref(false);
const problem = ref<FullNetProblemDetails>();
const filterToolName = ref('');
const filterStatusKey = ref('');

const {
  tableMainRef,
  tableHeight,
  tableSize,
  tableZebra,
  tableBorder,
  tableHeaderBackground,
  tableHeaderCellStyle,
  updateTableHeight
} = useArtCrudTableLayout();

const statusOptions = computed(() => [
  { value: '', label: t('aiAgentTools.filterAll') },
  { value: 'succeeded', label: t('aiAgentTools.statusSucceeded') },
  { value: 'failed', label: t('aiAgentTools.statusFailed') },
  { value: 'denied', label: t('aiAgentTools.statusDenied') }
]);

function toProblem(error: unknown, fallbackKey: Parameters<typeof t>[0]): FullNetProblemDetails {
  return isFullNetProblemDetails(error)
    ? error
    : { code: 'client.request_failed', title: t(fallbackKey), status: 500, type: 'about:blank' };
}

function sideEffectTagType(key: string): 'success' | 'info' | 'warning' {
  if (key === 'none') {
    return 'info';
  }
  if (key === 'read') {
    return 'success';
  }
  return 'warning';
}

function statusTagType(key: string): 'success' | 'danger' | 'warning' {
  if (key === 'succeeded') {
    return 'success';
  }
  if (key === 'denied') {
    return 'warning';
  }
  return 'danger';
}

async function loadActiveTab(): Promise<void> {
  request?.abort();
  const audit = activeTab.value === 'audit';
  if (!active.value || !canRead.value || (audit && !canAudit.value)) return;
  const controller = new AbortController();
  request = controller;
  const { signal } = controller;
  loading.value = true;
  problem.value = undefined;
  try {
    if (!audit) {
      const items = await listAiAgentTools(signal);
      if (!signal.aborted) catalogItems.value = items;
      return;
    }
    const result = await listAiAgentToolCalls({
      page: callPage.value,
      pageSize: callPageSize.value,
      toolName: filterToolName.value.trim() || undefined,
      statusKey: filterStatusKey.value || undefined
    }, signal);
    if (signal.aborted || !canAudit.value) return;
    callItems.value = result.items;
    callTotal.value = result.total;
    await updateTableHeight();
  } catch (error: unknown) {
    if (!signal.aborted) problem.value = toProblem(error, 'aiAgentTools.loadFailed');
  } finally {
    if (request === controller) loading.value = false;
  }
}

function onCallPageChange(page: number): void {
  callPage.value = page;
  void loadActiveTab();
}

function applyCallFilters(): void {
  callPage.value = 1;
  void loadActiveTab();
}

// 调用摘要仅属当前宿主会话，离开缓存页面或撤权后立即销毁，忽略迟到响应。
watch([active, canRead, canAudit, () => session.currentUser?.sessionId, () => session.currentUser?.id,
  () => session.currentUser?.scope], () => {
  request?.abort();
  loading.value = false;
  problem.value = undefined;
  activeTab.value = 'catalog';
  catalogItems.value = [];
  callItems.value = [];
  callTotal.value = 0;
  callPage.value = 1;
  filterToolName.value = '';
  filterStatusKey.value = '';
  if (active.value && canRead.value) void loadActiveTab();
}, { immediate: true, flush: 'sync' });
onActivated(() => { active.value = true; });
onDeactivated(() => { active.value = false; });
onBeforeUnmount(() => { request?.abort(); });
</script>

<template>
  <section v-if="canRead" class="ai-agent-tools-view art-page-stack art-full-height" :aria-busy="loading">
    <div class="ai-agent-tools-heading-row">
      <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t('aiAgentTools.title') }}</h1>
      <PermissionGate code="ai.agent_runs.read">
        <router-link class="ai-agent-tools-runs-link" to="/ai/agent-runs">{{ t('navigation.aiAgentRuns.title') }}</router-link>
      </PermissionGate>
    </div>

    <el-alert
      v-if="problem"
      type="error"
      :title="problem.title"
      :description="problem.detail"
      show-icon
      class="art-page-alert"
    />

    <el-card class="art-full-height-card" shadow="never">
      <el-tabs v-model="activeTab" @tab-change="loadActiveTab">
        <el-tab-pane :label="t('aiAgentTools.tabCatalog')" name="catalog">
          <el-table :data="catalogItems" stripe border>
            <el-table-column prop="toolName" :label="t('aiAgentTools.fieldToolName')" min-width="180" />
            <el-table-column prop="displayName" :label="t('aiAgentTools.fieldDisplayName')" min-width="140" />
            <el-table-column prop="description" :label="t('aiAgentTools.fieldDescription')" min-width="220" />
            <el-table-column prop="permissionCode" :label="t('aiAgentTools.fieldPermission')" min-width="180" />
            <el-table-column :label="t('aiAgentTools.fieldSideEffect')" width="120">
              <template #default="{ row }">
                <el-tag :type="sideEffectTagType(row.sideEffectKey)">{{ row.sideEffectKey }}</el-tag>
              </template>
            </el-table-column>
            <el-table-column prop="mcpExposureKey" :label="t('aiAgentTools.fieldMcpExposure')" width="120" />
            <el-table-column :label="t('aiAgentTools.fieldEnabled')" width="90">
              <template #default="{ row }">
                <el-tag :type="row.isEnabled ? 'success' : 'info'">
                  {{ row.isEnabled ? t('aiAgentTools.enabledYes') : t('aiAgentTools.enabledNo') }}
                </el-tag>
              </template>
            </el-table-column>
          </el-table>
        </el-tab-pane>

        <el-tab-pane v-if="canAudit" :label="t('aiAgentTools.tabAudit')" name="audit">
          <ArtTableHeader @refresh="loadActiveTab">
            <template #left>
              <el-input
                v-model="filterToolName"
                :placeholder="t('aiAgentTools.filterToolName')"
                clearable
                style="width: 220px"
                @keyup.enter="applyCallFilters"
              />
              <el-select v-model="filterStatusKey" style="width: 160px" @change="applyCallFilters">
                <el-option
                  v-for="option in statusOptions"
                  :key="option.value"
                  :label="option.label"
                  :value="option.value"
                />
              </el-select>
            </template>
          </ArtTableHeader>

          <div ref="tableMainRef" class="art-table-main">
            <el-table
              :data="callItems"
              :height="tableHeight"
              :size="tableSize"
              :stripe="tableZebra"
              :border="tableBorder"
              :header-cell-style="tableHeaderCellStyle"
              :header-cell-class-name="() => (tableHeaderBackground ? 'is-header-background' : '')"
            >
              <el-table-column prop="createdAtUtc" :label="t('aiAgentTools.fieldCreatedAt')" min-width="180" />
              <el-table-column prop="toolName" :label="t('aiAgentTools.fieldToolName')" min-width="160" />
              <el-table-column :label="t('aiAgentTools.fieldStatus')" width="110">
                <template #default="{ row }">
                  <el-tag :type="statusTagType(row.statusKey)">{{ row.statusKey }}</el-tag>
                </template>
              </el-table-column>
              <el-table-column prop="durationMs" :label="t('aiAgentTools.fieldDurationMs')" width="100" />
              <el-table-column prop="actorUserId" :label="t('aiAgentTools.fieldActorUserId')" min-width="220" />
              <el-table-column prop="tenantId" :label="t('aiAgentTools.fieldTenantId')" min-width="220" />
              <el-table-column prop="inputSummary" :label="t('aiAgentTools.fieldInputSummary')" min-width="200" />
              <el-table-column prop="outputSummary" :label="t('aiAgentTools.fieldOutputSummary')" min-width="200" />
              <el-table-column prop="errorCode" :label="t('aiAgentTools.fieldErrorCode')" min-width="160" />
              <el-table-column prop="traceId" :label="t('aiAgentTools.fieldTraceId')" min-width="180" />
            </el-table>
          </div>

          <el-pagination
            v-model:current-page="callPage"
            v-model:page-size="callPageSize"
            layout="total, prev, pager, next"
            :total="callTotal"
            @current-change="onCallPageChange"
          />
        </el-tab-pane>
      </el-tabs>
    </el-card>
  </section>
</template>

<style scoped>
.ai-agent-tools-heading-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}

.ai-agent-tools-runs-link {
  font-size: 14px;
  white-space: nowrap;
}
</style>
