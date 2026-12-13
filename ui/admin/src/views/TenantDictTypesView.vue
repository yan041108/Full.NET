<script setup lang="ts">
import { computed, nextTick, ref, watch } from 'vue';
import {
  ElButton,
  ElCard,
  ElForm,
  ElFormItem,
  ElInput,
  ElPagination,
  ElTable,
  ElTableColumn,
  ElTag
} from 'element-plus';
import { Plus } from '@element-plus/icons-vue';
import type { FormInstance } from 'element-plus';
import type {
  SettingsDictItem,
  SettingsDictType
} from '@fullnet/client-contracts';
import { useDictionaryDirectory } from '../composables/useDictionaryDirectory';
import ArtFormDialog from '../framework/art-design/components/ArtFormDialog.vue';
import ArtSearchBar, { type ArtSearchBarItem } from '../framework/art-design/components/ArtSearchBar.vue';
import ArtTableActionButton from '../framework/art-design/components/ArtTableActionButton.vue';
import ArtTableActionGroup from '../framework/art-design/components/ArtTableActionGroup.vue';
import ArtTableHeader, { type ArtTableColumnOption } from '../framework/art-design/components/ArtTableHeader.vue';
import { useArtCrudTableLayout } from '../framework/art-design/composables/useArtCrudTableLayout';
import PermissionGate from '../components/PermissionGate.vue';
import { useAdminI18n } from '../i18n/adminI18n';

defineOptions({ name: 'TenantDictTypesView' });

// 对齐 Admin.NET：固定展示名称、编码、排序、状态、创建时间；描述与颜色放到可选列
type DictTypeTableColumnKey = 'description' | 'createdAt';
type DictItemTableColumnKey = 'color' | 'createdAt';

const { t, locale } = useAdminI18n();
const typeEditorFormRef = ref<FormInstance>();
const itemEditorFormRef = ref<FormInstance>();
const {
  canRead, canCreate, canUpdate, canDisable, canDelete, loading, itemsLoading, changing, busy, problem,
  selectedType, load, loadItems, openItems, closeItems, changeType, changeItem,
  typePage, typePageSize, typeTotal, pagedDictTypes, typeSearchForm, handleTypeSearch, resetTypeSearch,
  itemPage, itemPageSize, itemTotal, pagedDictItems, itemSearchForm, handleItemSearch, resetItemSearch,
  typeEditorOpen, typeEditorMode, typeEditorForm, typeFieldErrors, openTypeCreate, openTypeEdit, submitTypeEditor,
  itemEditorOpen, itemEditorMode, itemEditorForm, itemFieldErrors, openItemCreate, openItemEdit, submitItemEditor,
  onTypeCodeBlur, validateTypeCode, validateTypeName, validateTypeDisplayOrder,
  validateItemLabel, validateItemValue, validateItemDisplayOrder
} = useDictionaryDirectory('tenant');

// 默认对齐 Admin.NET：只保留描述为可选列，其余固定列对齐 Admin.NET 展示
const typeColumnVisibility = ref<Record<DictTypeTableColumnKey, boolean>>({
  description: true,
  createdAt: true
});
const itemColumnVisibility = ref<Record<DictItemTableColumnKey, boolean>>({
  color: false,
  createdAt: true
});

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

const {
  tableMainRef: itemsTableMainRef,
  tableHeight: itemsTableHeight,
  tableSize: itemsTableSize,
  tableZebra: itemsTableZebra,
  tableBorder: itemsTableBorder,
  tableHeaderBackground: itemsTableHeaderBackground,
  tableHeaderCellStyle: itemsTableHeaderCellStyle,
  updateTableHeight: updateItemsTableHeight,
  watchLoading: watchItemsLoading
} = useArtCrudTableLayout({ bottomOffset: 68 });

// 固定列对齐 Admin.NET：序号、名称、编码、排序、状态
const typeTableColumns = computed<ArtTableColumnOption[]>({
  get: () => [
    { key: 'description', label: t('dictTypes.descriptionLabel'), visible: typeColumnVisibility.value.description },
    { key: 'createdAt', label: t('dictTypes.createdAt'), visible: typeColumnVisibility.value.createdAt }
  ],
  set: columns => {
    for (const column of columns) {
      if (column.key in typeColumnVisibility.value) {
        typeColumnVisibility.value[column.key as DictTypeTableColumnKey] = column.visible !== false;
      }
    }
  }
});

