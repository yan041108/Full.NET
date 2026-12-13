<script setup lang="ts">
import { computed, onActivated, onBeforeUnmount, onDeactivated, onMounted, reactive, ref, watch } from 'vue';
import {
  ElButton,
  ElAlert,
  ElCard,
  ElEmpty,
  ElForm,
  ElFormItem,
  ElInput,
  ElInputNumber,
  ElMessage,
  ElMessageBox,
  ElPagination,
  ElSelect,
  ElOption,
  ElSwitch,
  ElTable,
  ElTableColumn,
  ElTag
} from 'element-plus';
import { Plus } from '@element-plus/icons-vue';
import type { FormInstance, FormItemRule, FormRules } from 'element-plus';
import { isFullNetProblemDetails, type FullNetProblemDetails, type RegistrationPolicy, type RegistrationMode, type RegistrationWay } from '@fullnet/client-contracts';
import ArtFormDialog from '../framework/art-design/components/ArtFormDialog.vue';
import ArtSearchBar, { type ArtSearchBarItem } from '../framework/art-design/components/ArtSearchBar.vue';
import ArtTableActionButton from '../framework/art-design/components/ArtTableActionButton.vue';
import ArtTableActionGroup from '../framework/art-design/components/ArtTableActionGroup.vue';
import ArtTableHeader from '../framework/art-design/components/ArtTableHeader.vue';
import { useArtCrudTableLayout } from '../framework/art-design/composables/useArtCrudTableLayout';
import { showProblem } from '../feedback/fullNetMessage';
import { useSessionStore } from '../auth/session';
import PermissionGate from '../components/PermissionGate.vue';
import { useAdminI18n } from '../i18n/adminI18n';
import { registrationPolicyText } from '../i18n/registration-policy';
import { usePermission } from '../auth/permission';
import {
  createRegistrationWay,
  deleteRegistrationWay,
  getRegistrationPolicy,
  listRegistrationWays,
  updateRegistrationPolicy,
  updateRegistrationWay
} from '../api/registration-ways';

defineOptions({ name: 'RegistrationWaysView' });

type EditorMode = 'create' | 'edit';

const { t, locale } = useAdminI18n();
const { can } = usePermission();
const policyText = (key: Parameters<typeof registrationPolicyText>[1]) => registrationPolicyText(locale.value, key);
const canReadPolicy = computed(() => can('identity.registration_policy.read'));
const canUpdatePolicy = computed(() => canReadPolicy.value && can('identity.registration_policy.update'));
const policy = ref<RegistrationPolicy | null>(null);
const policySaving = ref(false);
const policyLoading = ref(false);
const policyMode = ref<RegistrationMode>(0);
const policyError = ref('');
const policyUnconfirmed = ref(false);
const registrationLink = ref('');
const registrationLinkOpen = ref(false);
const copyingLink = ref(false);
const session = useSessionStore();
let disposed = false;
let inactive = false;
let viewGeneration = 0;
let policyRequest = 0;
let listRequest = 0;
// 会话与页面生命周期变化后，旧请求不能修改新页面状态或显示成功提示。
function invalidateView() {
  viewGeneration++; policyRequest++; listRequest++;
  policy.value = null; items.value = []; total.value = 0;
  policyLoading.value = false; policySaving.value = false; loading.value = false;
}
onBeforeUnmount(() => { disposed = true; invalidateView(); });
onDeactivated(() => { inactive = true; invalidateView(); });
onActivated(() => {
  if (!inactive) return;
  inactive = false; void loadPolicy(); void load();
});
watch([() => session.currentUser?.id, () => session.currentUser?.sessionId], () => {
  invalidateView();
  if (!disposed && !inactive) { void loadPolicy(); void load(); }
}, { flush: 'sync' });
const policyModeLabel = computed(() => policy.value ? t(([
  'registrationWays.modeDisabled', 'registrationWays.modeInvitationOnly', 'registrationWays.modeOpen'
] as const)[policy.value.registrationMode]) : t('registrationWays.policyUnavailable'));
const items = ref<RegistrationWay[]>([]);
const total = ref(0);
const page = ref(1);
const pageSize = ref(20);
const loading = ref(false);
const changing = ref(false);
const problem = ref<FullNetProblemDetails>();
const searchForm = ref<Record<string, string | undefined>>({});
const appliedFilters = ref({ tenantId: '', name: '' });
const editorOpen = ref(false);
const editorMode = ref<EditorMode>('create');
const editingWay = ref<RegistrationWay | null>(null);
const editorFormRef = ref<FormInstance>();
const editorForm = reactive({
  tenantId: '',
  name: '',
  code: '',
  isEnabled: true,
  roleId: '',
  organizationUnitId: '',
  positionId: '',
  sortOrder: 0,
  remark: ''
});

