<script setup lang="ts">
import { computed, reactive, ref, shallowRef } from 'vue';
import {
  ElAlert,
  ElButton,
  ElCard,
  ElForm,
  ElFormItem,
  ElInput,
  ElInputNumber,
  ElMessage,
  ElMessageBox,
  ElOption,
  ElPagination,
  ElRadio,
  ElRadioGroup,
  ElSelect,
  ElTable,
  ElTableColumn,
  ElTag,
  ElUpload
} from 'element-plus';
import { Plus, Upload } from '@element-plus/icons-vue';
import type { FormInstance, UploadFile } from 'element-plus';
import type {
  AdministrativeRegion,
  AdministrativeRegionDatasetManifest,
  AdministrativeRegionChild,
  FullNetProblemDetails,
  ImportAdministrativeRegionsPreview,
  ImportAdministrativeRegionsRequest
} from '@fullnet/client-contracts';
import { isFullNetProblemDetails } from '@fullnet/client-contracts';
import ArtFormDialog from '../framework/art-design/components/ArtFormDialog.vue';
import ArtTableActionButton from '../framework/art-design/components/ArtTableActionButton.vue';
import ArtTableActionGroup from '../framework/art-design/components/ArtTableActionGroup.vue';
import ArtTableHeader from '../framework/art-design/components/ArtTableHeader.vue';
import { useArtCrudTableLayout } from '../framework/art-design/composables/useArtCrudTableLayout';
import AdministrativeRegionCascader from '../components/AdministrativeRegionCascader.vue';
import PermissionGate from '../components/PermissionGate.vue';
import { useHostOperationScope } from '../composables/useHostOperationScope';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import {
  applyAdministrativeRegionImport,
  createAdministrativeRegion,
  deleteAdministrativeRegion,
  getAdministrativeRegion,
  listAdministrativeRegionChildren,
  getLatestAdministrativeRegionDatasetManifest,
  previewAdministrativeRegionImport,
  updateAdministrativeRegion
} from '../api/administrative-regions';

defineOptions({ name: 'AdministrativeRegionsView' });

type EditorMode = 'create' | 'edit';

interface TreeRow extends AdministrativeRegionChild {
  version?: number;
}

const session = useSessionStore();
const { t, locale } = useAdminI18n();
const importPermission = 'regions.administrative_regions.import';
const canImport = computed(() => canRead.value && session.can(importPermission));
const datasetKey = ref('china.administrative');
const treeRows = ref<TreeRow[]>([]);
const treeGeneration = ref(0);
let treeController = new AbortController();
const manifest = ref<AdministrativeRegionDatasetManifest | null>(null);
const manifestUnavailable = ref(false);
const loading = ref(false);
const changing = ref(false);
const problem = ref<FullNetProblemDetails>();
const editorOpen = ref(false);
const editorMode = ref<EditorMode>('create');
const editingRegion = ref<AdministrativeRegion | null>(null);
const editorParentId = ref<string | null>(null);
const editorFormRef = ref<FormInstance>();
const editorForm = reactive({
  code: '',
  name: '',
  level: 1,
  displayOrder: 100,
  regionType: '',
  remark: ''
});
const fieldErrors = reactive({ code: '', name: '', level: '' });
const importOpen = ref(false);
const importPreview = shallowRef<ImportAdministrativeRegionsPreview | null>(null);
const importChanged = ref(false);
const importPage = ref(1);
const importPageSize = 20;
const importFieldLabels = {
  name: 'administrativeRegions.fieldName', shortName: 'administrativeRegions.shortName',
  mergerName: 'administrativeRegions.mergerName', zipCode: 'administrativeRegions.zipCode',
  cityCode: 'administrativeRegions.cityCode', level: 'administrativeRegions.fieldLevel',
  regionType: 'administrativeRegions.fieldRegionType', pinYin: 'administrativeRegions.pinYin',
  longitude: 'administrativeRegions.longitude', latitude: 'administrativeRegions.latitude',
  displayOrder: 'administrativeRegions.displayOrder', parentCode: 'administrativeRegions.parentCode'
} as const;

function fieldLabel(field: string): string {
  return Object.hasOwn(importFieldLabels, field) ? t(importFieldLabels[field as keyof typeof importFieldLabels]) : field;
}