const itemTableColumns = computed<ArtTableColumnOption[]>({
  get: () => [
    { key: 'color', label: t('dictItems.color'), visible: itemColumnVisibility.value.color },
    { key: 'createdAt', label: t('dictItems.createdAt'), visible: itemColumnVisibility.value.createdAt }
  ],
  set: columns => {
    for (const column of columns) {
      if (column.key in itemColumnVisibility.value) {
        itemColumnVisibility.value[column.key as DictItemTableColumnKey] = column.visible !== false;
      }
    }
  }
});

const typeSearchItems = computed<ArtSearchBarItem[]>(() => [
  {
    key: 'code',
    label: t('dictTypes.code'),
    placeholder: t('dictTypes.searchCodePlaceholder')
  },
  {
    key: 'name',
    label: t('dictTypes.name'),
    placeholder: t('dictTypes.searchNamePlaceholder')
  },
  {
    key: 'status',
    label: t('users.status'),
    type: 'select',
    placeholder: t('dictTypes.searchStatusPlaceholder'),
    options: [
      { label: t('dictTypes.active'), value: 'active' },
      { label: t('dictTypes.inactive'), value: 'inactive' }
    ]
  }
]);

const itemSearchItems = computed<ArtSearchBarItem[]>(() => [
  {
    key: 'label',
    label: t('dictItems.label'),
    placeholder: t('dictItems.searchLabelPlaceholder')
  },
  {
    key: 'value',
    label: t('dictItems.value'),
    placeholder: t('dictItems.searchValuePlaceholder')
  },
  {
    key: 'status',
    label: t('users.status'),
    type: 'select',
    placeholder: t('dictItems.searchStatusPlaceholder'),
    options: [
      { label: t('dictItems.active'), value: 'active' },
      { label: t('dictItems.inactive'), value: 'inactive' }
    ]
  }
]);

watchLoading(loading);
watchItemsLoading(itemsLoading);

watch(selectedType, () => {
  void nextTick(updateItemsTableHeight);
});

function isTypeColumnVisible(key: DictTypeTableColumnKey): boolean {
  return typeColumnVisibility.value[key];
}

function isItemColumnVisible(key: DictItemTableColumnKey): boolean {
  return itemColumnVisibility.value[key];
}

function typeRowIndex(index: number): number {
  return (typePage.value - 1) * typePageSize.value + index + 1;
}

function itemRowIndex(index: number): number {
  return (itemPage.value - 1) * itemPageSize.value + index + 1;
}

function formatDateTime(value: string | null | undefined): string {
  if (!value) {
    return '—';
  }
  return new Intl.DateTimeFormat(locale.value, {
    dateStyle: 'short',
    timeStyle: 'short'
  }).format(new Date(value));
}

// 把 Color 字段（如 #409eff）映射到 Element Plus Tag type，用于 Admin.NET 风格的彩色标签
const COLOR_TO_TAG_TYPE: Record<string, 'primary' | 'success' | 'warning' | 'danger' | 'info'> = {
  '#409eff': 'primary',
  '#67c23a': 'success',
  '#e6a23c': 'warning',
  '#f56c6c': 'danger',
  '#909399': 'info',
  primary: 'primary',
  success: 'success',
  warning: 'warning',
  danger: 'danger',
  info: 'info'
};

function tagTypeFromColor(color: string | null | undefined): 'primary' | 'success' | 'warning' | 'danger' | 'info' {
  if (!color) {
    return 'info';
  }
  const normalized = color.trim().toLowerCase();
  return COLOR_TO_TAG_TYPE[normalized] ?? 'info';
}

function tagStyleFromColor(color: string | null | undefined): Record<string, string> | undefined {
  if (!color) {
    return undefined;
  }
  const normalized = color.trim().toLowerCase();
  if (normalized.startsWith('#')) {
    // 自定义颜色：通过内联样式把 Tag 背景/文字变成用户指定颜色，实现 Admin.NET 风格的彩色标签
    return {
      backgroundColor: normalized,
      borderColor: normalized,
      color: '#ffffff'
    };
  }
  return undefined;
}
</script>