const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const codePattern = /^[a-z][a-z0-9-]{2,63}$/;
const maxNameLength = 128;
const maxRemarkLength = 256;

function requiredGuidRule(requiredMessage: string): FormItemRule {
  return {
    validator: (_rule, value, callback) => {
      const text = typeof value === 'string' ? value.trim() : '';
      if (!text) {
        callback(new Error(requiredMessage));
        return;
      }
      if (!guidPattern.test(text)) {
        callback(new Error(t('registrationWays.guidInvalid')));
        return;
      }
      callback();
    },
    trigger: ['blur', 'change']
  };
}

const editorRules = computed<FormRules>(() => ({
  tenantId: [requiredGuidRule(t('registrationWays.tenantIdRequired'))],
  name: [{
    validator: (_rule, value, callback) => {
      const text = typeof value === 'string' ? value.trim() : '';
      if (!text) {
        callback(new Error(t('registrationWays.nameRequired')));
        return;
      }
      if (text.length > maxNameLength) {
        callback(new Error(t('registrationWays.nameTooLong')));
        return;
      }
      callback();
    },
    trigger: ['blur', 'change']
  }],
  code: [{
    validator: (_rule, value, callback) => {
      const text = typeof value === 'string' ? value.trim() : '';
      if (!text) {
        callback(new Error(t('registrationWays.codeRequired')));
        return;
      }
      if (!codePattern.test(text)) {
        callback(new Error(t('registrationWays.codeInvalid')));
        return;
      }
      callback();
    },
    trigger: ['blur', 'change']
  }],
  roleId: [requiredGuidRule(t('registrationWays.roleIdRequired'))],
  organizationUnitId: [requiredGuidRule(t('registrationWays.organizationUnitIdRequired'))],
  positionId: [{
    validator: (_rule, value, callback) => {
      const text = typeof value === 'string' ? value.trim() : '';
      if (text && !guidPattern.test(text)) {
        callback(new Error(t('registrationWays.guidInvalid')));
        return;
      }
      callback();
    },
    trigger: ['blur', 'change']
  }],
  sortOrder: [{
    validator: (_rule, value, callback) => {
      if (typeof value !== 'number' || !Number.isInteger(value) || value < 0 || value > 2147483647) {
        callback(new Error(t('registrationWays.sortOrderInvalid')));
        return;
      }
      callback();
    },
    trigger: ['blur', 'change']
  }],
  remark: [{
    validator: (_rule, value, callback) => {
      const text = typeof value === 'string' ? value.trim() : '';
      if (text.length > maxRemarkLength) {
        callback(new Error(t('registrationWays.remarkTooLong')));
        return;
      }
      callback();
    },
    trigger: ['blur', 'change']
  }]
}));

function updateCode(value: string): void {
  editorForm.code = value.toLowerCase();
}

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

watchLoading(loading);

const searchItems = computed<ArtSearchBarItem[]>(() => [
  { key: 'tenantId', label: t('registrationWays.fieldTenantId'), type: 'input', placeholder: t('registrationWays.tenantIdPlaceholder') },
  { key: 'name', label: t('registrationWays.fieldName'), type: 'input', placeholder: t('registrationWays.nameSearchPlaceholder') }
]);

function rowIndex(index: number) {
  return (page.value - 1) * pageSize.value + index + 1;
}

function openRegistrationLink(way: RegistrationWay) {
  if (!can('identity.registration_ways.read') || !way.isEnabled) return;
  const url = new URL(window.location.href);
  url.search = '';
  url.hash = `/register?registrationWayId=${encodeURIComponent(way.id)}`;
  registrationLink.value = url.href;
  registrationLinkOpen.value = true;
}