// 先展示会移除的记录。大数据集只渲染当前页，避免在弹窗内一次创建整棵树的表格行。
const importCount = computed(() => {
  const diff = importPreview.value;
  return diff ? diff.removed.length + diff.updated.length + diff.added.length : 0;
});
const visibleImportRows = computed(() => {
  const diff = importPreview.value;
  if (!diff) return [];
  const offset = (importPage.value - 1) * importPageSize;
  function slice<T>(rows: T[], preceding: number): T[] {
    return rows.slice(Math.max(0, offset - preceding), Math.max(0, offset + importPageSize - preceding));
  }
  return [
    ...slice(diff.removed, 0).map(row => ({ ...row, action: t('administrativeRegions.removed'), detail: '—' })),
    ...slice(diff.updated, diff.removed.length).map(row => ({
      ...row, action: t('administrativeRegions.updated'), detail: row.changedFields.map(fieldLabel).join(locale.value === 'zh-CN' ? '、' : ', ')
    })),
    ...slice(diff.added, diff.removed.length + diff.updated.length).map(row => ({
      ...row, action: t('administrativeRegions.added'), detail: t('administrativeRegions.fieldLevel') + ' ' + row.level
    }))
  ];
});
const importPayload = shallowRef<ImportAdministrativeRegionsRequest | null>(null);
const importMergeMode = ref<'merge' | 'replace'>('merge');
const cascaderDemo = ref<string[]>([]);

const {
  tableMainRef,
  tableHeight,
  tableSize,
  tableZebra,
  tableBorder,
  tableHeaderBackground,
  tableHeaderCellStyle,
  watchLoading
} = useArtCrudTableLayout();

const manifestLabel = computed(() => {
  if (manifestUnavailable.value) return t('administrativeRegions.manifestUnavailable');
  if (!manifest.value) {
    return t('administrativeRegions.manifestEmpty');
  }
  return t('administrativeRegions.manifestCurrent', {
    version: manifest.value.datasetVersion,
    count: manifest.value.recordCount
  });
});

watchLoading(loading);

// 页面维护权限与数据读取权限独立。仅获准新增的维护员可以创建根节点，无权读取树。
const scope = useHostOperationScope(session, 'regions.administrative_regions.manage', () => {
  treeController.abort();
  treeGeneration.value++;
  treeRows.value = [];
  cascaderDemo.value = [];
  datasetKey.value = 'china.administrative';
  manifest.value = null;
  manifestUnavailable.value = false;
  problem.value = undefined;
  loading.value = false;
  changing.value = false;
  editorOpen.value = false;
  editingRegion.value = null;
  editorParentId.value = null;
  Object.assign(editorForm, { code: '', name: '', level: 1, displayOrder: 100, regionType: '', remark: '' });
  clearFieldErrors();
  importMergeMode.value = 'merge';
  closeImport();
}, load);
const { inHostContext, canRead: canManage } = scope;
const canRead = computed(() => canManage.value && session.can('regions.administrative_regions.read'));


async function load(): Promise<void> {
  if (!canRead.value) return;
  const request = scope.begin('regions.administrative_regions.read');
  if (!request) return;
  treeController.abort();
  treeController = new AbortController();
  const generation = ++treeGeneration.value;
  const signal = treeController.signal;
  treeRows.value = [];
  loading.value = true;
  problem.value = undefined;
  try {
    // 版本清单与树是独立读取，清单异常时保留仍可使用的区域树。
    const [roots, latestManifest] = await Promise.allSettled([
      listAdministrativeRegionChildren(undefined, signal),
      getLatestAdministrativeRegionDatasetManifest(datasetKey.value, signal)
    ]);
    if (generation !== treeGeneration.value || signal.aborted) return;
    manifestUnavailable.value = latestManifest.status === 'rejected';
    manifest.value = latestManifest.status === 'fulfilled' ? latestManifest.value : null;
    if (roots.status === 'fulfilled') treeRows.value = roots.value;
    else problem.value = resolveProblem(roots.reason);
  } finally {
    if (generation === treeGeneration.value) loading.value = false;
    request.finish();
  }
}