<template>
  <section v-if="canRead" class="tenant-dict-types-view art-page-stack art-full-height" :aria-busy="loading">
    <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t('dictTypes.title') }}</h1>

    <div v-if="problem && !typeEditorOpen && !itemEditorOpen" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
      <code v-if="problem.traceId" translate="no">{{ problem.traceId }}</code>
    </div>

    <div class="tenant-dict-types-view__split">
      <!-- 左：字典类型 -->
      <el-card class="art-table-card tenant-dict-types-view__pane" shadow="never">
        <ArtSearchBar
          v-model="typeSearchForm"
          :items="typeSearchItems"
          :default-visible-count="3"
          :search-label="t('dictTypes.query')"
          :reset-label="t('dictTypes.reset')"
          :expand-label="t('dictTypes.expand')"
          :collapse-label="t('dictTypes.collapse')"
          @search="handleTypeSearch"
          @reset="resetTypeSearch"
        />

        <div ref="tableMainRef" class="art-crud-table-main">
          <ArtTableHeader
            v-model:columns="typeTableColumns"
            v-model:table-size="tableSize"
            v-model:zebra="tableZebra"
            v-model:border="tableBorder"
            v-model:header-background="tableHeaderBackground"
            :loading="loading"
            full-class="art-crud-table-main"
            layout="refresh,size,fullscreen,columns,settings"
            @refresh="!changing && load()"
          >
            <template #left>
              <PermissionGate code="settings.tenant_dict_types.create">
                <el-button
                  type="primary"
                  plain
                  :icon="Plus"
                  data-testid="tenant-dict-types-action-create"
                  :disabled="busy"
                  @click="openTypeCreate"
                >
                  {{ t('dictTypes.addDictType') }}
                </el-button>
              </PermissionGate>
            </template>
          </ArtTableHeader>

          <div class="art-table" :class="{ 'is-empty': pagedDictTypes.length === 0 }">
            <el-table
              v-loading="loading"
              :data="pagedDictTypes"
              :height="tableHeight"
              :size="tableSize"
              :stripe="tableZebra"
              :border="tableBorder"
              :header-cell-style="tableHeaderCellStyle"
              class="art-crud-data-table"
              :class="{ 'art-table--header-bg': tableHeaderBackground }"
              highlight-current-row
              @row-click="openItems($event as SettingsDictType)"
            >
              <el-table-column :label="t('users.columnIndex')" width="64" align="center" fixed="left">
                <template #default="{ $index }">{{ typeRowIndex($index) }}</template>
              </el-table-column>

              <el-table-column
                :label="t('dictTypes.name')"
                min-width="160"
                align="left"
                header-align="center"
                show-overflow-tooltip
              >
                <template #default="{ row }">
                  <div class="art-crud-table-row">
                    <span class="art-crud-table-row__avatar">{{ row.code.slice(0, 2).toUpperCase() }}</span>
                    <div>
                      <div class="art-crud-table-row__name" translate="no">{{ row.name }}</div>
                      <div class="art-crud-table-row__sub" translate="no">{{ row.code }}</div>
                    </div>
                  </div>
                </template>
              </el-table-column>

              <el-table-column
                :label="t('dictTypes.displayOrder')"
                width="90"
                align="center"
                header-align="center"
                prop="displayOrder"
              />

              <el-table-column
                :label="t('users.status')"
                width="96"
                align="center"
                header-align="center"
              >
                <template #default="{ row }">
                  <el-tag :type="row.isActive ? 'success' : 'info'" effect="light">
                    {{ t(row.isActive ? 'dictTypes.active' : 'dictTypes.inactive') }}
                  </el-tag>
                </template>
              </el-table-column>

              <el-table-column
                v-if="isTypeColumnVisible('createdAt')"
                :label="t('dictTypes.createdAt')"
                min-width="150"
                align="center"
                header-align="center"
                show-overflow-tooltip
              >
                <template #default="{ row }">
                  <span translate="no">{{ formatDateTime(row.createdAtUtc) }}</span>
                </template>
              </el-table-column>

              <el-table-column
                v-if="isTypeColumnVisible('description')"
                :label="t('dictTypes.descriptionLabel')"
                min-width="180"
                align="left"
                header-align="center"
                show-overflow-tooltip
              >
                <template #default="{ row }">
                  <span translate="no">{{ row.description ?? '—' }}</span>
                </template>
              </el-table-column>

              <el-table-column
                :label="t('users.columnActions')"
                width="170"
                fixed="right"
                align="center"
              >
                <template #default="{ row }">
                  <ArtTableActionGroup @click.stop>
                    <ArtTableActionButton
                      type="view"
                      test-id="tenant-dict-types-action-manage-items"
                      :title="t('dictItems.manage')"
                      :disabled="changing || loading"
                      @click="openItems(row as SettingsDictType)"
                    />
                    <PermissionGate v-if="canUpdate" code="settings.tenant_dict_types.update">
                      <ArtTableActionButton
                        type="edit"
                        test-id="tenant-dict-types-action-edit"
                        :title="t('dictTypes.edit')"
                        :disabled="busy || !row.isActive"
                        @click="openTypeEdit(row as SettingsDictType)"
                      />
                    </PermissionGate>
                    <PermissionGate v-if="row.isActive && canDisable" code="settings.tenant_dict_types.disable">
                      <ArtTableActionButton
                        type="delete"
                        test-id="tenant-dict-types-action-disable"
                        :title="t('dictTypes.disable')"
                        :disabled="busy"
                        @click="changeType(row as SettingsDictType, 'disable')"
                      />
                    </PermissionGate>
                    <PermissionGate v-if="!row.isActive && canDelete" code="settings.tenant_dict_types.delete">
                      <ArtTableActionButton
                        type="delete"
                        test-id="tenant-dict-types-action-delete"
                        :title="t('dictTypes.delete')"
                        :disabled="busy"
                        @click="changeType(row as SettingsDictType, 'delete')"
                      />
                    </PermissionGate>
                  </ArtTableActionGroup>
                </template>
              </el-table-column>

              <template #empty>{{ t('dictTypes.emptyDirectory') }}</template>
            </el-table>

            <div class="art-table__pagination center custom-pagination">
              <el-pagination
                v-model:current-page="typePage"
                v-model:page-size="typePageSize"
                :total="typeTotal"
                background
                layout="total, sizes, prev, pager, next, jumper"
                :page-sizes="[10, 20, 50, 100]"
              />
            </div>
          </div>
        </div>
      </el-card>

      <!-- 右：字典项 -->
      <el-card
        class="art-table-card tenant-dict-types-view__pane"
        shadow="never"
        :aria-busy="itemsLoading"
      >
        <template #header>
          <div class="tenant-dict-types-view__pane-header">
            <span>{{ selectedType ? t('dictItems.panelTitle', { name: selectedType.code }) : t('dictItems.manage') }}</span>
            <el-button
              v-if="selectedType"
              plain
              size="small"
              data-testid="dict-items-action-close"
              :disabled="changing"
              @click="closeItems"
            >
              {{ t('dictItems.close') }}
            </el-button>
          </div>
        </template>

        <ArtSearchBar
          v-model="itemSearchForm"
          :items="itemSearchItems"
          :default-visible-count="3"
          :search-label="t('dictItems.query')"
          :reset-label="t('dictItems.reset')"
          :expand-label="t('dictItems.expand')"
          :collapse-label="t('dictItems.collapse')"
          @search="handleItemSearch"
          @reset="resetItemSearch"
        />

        <div ref="itemsTableMainRef" class="art-crud-table-main">
          <ArtTableHeader
            v-model:columns="itemTableColumns"
            v-model:table-size="itemsTableSize"
            v-model:zebra="itemsTableZebra"
            v-model:border="itemsTableBorder"
            v-model:header-background="itemsTableHeaderBackground"
            :loading="itemsLoading"
            full-class="art-crud-table-main"
            layout="refresh,size,columns,settings"
            @refresh="!changing && selectedType && loadItems(selectedType.id)"
          >
            <template #left>
              <PermissionGate code="settings.tenant_dict_types.create">
                <el-button
                  type="primary"
                  plain
                  :icon="Plus"
                  data-testid="dict-items-action-create"
                  @click="openItemCreate"
                  :disabled="busy || !selectedType"
                >
                  {{ t('dictItems.addItem') }}
                </el-button>
              </PermissionGate>
            </template>
          </ArtTableHeader>

          <div
            class="art-table"
            :class="{ 'is-empty': !selectedType || pagedDictItems.length === 0 }"
            data-dict-items-directory
          >
            <el-table
              v-loading="itemsLoading"
              :data="selectedType ? pagedDictItems : []"
              :height="itemsTableHeight"
              :size="itemsTableSize"
              :stripe="itemsTableZebra"
              :border="itemsTableBorder"
              :header-cell-style="itemsTableHeaderCellStyle"
              class="art-crud-data-table"
              :class="{ 'art-table--header-bg': itemsTableHeaderBackground }"
            >
              <el-table-column :label="t('users.columnIndex')" width="64" align="center" fixed="left">
                <template #default="{ $index }">{{ itemRowIndex($index) }}</template>
              </el-table-column>

              <el-table-column
                :label="t('dictItems.label')"
                min-width="180"
                align="left"
                header-align="center"
                show-overflow-tooltip
              >
                <template #default="{ row }">
                  <el-tag
                    :type="tagTypeFromColor(row.color)"
                    :style="tagStyleFromColor(row.color)"
                    effect="dark"
                    class="tenant-dict-items__label-tag"
                  >
                    {{ row.label }}
                  </el-tag>
                </template>
              </el-table-column>

              <el-table-column
                :label="t('dictItems.value')"
                min-width="140"
                align="left"
                header-align="center"
                show-overflow-tooltip
              >
                <template #default="{ row }">
                  <span translate="no">{{ row.value }}</span>
                </template>
              </el-table-column>

              <el-table-column
                :label="t('dictItems.displayOrder')"
                width="90"
                align="center"
                header-align="center"
                prop="displayOrder"
              />

              <el-table-column
                :label="t('users.status')"
                width="96"
                align="center"
                header-align="center"
              >
                <template #default="{ row }">
                  <el-tag :type="row.isActive ? 'success' : 'info'" effect="light">
                    {{ t(row.isActive ? 'dictItems.active' : 'dictItems.inactive') }}
                  </el-tag>
                </template>
              </el-table-column>

              <el-table-column
                v-if="isItemColumnVisible('createdAt')"
                :label="t('dictItems.createdAt')"
                min-width="150"
                align="center"
                header-align="center"
                show-overflow-tooltip
              >
                <template #default="{ row }">
                  <span translate="no">{{ formatDateTime(row.createdAtUtc) }}</span>
                </template>
              </el-table-column>

              <el-table-column
                v-if="isItemColumnVisible('color')"
                :label="t('dictItems.color')"
                width="110"
                align="center"
                header-align="center"
              >
                <template #default="{ row }">
                  <span translate="no">{{ row.color ?? t('dictItems.emptyColor') }}</span>
                </template>
              </el-table-column>

              <el-table-column
                :label="t('users.columnActions')"
                width="160"
                fixed="right"
                align="center"
              >
                <template #default="{ row }">
                  <ArtTableActionGroup>
                    <PermissionGate v-if="canUpdate" code="settings.tenant_dict_types.update">
                      <ArtTableActionButton
                        type="edit"
                        test-id="dict-items-action-edit"
                        :title="t('dictItems.edit')"
                        :disabled="busy || !row.isActive"
                        @click="openItemEdit(row as SettingsDictItem)"
                      />
                    </PermissionGate>
                    <PermissionGate v-if="row.isActive && canDisable" code="settings.tenant_dict_types.disable">
                      <ArtTableActionButton
                        type="delete"
                        test-id="dict-items-action-disable"
                        :title="t('dictItems.disable')"
                        :disabled="busy"
                        @click="changeItem(row as SettingsDictItem, 'disable')"
                      />
                    </PermissionGate>
                    <PermissionGate v-if="!row.isActive && canDelete" code="settings.tenant_dict_types.delete">
                      <ArtTableActionButton
                        type="delete"
                        test-id="dict-items-action-delete"
                        :title="t('dictItems.delete')"
                        :disabled="busy"
                        @click="changeItem(row as SettingsDictItem, 'delete')"
                      />
                    </PermissionGate>
                  </ArtTableActionGroup>
                </template>
              </el-table-column>

              <template #empty>
                <span data-dict-items-empty>
                  {{ selectedType ? t('dictItems.emptyDirectory') : t('dictItems.selectType') }}
                </span>
              </template>
            </el-table>

            <div class="art-table__pagination center custom-pagination">
              <el-pagination
                v-model:current-page="itemPage"
                v-model:page-size="itemPageSize"
                :total="itemTotal"
                background
                layout="total, sizes, prev, pager, next, jumper"
                :page-sizes="[10, 20, 50, 100]"
              />
            </div>
          </div>
        </div>
      </el-card>
    </div>

    <ArtFormDialog
      v-model:open="typeEditorOpen"
      :title="typeEditorMode === 'create' ? t('dictTypes.createDialogTitle') : t('dictTypes.editDialogTitle')"
      :saving="changing"
      :confirm-label="t('users.confirm')"
      :cancel-label="t('users.cancel')"
      confirm-test-id="tenant-dict-types-editor-submit"
      :show-confirm="typeEditorMode === 'create' ? canCreate : canUpdate"
      @confirm="submitTypeEditor"
    >
      <div v-if="problem" class="art-inline-alert" role="alert">{{ problem.title }} <code translate="no">{{ problem.code }}</code></div>
      <el-form
        :disabled="changing"
        ref="typeEditorFormRef"
        data-testid="tenant-dict-types-editor-form"
        :model="typeEditorForm"
        label-width="96px"
        class="tenant-dict-types-editor-form"
      >
        <el-form-item
          v-if="typeEditorMode === 'create'"
          :label="t('dictTypes.code')"
          prop="code"
          required
          :error="typeFieldErrors.code || undefined"
        >
          <el-input
            v-model="typeEditorForm.code"
            :placeholder="t('dictTypes.codePlaceholder')"
            @blur="onTypeCodeBlur"
            :validate-event="false"
            @update:model-value="typeFieldErrors.code = validateTypeCode()"
          />
        </el-form-item>
        <el-form-item v-else :label="t('dictTypes.code')">
          <el-input v-model="typeEditorForm.code" disabled />
        </el-form-item>
        <el-form-item
          :label="t('dictTypes.name')"
          prop="name"
          required
          :error="typeFieldErrors.name || undefined"
        >
          <el-input
            v-model="typeEditorForm.name"
            :placeholder="t('dictTypes.namePlaceholder')"
            :validate-event="false"
            @update:model-value="typeFieldErrors.name = validateTypeName()"
          />
        </el-form-item>
        <!-- 对齐 Admin.NET：创建/编辑均显示 说明 字段 -->
        <el-form-item :label="t('dictTypes.descriptionLabel')">
          <el-input
            v-model="typeEditorForm.description"
            maxlength="512"
            :placeholder="t('dictTypes.descriptionPlaceholder')"
            type="textarea"
            :rows="3"
          />
        </el-form-item>
        <!-- 对齐 Admin.NET：创建/编辑均显示 排序 字段 -->
        <el-form-item
          :label="t('dictTypes.displayOrder')"
          prop="displayOrder"
          :error="typeFieldErrors.displayOrder || undefined"
        >
          <el-input
            v-model="typeEditorForm.displayOrder"
            type="number"
            :validate-event="false"
            @update:model-value="typeFieldErrors.displayOrder = validateTypeDisplayOrder()"
          />
        </el-form-item>
      </el-form>
    </ArtFormDialog>

    <ArtFormDialog
      v-model:open="itemEditorOpen"
      :title="itemEditorMode === 'create' ? t('dictItems.createDialogTitle') : t('dictItems.editDialogTitle')"
      :saving="changing"
      :confirm-label="t('users.confirm')"
      :cancel-label="t('users.cancel')"
      confirm-test-id="dict-items-editor-submit"
      :show-confirm="itemEditorMode === 'create' ? canCreate : canUpdate"
      @confirm="submitItemEditor"
    >
      <div v-if="problem" class="art-inline-alert" role="alert">{{ problem.title }} <code translate="no">{{ problem.code }}</code></div>
      <el-form
        :disabled="changing"
        ref="itemEditorFormRef"
        data-testid="dict-items-editor-form"
        :model="itemEditorForm"
        label-width="96px"
        class="dict-items-editor-form"
        data-dict-items-create-form
      >
        <el-form-item
          :label="t('dictItems.label')"
          prop="label"
          required
          :error="itemFieldErrors.label || undefined"
        >
          <el-input
            v-model="itemEditorForm.label"
            :placeholder="t('dictItems.labelPlaceholder')"
            :validate-event="false"
            @update:model-value="itemFieldErrors.label = validateItemLabel()"
          />
        </el-form-item>
        <el-form-item
          v-if="itemEditorMode === 'create'"
          :label="t('dictItems.value')"
          prop="value"
          required
          :error="itemFieldErrors.value || undefined"
        >
          <el-input
            v-model="itemEditorForm.value"
            :placeholder="t('dictItems.valuePlaceholder')"
            :validate-event="false"
            @update:model-value="itemFieldErrors.value = validateItemValue()"
          />
        </el-form-item>
        <el-form-item v-else :label="t('dictItems.value')">
          <el-input v-model="itemEditorForm.value" disabled />
        </el-form-item>
        <!-- 对齐 Admin.NET：颜色作为标签类型，创建/编辑均可修改 -->
        <el-form-item :label="t('dictItems.color')">
          <el-input
            v-model="itemEditorForm.color"
            maxlength="32"
            :placeholder="t('dictItems.colorPlaceholder')"
          />
        </el-form-item>
        <el-form-item
          :label="t('dictItems.displayOrder')"
          prop="displayOrder"
          :error="itemFieldErrors.displayOrder || undefined"
        >
          <el-input
            v-model="itemEditorForm.displayOrder"
            type="number"
            :validate-event="false"
            @update:model-value="itemFieldErrors.displayOrder = validateItemDisplayOrder()"
          />
        </el-form-item>
      </el-form>
    </ArtFormDialog>
  </section>