async function copyRegistrationLink() {
  if (!registrationLink.value || copyingLink.value) return;
  copyingLink.value = true;
  try {
    await navigator.clipboard.writeText(registrationLink.value);
    ElMessage.success(policyText('copied'));
  } catch {
    ElMessage.error(policyText('copyFailed'));
  } finally { copyingLink.value = false; }
}

function selectRegistrationLink(event: Event) {
  if (event.target instanceof HTMLInputElement) event.target.select();
}

async function loadPolicy() {
  if (disposed || inactive || !canReadPolicy.value || policySaving.value || policyLoading.value) return;
  const request = ++policyRequest;
  policyLoading.value = true;
  policyError.value = '';
  try {
    const current = await getRegistrationPolicy();
    if (disposed || inactive || request !== policyRequest) return;
    if (!canReadPolicy.value) return;
    policy.value = current;
    policyMode.value = current.registrationMode;
    policyUnconfirmed.value = false;
  } catch (error: unknown) {
    if (disposed || inactive || request !== policyRequest) return;
    policyError.value = isFullNetProblemDetails(error) ? error.title || policyText('loadFailed') : policyText('loadFailed');
  } finally {
    if (request === policyRequest) policyLoading.value = false;
  }
}

async function savePolicy() {
  if (disposed || inactive || !policy.value || !canUpdatePolicy.value || policySaving.value || policyLoading.value
      || policyUnconfirmed.value || policyMode.value === policy.value.registrationMode) {
    return;
  }
  const request = ++policyRequest;
  policySaving.value = true;
  try {
    const result = await updateRegistrationPolicy({
      isPublicRegistrationEnabled: policyMode.value === 2,
      registrationMode: policyMode.value,
      version: policy.value.version
    });
    if (disposed || inactive || request !== policyRequest) return;
    policy.value = result;
    policyMode.value = policy.value.registrationMode;
    ElMessage.success(t('registrationWays.policyUpdateSuccess'));
  } catch (error: unknown) {
    if (disposed || inactive || request !== policyRequest) return;
    // 写入可能已提交；显式重新读取版本后才允许后续保存，避免覆盖他人的策略。
    policyUnconfirmed.value = true;
    policyError.value = isFullNetProblemDetails(error) ? error.title || policyText('saveFailed') : policyText('saveFailed');
  } finally {
    if (request === policyRequest) policySaving.value = false;
  }
}

async function load() {
  if (disposed || inactive) return;
  const generation = viewGeneration;
  const request = ++listRequest;
  loading.value = true;
  problem.value = undefined;
  try {
    const result = await listRegistrationWays({
      page: page.value,
      pageSize: pageSize.value,
      tenantId: appliedFilters.value.tenantId,
      nameContains: appliedFilters.value.name
    });
    if (disposed || inactive || generation !== viewGeneration || request !== listRequest) return;
    items.value = result.items;
    total.value = result.total;
    updateTableHeight();
  } catch (error) {
    if (!disposed && !inactive && generation === viewGeneration && request === listRequest) problem.value = error as FullNetProblemDetails;
  } finally {
    if (generation === viewGeneration && request === listRequest) loading.value = false;
  }
}

function applySearch(values: Record<string, string | undefined>) {
  appliedFilters.value = {
    tenantId: values.tenantId?.trim() ?? '',
    name: values.name?.trim() ?? ''
  };
  page.value = 1;
  void load();
}

function resetSearch() {
  searchForm.value = {};
  appliedFilters.value = { tenantId: '', name: '' };
  page.value = 1;
  void load();
}

function openCreate() {
  editorMode.value = 'create';
  editingWay.value = null;
  Object.assign(editorForm, {
    tenantId: appliedFilters.value.tenantId,
    name: '',
    code: '',
    isEnabled: true,
    roleId: '',
    organizationUnitId: '',
    positionId: '',
    sortOrder: 0,
    remark: ''
  });
  editorOpen.value = true;
}

function openEdit(way: RegistrationWay) {
  editorMode.value = 'edit';
  editingWay.value = way;
  Object.assign(editorForm, {
    tenantId: way.tenantId,
    name: way.name,
    code: way.code,
    isEnabled: way.isEnabled,
    roleId: way.roleId,
    organizationUnitId: way.organizationUnitId,
    positionId: way.positionId ?? '',
    sortOrder: way.sortOrder,
    remark: way.remark ?? ''
  });
  editorOpen.value = true;
}