async function loadChildren(row: TreeRow, _node: unknown, resolve: (rows: TreeRow[]) => void): Promise<void> {
  const generation = treeGeneration.value;
  const signal = treeController.signal;
  if (!canRead.value) { resolve([]); return; }
  try {
    const children = await listAdministrativeRegionChildren(row.id, signal);
    // 刷新会重建表格并取消旧请求，迟到的展开结果不得写入新一代树。
    resolve(generation === treeGeneration.value && !signal.aborted ? children : []);
  } catch (error: unknown) {
    if (generation === treeGeneration.value && !signal.aborted) problem.value = resolveProblem(error);
    resolve([]);
  }
}

function openCreate(parentId: string | null = null): void {
  if (changing.value || !canManage.value || (parentId && !canRead.value) || !session.can('regions.administrative_regions.create')) return;
  editorMode.value = 'create';
  editingRegion.value = null;
  editorParentId.value = parentId;
  editorForm.code = '';
  editorForm.name = '';
  editorForm.level = parentId ? 2 : 1;
  editorForm.displayOrder = 100;
  editorForm.regionType = '';
  editorForm.remark = '';
  clearFieldErrors();
  editorOpen.value = true;
}

async function openEdit(row: TreeRow): Promise<void> {
  if (changing.value || !canRead.value) return;
  const generation = treeGeneration.value;
  const request = scope.begin('regions.administrative_regions.update');
  if (!request) return;
  changing.value = true;
  try {
    const region = await getAdministrativeRegion(row.id, request.signal);
    if (!request.current() || generation !== treeGeneration.value) return;
    editorMode.value = 'edit';
    editingRegion.value = region;
    editorParentId.value = region.parentId;
    editorForm.code = region.code;
    editorForm.name = region.name;
    editorForm.level = region.level;
    editorForm.displayOrder = region.displayOrder;
    editorForm.regionType = region.regionType ?? '';
    editorForm.remark = region.remark ?? '';
    clearFieldErrors();
    editorOpen.value = true;
  } catch (error: unknown) {
    if (request.current()) problem.value = resolveProblem(error, 'administrativeRegions.operationFailed');
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
}

function clearFieldErrors(): void {
  fieldErrors.code = '';
  fieldErrors.name = '';
  fieldErrors.level = '';
}

function validateEditor(): boolean {
  clearFieldErrors();
  let valid = true;
  if (editorMode.value === 'create' && !editorForm.code.trim()) {
    fieldErrors.code = t('administrativeRegions.codeRequired');
    valid = false;
  }
  if (!editorForm.name.trim()) {
    fieldErrors.name = t('administrativeRegions.nameRequired');
    valid = false;
  }
  if (!Number.isInteger(editorForm.level) || editorForm.level < 1 || editorForm.level > 5) {
    fieldErrors.level = t('administrativeRegions.levelInvalid');
    valid = false;
  }
  return valid;
}

async function submitEditor(): Promise<void> {
  if (!canManage.value || changing.value || !editorOpen.value || !validateEditor()) return;
  const request = scope.begin(editorMode.value === 'create'
    ? 'regions.administrative_regions.create' : 'regions.administrative_regions.update');
  if (!request) return;
  changing.value = true;
  try {
    if (editorMode.value === 'create') {
      await createAdministrativeRegion({
        parentId: editorParentId.value,
        code: editorForm.code.trim(),
        name: editorForm.name.trim(),
        level: editorForm.level,
        displayOrder: editorForm.displayOrder,
        regionType: editorForm.regionType.trim() || null,
        remark: editorForm.remark.trim() || null
      }, request.signal);
      if (!request.current()) return;
      ElMessage.success(t('administrativeRegions.createSuccess'));
    } else if (editingRegion.value) {
      // 编辑器仅暴露部分字段，完整 PUT 必须保留同一修订中的地理与检索信息。
      const original = editingRegion.value;
      await updateAdministrativeRegion(original.id, {
        parentId: original.parentId,
        shortName: original.shortName,
        mergerName: original.mergerName,
        zipCode: original.zipCode,
        cityCode: original.cityCode,
        pinYin: original.pinYin,
        longitude: original.longitude,
        latitude: original.latitude,
        name: editorForm.name.trim(),
        level: editorForm.level,
        displayOrder: editorForm.displayOrder,
        regionType: editorForm.regionType.trim() || null,
        remark: editorForm.remark.trim() || null,
        version: original.version
      }, request.signal);
      if (!request.current()) return;
      ElMessage.success(t('administrativeRegions.updateSuccess'));
    }
    editorOpen.value = false;
    await load();
  } catch (error: unknown) {
    if (request.current()) problem.value = resolveProblem(error, 'administrativeRegions.operationFailed');
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
}

async function confirmDelete(row: TreeRow): Promise<void> {
  if (!canRead.value || changing.value) return;
  const generation = treeGeneration.value;
  const request = scope.begin('regions.administrative_regions.delete');
  if (!request) return;
  changing.value = true;
  try {
    const region = await getAdministrativeRegion(row.id, request.signal);
    if (!request.current() || generation !== treeGeneration.value) return;
    await ElMessageBox.confirm(
      t('administrativeRegions.confirmDelete', { name: region.name }),
      t('administrativeRegions.delete'),
      { type: 'warning' }
    );
    if (!request.current() || generation !== treeGeneration.value) return;
    await deleteAdministrativeRegion(row.id, region.version, request.signal);
    if (!request.current()) return;
    ElMessage.success(t('administrativeRegions.deleteSuccess'));
    await load();
  } catch (error: unknown) {
    if (error === 'cancel' || error === 'close') return;
    if (request.current()) problem.value = resolveProblem(error, 'administrativeRegions.operationFailed');
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
}

function closeImport(): void {
  importChanged.value = false;
  importPage.value = 1;
  importOpen.value = false;
  importPreview.value = null;
  importPayload.value = null;
}

async function handleImportFile(uploadFile: UploadFile): Promise<void> {
  if (!uploadFile.raw || !canImport.value || changing.value || loading.value || importOpen.value) return;
  const request = scope.begin(importPermission);
  if (!request) return;
  // 从读取文件开始固定操作模式，解析和摘要期间也不能用另一个文件覆盖本次预览。
  const mergeMode = importMergeMode.value;
  changing.value = true;
  problem.value = undefined;
  try {
    const text = await uploadFile.raw.text();
    if (!request.current()) return;
    let parsed: unknown;
    try {
      parsed = JSON.parse(text);
    } catch {
      ElMessage.error(t('administrativeRegions.importInvalidJson'));
      return;
    }
    if (!isImportFilePayload(parsed)) {
      ElMessage.error(t('administrativeRegions.importInvalidShape'));
      return;
    }
    const version = typeof parsed.datasetVersion === 'string'
      ? parsed.datasetVersion.split('.').map(segment => segment.trim()).join('.') : '';
    // 与 DatasetVersionSortKey 对齐，不能用不合法的日期标签代替数据来源的版本。
    if (!/^\d{1,3}(?:\.\d{1,3}){0,3}$/.test(version)) {
      ElMessage.error(t('administrativeRegions.importVersionRequired'));
      return;
    }
    const payload: ImportAdministrativeRegionsRequest = {
      datasetKey: parsed.datasetKey?.trim() || 'china.administrative',
      datasetVersion: version,
      sourceDigest: parsed.sourceDigest?.trim() || `sha256:${await digestText(text)}`,
      mergeMode,
      items: parsed.items
    };
    if (!request.current()) return;
    const preview = await previewAdministrativeRegionImport(payload, request.signal);
    if (!request.current()) return;
    importPreview.value = preview;
    importPayload.value = payload;
    importOpen.value = true;
  } catch (error: unknown) {
    if (request.current()) problem.value = resolveProblem(error, 'administrativeRegions.operationFailed');
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
}

async function applyImport(): Promise<void> {
  const payload = importPayload.value;
  const reviewed = importPreview.value;
  if (!canImport.value || changing.value || !importOpen.value || !payload || !reviewed) return;
  const request = scope.begin(importPermission);
  if (!request) return;
  changing.value = true;
  problem.value = undefined;
  try {
    // 只提交用户已核对的令牌。服务端拒绝过期预览时只刷新明细，必须再次人工确认。
    const result = await applyAdministrativeRegionImport({
      dataset: payload, previewToken: reviewed.previewToken
    }, request.signal).catch(async (error: unknown) => {
      if (!isFullNetProblemDetails(error) || error.status !== 409
        || error.code !== 'regions.administrative_region_concurrency_conflict') throw error;
      const stillReviewing = () => request.current() && importOpen.value
        && importPayload.value === payload && importPreview.value === reviewed;
      if (!stillReviewing()) return;
      const latest = await previewAdministrativeRegionImport(payload, request.signal);
      if (!stillReviewing()) return;
      importPreview.value = latest;
      importChanged.value = true;
      importPage.value = 1;
    });
    if (!result) return;
    if (!request.current()) return;
    datasetKey.value = payload.datasetKey;
    closeImport();
    await load();
    if (!request.current()) return;
    // 仅在独立查询读到本次回执对应的最新清单后确认成功，回读异常不能引导重复提交。
    if (result.addedCount !== reviewed.added.length || result.updatedCount !== reviewed.updated.length
      || result.removedCount !== reviewed.removed.length || result.skippedCount !== reviewed.skippedCount
      || result.manifest.recordCount !== payload.items.length - reviewed.skippedCount
      || manifest.value?.recordCount !== result.manifest.recordCount
      || result.manifest.datasetKey !== payload.datasetKey || result.manifest.datasetVersion !== payload.datasetVersion
      || result.manifest.sourceDigest !== payload.sourceDigest || manifest.value?.id !== result.manifest.id
      || manifest.value.datasetKey !== payload.datasetKey || manifest.value.datasetVersion !== payload.datasetVersion
      || manifest.value.sourceDigest !== payload.sourceDigest) {
      ElMessage.warning(t('administrativeRegions.importReadbackPending'));
      return;
    }
    ElMessage.success(t('administrativeRegions.importSuccess', {
      added: result.addedCount,
      updated: result.updatedCount,
      removed: result.removedCount
    }));
  } catch (error: unknown) {
    if (request.current()) {
      closeImport();
      problem.value = resolveProblem(error, 'administrativeRegions.operationFailed');
    }
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
}

async function digestText(text: string): Promise<string> {
  const data = new TextEncoder().encode(text);
  const hash = await crypto.subtle.digest('SHA-256', data);
  return Array.from(new Uint8Array(hash))
    .map(byte => byte.toString(16).padStart(2, '0'))
    .join('');
}

function isImportFilePayload(value: unknown): value is {
  datasetKey?: string;
  datasetVersion?: string;
  sourceDigest?: string;
  items: ImportAdministrativeRegionsRequest['items'];
} {
  return typeof value === 'object'
    && value !== null
    && (!('datasetKey' in value) || typeof value.datasetKey === 'string')
    && (!('sourceDigest' in value) || typeof value.sourceDigest === 'string')
    && 'items' in value && Array.isArray(value.items) && value.items.length > 0;
}

function resolveProblem(
  error: unknown,
  fallbackKey: 'administrativeRegions.loadFailed' | 'administrativeRegions.operationFailed' = 'administrativeRegions.loadFailed'
): FullNetProblemDetails {
  if (isFullNetProblemDetails(error) && error.code === 'regions.administrative_region_dataset_version_exists') {
    return { ...error, title: t('administrativeRegions.versionExists') };
  }
  return isFullNetProblemDetails(error)
    ? error
    : { status: 500, code: 'client.administrative_region_failed', title: t(fallbackKey) };
}

function formatDateTime(value: string): string {
  return new Intl.DateTimeFormat(locale.value, {
    dateStyle: 'short',
    timeStyle: 'short'
  }).format(new Date(value));
}
</script>

<template>
  <section class="administrative-regions-view art-page-stack art-full-height" :aria-busy="loading">
    <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t('administrativeRegions.title') }}</h1>
    <p class="art-page-description">{{ t('administrativeRegions.description') }}</p>

    <ElAlert
      v-if="!inHostContext"
      type="warning"
      :closable="false"
      :title="t('administrativeRegions.hostContextRequired')"
      show-icon
    />

    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
    </div>

    <el-card v-if="canRead && !loading" class="administrative-regions-manifest" shadow="never">
      <p><span translate="no">{{ datasetKey }}</span> · {{ manifestLabel }}</p>
      <p v-if="manifest" class="administrative-regions-manifest__meta">
        {{ t('administrativeRegions.manifestAppliedAt') }}:
        {{ formatDateTime(manifest.appliedAtUtc) }}
      </p>
    </el-card>

    <el-card v-if="canManage" class="art-table-card" shadow="never">
      <div ref="tableMainRef" class="art-crud-table-main">
        <ArtTableHeader
          v-model:table-size="tableSize"
          v-model:zebra="tableZebra"
          v-model:border="tableBorder"
          v-model:header-background="tableHeaderBackground"
          :loading="loading"
          full-class="art-crud-table-main"
          layout="refresh,size,fullscreen"
          @refresh="load"
        >
          <template #left>
            <PermissionGate code="regions.administrative_regions.create">
              <el-button
                type="primary"
                plain
                :icon="Plus"
                :disabled="changing || loading"
                data-testid="administrative-regions-action-create"
                @click="openCreate()"
              >
                {{ t('administrativeRegions.addRegion') }}
              </el-button>
            </PermissionGate>
            <PermissionGate v-if="canImport" code="regions.administrative_regions.import">
              <el-radio-group v-model="importMergeMode" :disabled="changing || importOpen" size="small" class="administrative-regions-import-mode">
                <el-radio value="merge">{{ t('administrativeRegions.importMerge') }}</el-radio>
                <el-radio value="replace">{{ t('administrativeRegions.importReplace') }}</el-radio>
              </el-radio-group>
              <el-upload
                :disabled="changing || loading || importOpen"
                :auto-upload="false"
                :show-file-list="false"
                accept="application/json,.json"
                data-testid="administrative-regions-import-upload"
                @change="handleImportFile"
              >
                <el-button type="primary" plain :icon="Upload">
                  {{ t('administrativeRegions.importJson') }}
                </el-button>
              </el-upload>
            </PermissionGate>
          </template>
        </ArtTableHeader>

        <div v-if="canRead" class="art-table" :class="{ 'is-empty': treeRows.length === 0 }">
          <el-table
            v-loading="loading"
            :key="treeGeneration"
            :data="treeRows"
            row-key="id"
            lazy
            :load="loadChildren"
            :tree-props="{ children: 'children', hasChildren: 'hasChildren' }"
            :height="tableHeight"
            :size="tableSize"
            :stripe="tableZebra"
            :border="tableBorder"
            :header-cell-style="tableHeaderCellStyle"
            class="art-crud-data-table"
            data-testid="administrative-regions-tree-table"
          >
            <el-table-column :label="t('administrativeRegions.fieldCode')" prop="code" min-width="120" />
            <el-table-column :label="t('administrativeRegions.fieldName')" prop="name" min-width="160" />
            <el-table-column :label="t('administrativeRegions.fieldLevel')" prop="level" width="80" align="center" />
            <el-table-column :label="t('users.columnSortOrder')" prop="displayOrder" width="88" align="center" />
            <!-- @vue-generic {TreeRow} -->
          <el-table-column :label="t('users.columnActions')" width="180" fixed="right">
              <template #default="{ row }">
                <ArtTableActionGroup>
                  <PermissionGate code="regions.administrative_regions.create">
                    <ArtTableActionButton
                      type="add"
                      :title="t('administrativeRegions.addChild')"
                      :disabled="changing || loading"
                      test-id="administrative-regions-add-child"
                      @click="openCreate(row.id)"
                    />
                  </PermissionGate>
                  <PermissionGate code="regions.administrative_regions.update">
                    <ArtTableActionButton
                      type="edit"
                      :title="t('administrativeRegions.edit')"
                      :disabled="changing || loading"
                      test-id="administrative-regions-edit"
                      @click="openEdit(row)"
                    />
                  </PermissionGate>
                  <PermissionGate code="regions.administrative_regions.delete">
                    <ArtTableActionButton
                      type="delete"
                      :title="t('administrativeRegions.delete')"
                      :disabled="changing || loading"
                      test-id="administrative-regions-delete"
                      @click="confirmDelete(row)"
                    />
                  </PermissionGate>
                </ArtTableActionGroup>
              </template>
            </el-table-column>
          </el-table>
        </div>
      </div>
    </el-card>

    <el-card v-if="canRead" class="administrative-regions-cascader-demo" shadow="never">
      <template #header>{{ t('administrativeRegions.cascaderDemoTitle') }}</template>
      <AdministrativeRegionCascader
        v-model="cascaderDemo"
        :placeholder="t('administrativeRegions.cascaderPlaceholder')"
      />
    </el-card>

    <ArtFormDialog
      v-model:open="editorOpen"
      :title="editorMode === 'create' ? t('administrativeRegions.createDialogTitle') : t('administrativeRegions.editDialogTitle')"
      :confirm-label="editorMode === 'create' ? t('administrativeRegions.create') : t('administrativeRegions.save')"
      :saving="changing"
      confirm-test-id="administrative-regions-editor-submit"
      @confirm="submitEditor"
    >
      <el-form ref="editorFormRef" label-position="top" data-testid="administrative-regions-editor-form" @submit.prevent>
        <el-form-item v-if="editorMode === 'create'" :label="t('administrativeRegions.fieldCode')" :error="fieldErrors.code">
          <el-input v-model="editorForm.code" data-testid="administrative-regions-editor-code" maxlength="12" />
        </el-form-item>
        <el-form-item :label="t('administrativeRegions.fieldName')" :error="fieldErrors.name">
          <el-input v-model="editorForm.name" data-testid="administrative-regions-editor-name" maxlength="128" />
        </el-form-item>
        <el-form-item :label="t('administrativeRegions.fieldLevel')" :error="fieldErrors.level">
          <el-input-number v-model="editorForm.level" :min="1" :max="5" />
        </el-form-item>
        <el-form-item :label="t('users.columnSortOrder')">
          <el-input-number v-model="editorForm.displayOrder" :min="0" :max="9999" />
        </el-form-item>
        <el-form-item :label="t('administrativeRegions.fieldRegionType')">
          <el-input v-model="editorForm.regionType" maxlength="32" />
        </el-form-item>
        <el-form-item :label="t('administrativeRegions.fieldRemark')">
          <el-input v-model="editorForm.remark" type="textarea" :rows="3" maxlength="128" />
        </el-form-item>
      </el-form>
    </ArtFormDialog>

    <ArtFormDialog
      v-if="canImport"
      :open="importOpen"
      width="min(580px, calc(100vw - 32px))"
      @update:open="closeImport"
      :title="t('administrativeRegions.importPreviewTitle')"
      :confirm-label="t('administrativeRegions.importApply')"
      :saving="changing"
      confirm-test-id="administrative-regions-import-apply"
      @confirm="applyImport"
    >
      <div v-if="importPreview" class="administrative-regions-import-preview" data-testid="administrative-regions-import-preview">
        <el-alert v-if="importChanged" type="warning" :closable="false" :title="t('administrativeRegions.diffChanged')" />
        <p v-if="importPayload">
          <strong>{{ t(importPayload.mergeMode === 'replace' ? 'administrativeRegions.importReplace' : 'administrativeRegions.importMerge') }}</strong>
          <span translate="no"> · {{ importPayload.datasetKey }} · {{ importPayload.datasetVersion }}</span>
        </p>
        <p>{{ t('administrativeRegions.importAdded', { count: importPreview.added.length }) }}</p>
        <p>{{ t('administrativeRegions.importUpdated', { count: importPreview.updated.length }) }}</p>
        <p>{{ t('administrativeRegions.importRemoved', { count: importPreview.removed.length }) }}</p>
        <p>{{ t('administrativeRegions.importSkipped', { count: importPreview.skippedCount }) }}</p>
        <el-table v-if="importCount" :data="visibleImportRows" size="small" max-height="280">
          <el-table-column prop="action" :label="t('administrativeRegions.changeKind')" width="82" />
          <el-table-column prop="code" :label="t('administrativeRegions.fieldCode')" width="110" />
          <el-table-column prop="name" :label="t('administrativeRegions.fieldName')" />
          <el-table-column prop="detail" :label="t('administrativeRegions.changeDetail')" min-width="130" />
        </el-table>
        <el-pagination v-if="importCount > importPageSize" v-model:current-page="importPage" layout="prev, pager, next"
          :disabled="changing" :pager-count="5" :page-size="importPageSize" :total="importCount" />
      </div>
    </ArtFormDialog>
  </section>
</template>

<style scoped>
.administrative-regions-manifest {
  margin-bottom: 12px;
}

.administrative-regions-manifest__meta {
  margin: 4px 0 0;
  color: var(--el-text-color-secondary);
  font-size: 12px;
}

.administrative-regions-import-mode {
  margin-right: 12px;
}

.administrative-regions-cascader-demo {
  margin-top: 16px;
}
</style>