</template>

<style scoped>
.tenant-dict-types-view {
  display: flex;
  flex-direction: column;
  gap: 12px;
  height: 100%;
  min-height: 0;
}

.tenant-dict-types-view__split {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  gap: 12px;
  flex: 1;
  min-height: 0;
}

.tenant-dict-types-view__pane {
  display: flex;
  flex-direction: column;
  min-height: 0;
}

.tenant-dict-types-view__pane :deep(.el-card__body) {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-height: 0;
}

.tenant-dict-types-view__pane-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}

.tenant-dict-types-view__pane-header :deep(span) {
  font-weight: 600;
  font-size: 14px;
}

.tenant-dict-items__label-tag {
  font-weight: 500;
}

.tenant-dict-types-editor-form,
.dict-items-editor-form {
  padding-top: 8px;
}

/* 自定义校验提示可换行，窄屏下保留下一字段的完整输入区域。 */
.tenant-dict-types-editor-form :deep(.el-form-item__error),
.dict-items-editor-form :deep(.el-form-item__error) {
  position: static;
  flex-basis: 100%;
  line-height: 1.4;
}

.art-sr-heading {
  position: absolute;
  width: 1px;
  height: 1px;
  padding: 0;
  margin: -1px;
  overflow: hidden;
  clip: rect(0, 0, 0, 0);
  white-space: nowrap;
  border: 0;
}

/* 窄屏回退为上下布局，保证移动端可读性 */
@media (max-width: 1100px) {
  .tenant-dict-types-view__split {
    grid-template-columns: minmax(0, 1fr);
    /* 与宿主字典保持同一窄屏布局，给主从表各自留出操作空间。 */
    grid-auto-rows: minmax(38rem, 100%);
    overflow-y: auto;
  }
}
</style>