async function submitEditor() {
  if (changing.value) return;
  const form = editorFormRef.value;
  if (!form) return;
  changing.value = true;
  try {
    const valid = await form.validate().catch(() => false);
    if (!valid || !editorOpen.value) return;
    if (editorMode.value === 'create') {
      await createRegistrationWay({
        tenantId: editorForm.tenantId.trim(),
        name: editorForm.name.trim(),
        code: editorForm.code.trim(),
        isEnabled: editorForm.isEnabled,
        roleId: editorForm.roleId.trim(),
        organizationUnitId: editorForm.organizationUnitId.trim(),
        positionId: editorForm.positionId.trim() || null,
        sortOrder: editorForm.sortOrder,
        remark: editorForm.remark.trim() || null
      });
      ElMessage.success(t('registrationWays.createSuccess'));
    } else if (editingWay.value) {
      await updateRegistrationWay(editingWay.value.id, {
        name: editorForm.name.trim(),
        code: editorForm.code.trim(),
        isEnabled: editorForm.isEnabled,
        roleId: editorForm.roleId.trim(),
        organizationUnitId: editorForm.organizationUnitId.trim(),
        positionId: editorForm.positionId.trim() || null,
        sortOrder: editorForm.sortOrder,
        remark: editorForm.remark.trim() || null,
        version: editingWay.value.version
      });
      ElMessage.success(t('registrationWays.updateSuccess'));
    }
    editorOpen.value = false;
    await load();
  } catch (error: unknown) {
    showProblem(error, t('registrationWays.saveFailed'));
  } finally {
    changing.value = false;
  }
}

async function confirmDelete(way: RegistrationWay) {
  await ElMessageBox.confirm(
    t('registrationWays.confirmDelete', { name: way.name }),
    { type: 'warning' }
  );
  changing.value = true;
  try {
    await deleteRegistrationWay(way.id);
    ElMessage.success(t('registrationWays.deleteSuccess'));
    await load();
  } finally {
    changing.value = false;
  }
}

onMounted(async () => {
  await Promise.all([loadPolicy(), load()]);
});
</script>

<template>
  <section class="registration-ways-view art-page-stack art-full-height" :aria-busy="loading">
    <ElCard v-if="canReadPolicy" class="registration-policy-card" shadow="never">
      <template #header>
        <span>{{ t('registrationWays.policyTitle') }}</span>
      </template>
      <div class="registration-policy-row">
        <ElSelect v-model="policyMode" :aria-label="policyText('mode')" data-testid="registration-policy-mode"
          :disabled="!canUpdatePolicy || !policy || policySaving || policyLoading || policyUnconfirmed">
          <ElOption :label="policyText('disabled')" :value="0" />
          <ElOption :label="policyText('invited')" :value="1" />
          <ElOption :label="policyText('open')" :value="2" />
        </ElSelect>
        <ElButton v-if="canUpdatePolicy" type="primary" :loading="policySaving" data-testid="registration-policy-save"
          :disabled="!policy || policyLoading || policyUnconfirmed || policyMode === policy.registrationMode"
          @click="savePolicy">{{ policyText('save') }}</ElButton>
        <ElButton :loading="policyLoading" :disabled="policySaving" @click="loadPolicy">{{ policyText('refresh') }}</ElButton>
      </div>
      <p class="registration-policy-hint">{{ t('registrationWays.policyScopeHint') }}</p>
      <ElAlert v-if="policyError" :title="policyError" type="error" :closable="false" show-icon />
      <ElAlert v-if="policyUnconfirmed" :title="policyText('unconfirmed')" type="warning" :closable="false" show-icon />
    </ElCard>

    <ArtSearchBar
      v-model="searchForm"
      :items="searchItems"
      :loading="loading"
      @search="applySearch"
      @reset="resetSearch"
    />

    <ElCard ref="tableMainRef" class="art-table-card art-full-height" shadow="never">
      <ArtTableHeader :title="t('registrationWays.title')">
        <template #left>
          <PermissionGate code="identity.registration_ways.create">
            <ElButton
              type="primary"
              :icon="Plus"
              data-testid="registration-ways-action-create"
              @click="openCreate"
            >
              {{ t('registrationWays.create') }}
            </ElButton>
          </PermissionGate>
        </template>
      </ArtTableHeader>

      <ElAlert
        v-if="problem"
        :title="problem.title || t('registrationWays.loadFailed')"
        type="error"
        show-icon
        :closable="false"
        class="registration-ways-list-alert"
      />

      <ElTable
        v-loading="loading"
        :data="items"
        :size="tableSize"
        :stripe="tableZebra"
        :border="tableBorder"
        :height="tableHeight"
        :header-cell-style="tableHeaderCellStyle"
        :header-cell-class-name="tableHeaderBackground ? 'art-table-header-background' : ''"
      >
        <template #empty>
          <ElEmpty :description="t('registrationWays.empty')">
            <PermissionGate code="identity.registration_ways.create">
              <ElButton type="primary" :icon="Plus" @click="openCreate">{{ t('registrationWays.create') }}</ElButton>
            </PermissionGate>
          </ElEmpty>
        </template>
        <ElTableColumn type="index" :index="rowIndex" width="64" />
        <ElTableColumn prop="name" :label="t('registrationWays.fieldName')" min-width="140" show-overflow-tooltip />
        <ElTableColumn prop="code" :label="t('registrationWays.fieldCode')" min-width="140" show-overflow-tooltip />
        <ElTableColumn prop="tenantId" :label="t('registrationWays.fieldTenantId')" min-width="220" show-overflow-tooltip />
        <ElTableColumn :label="t('registrationWays.status')" width="100">
          <template #default="{ row }">
            <ElTag :type="row.isEnabled ? 'success' : 'info'">
              {{ row.isEnabled ? t('registrationWays.statusEnabled') : t('registrationWays.statusDisabled') }}
            </ElTag>
          </template>
        </ElTableColumn>
        <ElTableColumn prop="sortOrder" :label="t('registrationWays.fieldSortOrder')" width="90" />
        <!-- @vue-generic {RegistrationWay} -->
          <ElTableColumn fixed="right" width="180">
          <template #default="{ row }">
            <ArtTableActionGroup>
              <PermissionGate v-if="row.isEnabled" code="identity.registration_ways.read">
                <ArtTableActionButton type="view" :title="policyText('link')" test-id="registration-way-link"
                  @click="openRegistrationLink(row)" />
              </PermissionGate>
              <PermissionGate code="identity.registration_ways.update">
                <ArtTableActionButton type="edit"
                  :title="t('registrationWays.edit')"
                  test-id="registration-ways-action-edit"
                  @click="openEdit(row)"
                />
              </PermissionGate>
              <PermissionGate code="identity.registration_ways.delete">
                <ArtTableActionButton type="delete"
                  :title="t('registrationWays.delete')"
                  test-id="registration-ways-action-delete"
                  @click="confirmDelete(row)"
                />
              </PermissionGate>
            </ArtTableActionGroup>
          </template>
        </ElTableColumn>
      </ElTable>

      <ElPagination
        v-model:current-page="page"
        v-model:page-size="pageSize"
        class="art-table-pagination"
        layout="total, sizes, prev, pager, next, jumper"
        :total="total"
        @change="load"
      />
    </ElCard>

    <ArtFormDialog v-model:open="registrationLinkOpen" :title="policyText('link')" :show-confirm="false" :cancel-label="policyText('close')">
      <ElAlert :title="policyText('linkHelp')" type="info" :closable="false" show-icon />
      <ElInput :model-value="registrationLink" :aria-label="policyText('link')" readonly @focus="selectRegistrationLink" />
      <ElButton data-testid="registration-link-copy" :loading="copyingLink" @click="copyRegistrationLink">{{ policyText('copy') }}</ElButton>
    </ArtFormDialog>

    <ArtFormDialog
      v-model:open="editorOpen"
      :title="editorMode === 'create' ? t('registrationWays.createTitle') : t('registrationWays.editTitle')"
      :saving="changing"
      confirm-test-id="registration-ways-editor-submit"
      width="min(760px, calc(100vw - 32px))"
      @confirm="submitEditor"
    >
      <ElForm ref="editorFormRef" :model="editorForm" :rules="editorRules" label-position="top" scroll-to-error class="registration-ways-editor-form art-dialog-form-grid">
        <ElAlert :title="t('registrationWays.dialogHelp')" type="info" :closable="false" show-icon class="registration-ways-editor-help art-dialog-form-grid__full" />
        <ElFormItem :label="t('registrationWays.fieldTenantId')" prop="tenantId" required class="art-dialog-form-grid__full">
          <ElInput v-if="editorMode === 'create'" v-model="editorForm.tenantId" :placeholder="t('registrationWays.tenantIdPlaceholder')" autocomplete="off" />
          <ElInput v-else :model-value="editorForm.tenantId" disabled />
          <div v-if="editorMode === 'edit'" class="registration-ways-editor-hint">{{ t('registrationWays.tenantIdImmutable') }}</div>
        </ElFormItem>
        <ElFormItem :label="t('registrationWays.fieldName')" prop="name" required>
          <ElInput v-model="editorForm.name" :placeholder="t('registrationWays.namePlaceholder')" :maxlength="maxNameLength" show-word-limit />
        </ElFormItem>
        <ElFormItem :label="t('registrationWays.fieldCode')" prop="code" required>
          <ElInput :model-value="editorForm.code" :placeholder="t('registrationWays.codePlaceholder')" maxlength="64"
            autocomplete="off" @update:model-value="value => updateCode(String(value))" />
          <div class="registration-ways-editor-hint">{{ t('registrationWays.codeRule') }}</div>
        </ElFormItem>
        <ElFormItem :label="t('registrationWays.fieldRoleId')" prop="roleId" required>
          <ElInput v-model="editorForm.roleId" :placeholder="t('registrationWays.roleIdPlaceholder')" autocomplete="off" />
        </ElFormItem>
        <ElFormItem :label="t('registrationWays.fieldOrganizationUnitId')" prop="organizationUnitId" required>
          <ElInput v-model="editorForm.organizationUnitId" :placeholder="t('registrationWays.organizationUnitIdPlaceholder')" autocomplete="off" />
        </ElFormItem>
        <ElFormItem :label="t('registrationWays.fieldPositionId')" prop="positionId">
          <ElInput v-model="editorForm.positionId" :placeholder="t('registrationWays.positionIdPlaceholder')" autocomplete="off" />
        </ElFormItem>
        <ElFormItem :label="t('registrationWays.fieldSortOrder')" prop="sortOrder">
          <ElInputNumber v-model="editorForm.sortOrder" :min="0" step-strictly controls-position="right" />
        </ElFormItem>
        <ElFormItem :label="t('registrationWays.fieldRemark')" prop="remark" class="art-dialog-form-grid__full">
          <ElInput v-model="editorForm.remark" type="textarea" :rows="3" :maxlength="maxRemarkLength" show-word-limit />
        </ElFormItem>
        <ElFormItem :label="t('registrationWays.status')" prop="isEnabled" class="art-dialog-form-grid__full">
          <ElSwitch v-model="editorForm.isEnabled" :active-text="t('registrationWays.statusEnabled')" :inactive-text="t('registrationWays.statusDisabled')" />
        </ElFormItem>
      </ElForm>
    </ArtFormDialog>
  </section>
</template>

<style scoped>
.registration-ways-title {
  margin: 0;
  font-size: 1.25rem;
}
.registration-policy-card {
  margin-bottom: 12px;
}

.registration-policy-row {
  display: flex;
  align-items: center;
  gap: 12px;
  flex-wrap: wrap;
}

.registration-policy-row :deep(.el-select) { width: min(240px, 100%); }

/* 保存结束后立即恢复按钮文字的对比度。 */
.registration-policy-row .el-button {
  transition-property: background-color, border-color;
}

.registration-policy-hint {
  margin: 8px 0 12px;
  color: var(--el-text-color-regular);
  font-size: 12px;
  line-height: 1.5;
}

.registration-ways-list-alert {
  margin-bottom: 12px;
}

.registration-ways-editor-help {
  margin-bottom: 12px;
}

.registration-ways-editor-hint {
  width: 100%;
  margin-top: 4px;
  color: var(--el-text-color-regular);
  font-size: 12px;
  line-height: 1.5;
}

.registration-ways-editor-form :deep(.el-input-number) {
  width: 100%;
}
</style>
