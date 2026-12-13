<script setup lang="ts">
import { computed, ref, toRaw, watch } from 'vue';
import { useRouter } from 'vue-router';
import {
  ElButton,
  ElCard,
  ElInput,
  ElMessageBox,
  ElOption,
  ElPagination,
  ElSelect,
  ElSwitch,
  ElTabPane,
  ElTable,
  ElTableColumn,
  ElTabs
} from 'element-plus';
import {
  isCodeGenerationPreviewRequest,
  isFullNetProblemDetails,
  type CodeGenerationEntityCapabilitiesRequest,
  type CodeGenerationPreviewRequest,
  type CodeGenerationRelationshipRequest,
  type CodeGenerationScene,
  type CodeGenerationTemplateResponse,
  type FullNetProblemDetails
} from '@fullnet/client-contracts';
import { useHostOperationScope } from '../composables/useHostOperationScope';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import PermissionGate from '../components/PermissionGate.vue';
import {
  listCodeGenerationCatalogColumns,
  listCodeGenerationCatalogTables,
  syncCodeGenerationCatalogColumns
} from '../api/code-generation-catalog';
import {
  createCodeGenerationTemplate,
  deleteCodeGenerationTemplate,
  listCodeGenerationTemplates,
  updateCodeGenerationTemplate
} from '../api/code-generation-templates';

/** 工作台只编辑显式能力 Schema，排除遗留 hasVersion 分支。 */
type ModernPreviewRequest = CodeGenerationPreviewRequest & {
  entityCapabilities: CodeGenerationEntityCapabilitiesRequest;
  scene: CodeGenerationScene;
  relationships: CodeGenerationRelationshipRequest[];
};

function isModernPreviewRequest(
  value: CodeGenerationPreviewRequest
): value is ModernPreviewRequest {
  return 'entityCapabilities' in value
    && value.entityCapabilities !== undefined
    && 'scene' in value
    && value.scene !== undefined
    && 'relationships' in value
    && Array.isArray(value.relationships);
}

const session = useSessionStore();
const router = useRouter();
const { t } = useAdminI18n();
function isControlAllowed(scalar: string, control: string): boolean {
  const type = scalar.toLowerCase().replaceAll('.', '');
  if (type === 'string') return control === 'text' || control === 'textarea';
  if (type === 'boolean') return control === 'switch';
  if (type === 'datetimeutc') return control === 'datetime';
  if (type === 'uuid') return control === 'uuid';
  return ['int32', 'int64', 'decimal'].includes(type) && control === 'number';
}
const activeTab = ref('basics');

const defaultSchema = (): CodeGenerationPreviewRequest => ({
  ownerKey: 'acme',
  moduleKey: 'catalog',
  entityKey: 'product',
  databaseTableName: 'acme_catalog_product',
  rootNamespace: 'Acme.Modules.Catalog',
  clrTypeName: 'Product',
  apiResourceName: 'products',
  permissionResourceName: 'products',
  dataScope: 'TenantRequired',
  entityCapabilities: {
    deleteMode: 'soft.delete',
    hasCreatedAudit: true,
    hasUpdatedAudit: true,
    hasDeletedAudit: true,
    hasVersion: true,
    ownershipMode: 'none'
  },
  scene: 'single',
  relationships: [],
  columns: [
    {
      databaseName: 'Id',
      clrPropertyName: 'Id',
      jsonPropertyName: 'id',
      scalarType: 'Uuid',
      isNullable: false,
      maxLength: null,
      numericPrecision: null,
      numericScale: null,
      ui: {
        controlKind: 'uuid',
        showInList: true,
        includeInCreate: false,
        includeInUpdate: false,
        required: false,
        sortable: true,
        queryable: false,
        queryKind: 'none',
        unique: false,
        includeInImportExport: false
      }
    },
    {
      databaseName: 'TenantId',
      clrPropertyName: 'TenantId',
      jsonPropertyName: 'tenantId',
      scalarType: 'Uuid',
      isNullable: false,
      maxLength: null,
      numericPrecision: null,
      numericScale: null,
      ui: {
        controlKind: 'uuid',
        showInList: false,
        includeInCreate: false,
        includeInUpdate: false,
        required: false,
        sortable: false,
        queryable: false,
        queryKind: 'none',
        unique: false,
        includeInImportExport: false
      }
    },
    {
      databaseName: 'Name',
      clrPropertyName: 'Name',
      jsonPropertyName: 'displayName',
      scalarType: 'String',
      isNullable: false,
      maxLength: 200,
      numericPrecision: null,
      numericScale: null,
      ui: {
        controlKind: 'text',
        showInList: true,
        includeInCreate: true,
        includeInUpdate: true,
        required: true,
        sortable: true,
        queryable: true,
        queryKind: 'contains',
        unique: false,
        includeInImportExport: false
      }
    },
    {
      databaseName: 'IsActive',
      clrPropertyName: 'IsActive',
      jsonPropertyName: 'isActive',
      scalarType: 'Boolean',
      isNullable: false,
      maxLength: null,
      numericPrecision: null,
      numericScale: null,
      ui: {
        controlKind: 'switch',
        showInList: true,
        includeInCreate: true,
        includeInUpdate: true,
        required: true,
        sortable: true,
        queryable: true,
        queryKind: 'equals',
        unique: false,
        includeInImportExport: false
      }
    },
    {
      databaseName: 'Version',
      clrPropertyName: 'Version',
      jsonPropertyName: 'version',
      scalarType: 'Int64',
      isNullable: false,
      maxLength: null,
      numericPrecision: null,
      numericScale: null,
      ui: {
        controlKind: 'number',
        showInList: false,
        includeInCreate: false,
        includeInUpdate: false,
        required: false,
        sortable: false,
        queryable: false,
        queryKind: 'none',
        unique: false,
        includeInImportExport: false
      }
    },
    // 默认能力启用创建、更新和软删除审计，对应的服务端维护列必须完整存在。
    { databaseName: 'CreatedAtUtc', clrPropertyName: 'CreatedAtUtc', jsonPropertyName: 'createdAtUtc',
      scalarType: 'DateTimeUtc', isNullable: false, maxLength: null, numericPrecision: null, numericScale: null },
    { databaseName: 'CreatedById', clrPropertyName: 'CreatedById', jsonPropertyName: 'createdById',
      scalarType: 'Uuid', isNullable: false, maxLength: null, numericPrecision: null, numericScale: null },
    { databaseName: 'UpdatedAtUtc', clrPropertyName: 'UpdatedAtUtc', jsonPropertyName: 'updatedAtUtc',
      scalarType: 'DateTimeUtc', isNullable: true, maxLength: null, numericPrecision: null, numericScale: null },
    { databaseName: 'UpdatedById', clrPropertyName: 'UpdatedById', jsonPropertyName: 'updatedById',
      scalarType: 'Uuid', isNullable: true, maxLength: null, numericPrecision: null, numericScale: null },
    { databaseName: 'IsDeleted', clrPropertyName: 'IsDeleted', jsonPropertyName: 'isDeleted',
      scalarType: 'Boolean', isNullable: false, maxLength: null, numericPrecision: null, numericScale: null },
    { databaseName: 'DeletedAtUtc', clrPropertyName: 'DeletedAtUtc', jsonPropertyName: 'deletedAtUtc',
      scalarType: 'DateTimeUtc', isNullable: true, maxLength: null, numericPrecision: null, numericScale: null },
    { databaseName: 'DeletedById', clrPropertyName: 'DeletedById', jsonPropertyName: 'deletedById',
      scalarType: 'Uuid', isNullable: true, maxLength: null, numericPrecision: null, numericScale: null }
  ]
});

const schema = ref<CodeGenerationPreviewRequest>(defaultSchema());
const schemaText = ref(JSON.stringify(defaultSchema(), null, 2));
const templates = ref<CodeGenerationTemplateResponse[]>([]);
const selectedTemplate = ref<CodeGenerationTemplateResponse>();
const templateName = ref('');
const templateDescription = ref('');
const tableNames = ref<string[]>([]);
const skippedColumnNames = ref<string[]>([]);
const addedColumnNames = ref<string[]>([]);
const filterName = ref('');
const filterTableName = ref('');
// 翻页和写后刷新仅使用用户已提交的条件，输入中的筛选草稿不能改变结果集。
let appliedFilters = { name: '', tableName: '' };
const page = ref(1);
const pageSize = ref(20);
const total = ref(0);
const loading = ref(false);
const changing = ref(false);
const problem = ref<FullNetProblemDetails>();
const savedOutsidePage = ref(false);
const canCreate = computed(() => session.can('codegen.templates.create'));
const canUpdate = computed(() => session.can('codegen.templates.update'));
const canDelete = computed(() => session.can('codegen.templates.delete'));
const canReadCatalog = computed(() => session.can('codegen.catalog.read'));
const showForm = computed(() => !!selectedTemplate.value || canCreate.value);
const readOnly = computed(() => !!selectedTemplate.value && !canUpdate.value);
const showRelationships = computed(
  () => isModernPreviewRequest(schema.value) && schema.value.scene !== 'single'
);
const capabilities = computed({
  get: () => (isModernPreviewRequest(schema.value)
    ? schema.value.entityCapabilities
    : undefined),
  set: (value: CodeGenerationEntityCapabilitiesRequest | undefined) => {
    if (!value || !isModernPreviewRequest(schema.value)) {
      return;
    }
    const current = schema.value;
    schema.value = {
      ...current,
      entityCapabilities: value,
      scene: current.scene,
      relationships: current.relationships
    };
  }
});
const relationships = computed({
  get: (): CodeGenerationRelationshipRequest[] => (
    isModernPreviewRequest(schema.value)
      ? schema.value.relationships
      : []
  ),
  set: (value: CodeGenerationRelationshipRequest[]) => {
    if (!isModernPreviewRequest(schema.value)) {
      return;
    }
    const current = schema.value;
    schema.value = {
      ...current,
      entityCapabilities: current.entityCapabilities,
      scene: current.scene,
      relationships: value
    };
  }
});

watch(showRelationships, (visible) => {
  if (!visible && activeTab.value === 'relationships') {
    activeTab.value = 'basics';
  }
});

// 高级编辑中的无效草稿不能被旧的可视化模型覆盖，也不能在其他标签页误保存。
function beforeTabChange(next: string | number, previous: string | number): boolean {
  if (changing.value) return false;
  if (previous === 'json') {
    const parsed = readSchema();
    if (!parsed) return false;
    schema.value = parsed;
    problem.value = undefined;
  }
  if (next === 'json') syncSchemaText();
  return true;
}

const scope = useHostOperationScope(session, 'codegen.templates.read', () => {
  loading.value = changing.value = false;
  templates.value = [];
  tableNames.value = [];
  filterName.value = filterTableName.value = '';
  appliedFilters = { name: '', tableName: '' };
  page.value = 1;
  total.value = 0;
  problem.value = undefined;
  clearSelection();
}, resume);
const { canRead } = scope;
let listRequest: ReturnType<typeof scope.begin>;

function resume(): void {
  if (!canRead.value) return;
  void load();
  void loadTables();
}


async function load(): Promise<void> {
  if (!canRead.value || changing.value) return;
  await readDirectory(false);
}

async function readDirectory(afterWrite: boolean): Promise<void> {
  const request = scope.begin('codegen.templates.read');
  if (!request) return;
  listRequest?.cancel();
  listRequest = request;
  savedOutsidePage.value = false;
  loading.value = true;
  problem.value = undefined;
  try {
    const filters = appliedFilters;
    let result = await listCodeGenerationTemplates(page.value, pageSize.value, filters, request.signal);
    if (!request.current()) return;
    // 删除末页最后一项后只补读新末页，禁止以旧行数推算过滤后的总数。
    const lastPage = Math.max(1, Math.ceil(result.total / result.pageSize));
    if (result.page > lastPage) {
      result = await listCodeGenerationTemplates(lastPage, result.pageSize, filters, request.signal);
    }
    if (!request.current()) return;
    templates.value = result.items;
    savedOutsidePage.value = afterWrite && !!selectedTemplate.value
      && !result.items.some(item => item.id === selectedTemplate.value?.id);
    total.value = result.total;
    page.value = result.page;
    pageSize.value = result.pageSize;
  } catch (error: unknown) {
    if (!request.current()) return;
    templates.value = [];
    total.value = 0;
    problem.value = afterWrite
      ? { status: 503, code: 'client.codegen_template_refresh_failed', title: t('codeGenerationTemplates.refreshFailed') }
      : readProblem(error, 'codeGenerationTemplates.loadFailed');
  } finally {
    if (request.current()) loading.value = false;
    request.finish();
  }
}

async function search(): Promise<void> {
  if (changing.value) return;
  appliedFilters = { name: filterName.value.trim(), tableName: filterTableName.value.trim() };
  page.value = 1;
  await load();
}

async function resetFilters(): Promise<void> {
  if (changing.value) return;
  filterName.value = '';
  filterTableName.value = '';
  await search();
}

async function loadTables(): Promise<void> {
  if (!canCreate.value && !canUpdate.value) return;
  const request = scope.begin('codegen.catalog.read');
  if (!request) return;
  try {
    const tables = await listCodeGenerationCatalogTables(request.signal);
    if (request.current()) tableNames.value = tables.map(item => item.tableName);
  } catch (error: unknown) {
    if (request.current()) problem.value = readProblem(error, 'codeGenerationTemplates.operationFailed');
  } finally {
    request.finish();
  }
}

function loadTemplate(template: CodeGenerationTemplateResponse): void {
  savedOutsidePage.value = false;
  problem.value = undefined;
  selectedTemplate.value = template;
  templateName.value = template.name;
  templateDescription.value = template.description ?? '';
  schema.value = structuredClone(toRaw(template.schema));
  schemaText.value = JSON.stringify(template.schema, null, 2);
  skippedColumnNames.value = [];
  addedColumnNames.value = [];
  activeTab.value = 'basics';
}

function clearSelection(): void {
  savedOutsidePage.value = false;
  problem.value = undefined;
  selectedTemplate.value = undefined;
  templateName.value = '';
  templateDescription.value = '';
  schema.value = defaultSchema();
  schemaText.value = JSON.stringify(defaultSchema(), null, 2);
  skippedColumnNames.value = [];
  addedColumnNames.value = [];
  activeTab.value = 'basics';
}

function syncSchemaText(): void {
  schemaText.value = JSON.stringify(schema.value, null, 2);
}

// 从确认开始锁定编辑器，写入结束前不能切换目标，撤权或换号后也不接入旧回执。
async function change(permission: string, action: (request: NonNullable<ReturnType<typeof scope.begin>>) => Promise<void>): Promise<void> {
  if (!canRead.value || changing.value || loading.value) return;
  const request = scope.begin(permission);
  if (!request) return;
  changing.value = true;
  problem.value = undefined;
  try {
    await action(request);
  } catch (error: unknown) {
    if (request.current() && error !== 'cancel' && error !== 'close') problem.value = readProblem(error);
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
}

function loadColumns(sync: boolean): void {
  const table = schema.value.databaseTableName;
  void change('codegen.catalog.read', async request => {
    const result = sync
      ? await syncCodeGenerationCatalogColumns(table, schema.value.columns, request.signal)
      : { ...await listCodeGenerationCatalogColumns(table, request.signal), addedColumnNames: [] };
    if (!request.current() || table !== schema.value.databaseTableName) return;
    if (result.tableName !== table) throw new Error('client.codegen_table_mismatch');
    schema.value = { ...schema.value, columns: result.columns };
    skippedColumnNames.value = result.skippedColumnNames;
    addedColumnNames.value = result.addedColumnNames;
    syncSchemaText();
  });
}

function saveTemplate(): void {
  const current = currentSchema();
  const name = templateName.value.trim();
  if (!current || selectedTemplate.value || !name) return;
  void change('codegen.templates.create', async request => {
    const saved = await createCodeGenerationTemplate({
      name,
      description: templateDescription.value.trim() || null,
      schema: current
    }, request.signal);
    if (!request.current()) return;
    if (saved.version !== 1 || saved.name !== name || templates.value.some(item => item.id === saved.id)) {
      throw new Error('client.codegen_template_mismatch');
    }
    loadTemplate(saved);
    await readDirectory(true);
  });
}

function updateTemplate(): void {
  const selected = selectedTemplate.value;
  const current = currentSchema();
  const name = templateName.value.trim();
  if (!selected || !current || !name) return;
  void change('codegen.templates.update', async request => {
    const saved = await updateCodeGenerationTemplate(selected.id, {
      name,
      description: templateDescription.value.trim() || null,
      schema: current,
      version: selected.version
    }, request.signal);
    if (!request.current()) return;
    if (saved.id !== selected.id || saved.version !== selected.version + 1 || saved.name !== name) {
      throw new Error('client.codegen_template_mismatch');
    }
    loadTemplate(saved);
    await readDirectory(true);
  });
}

function copyTemplate(template: CodeGenerationTemplateResponse): void {
  void change('codegen.templates.create', async request => {
    const copyName = `${template.name.slice(0, 121)} (copy)`;
    const saved = await createCodeGenerationTemplate({
      name: copyName,
      description: template.description,
      schema: structuredClone(toRaw(template.schema))
    }, request.signal);
    if (!request.current()) return;
    if (templates.value.some(item => item.id === saved.id) || saved.version !== 1 || saved.name !== copyName) {
      throw new Error('client.codegen_template_mismatch');
    }
    loadTemplate(saved);
    await readDirectory(true);
  });
}

async function openPreview(template: CodeGenerationTemplateResponse): Promise<void> {
  if (!canRead.value || changing.value || !session.can('codegen.previews.read')) return;
  await router.push({
    path: '/code-generation/previews',
    query: { templateId: template.id }
  });
}

function removeTemplate(): void {
  const selected = selectedTemplate.value;
  if (!selected) return;
  void change('codegen.templates.delete', async request => {
    await ElMessageBox.confirm(
      t('codeGenerationTemplates.confirmDelete', { name: selected.name }),
      t('codeGeneration.templateDelete'),
      {
        type: 'warning',
        confirmButtonText: t('codeGeneration.templateDelete'),
        cancelButtonText: t('status.back')
      }
    );
    if (!request.current() || selectedTemplate.value !== selected) return;
    await deleteCodeGenerationTemplate(selected.id, selected.version, request.signal);
    if (!request.current()) return;
    clearSelection();
    await readDirectory(true);
  });
}

function addRelationship(): void {
  if (!isModernPreviewRequest(schema.value)) {
    return;
  }
  const current = schema.value;
  const scope = current.dataScope;
  relationships.value = [
    ...relationships.value,
    {
      principalEntityKey: current.entityKey,
      principalColumnName: 'Id',
      principalDataScope: scope,
      dependentEntityKey: current.entityKey,
      dependentColumnName: 'ParentId',
      dependentDataScope: scope,
      cascadeDelete: false
    }
  ];
  syncSchemaText();
}

function removeRelationship(index: number): void {
  relationships.value = relationships.value.filter((_, i) => i !== index);
  syncSchemaText();
}

function currentSchema(): CodeGenerationPreviewRequest | undefined {
  if (activeTab.value === 'json') {
    return readSchema();
  }
  if (!isCodeGenerationPreviewRequest(schema.value)
    || schema.value.columns.length === 0) {
    problem.value = clientProblem('client.codegen_invalid_schema');
    return undefined;
  }
  syncSchemaText();
  return schema.value;
}

function readSchema(): CodeGenerationPreviewRequest | undefined {
  let input: unknown;
  try {
    input = JSON.parse(schemaText.value);
  } catch {
    problem.value = clientProblem('client.codegen_invalid_json');
    return undefined;
  }
  if (!isCodeGenerationPreviewRequest(input)) {
    problem.value = clientProblem('client.codegen_invalid_schema');
    return undefined;
  }
  return input;
}

function clientProblem(code: string): FullNetProblemDetails {
  return { status: 400, code, title: t('codeGeneration.invalidInput') };
}

function readProblem(
  error: unknown,
  fallbackCode: 'codeGenerationTemplates.loadFailed' | 'codeGenerationTemplates.operationFailed'
    = 'codeGenerationTemplates.operationFailed'
): FullNetProblemDetails {
  return isFullNetProblemDetails(error)
    ? error
    : { status: 500, code: fallbackCode, title: t(fallbackCode) };
}
</script>

<template>
  <section v-if="canRead" class="code-generation-templates-view art-page-stack art-full-height" :aria-busy="loading">
    <header class="art-page-header">
      <p class="art-eyebrow">{{ t('codeGenerationTemplates.eyebrow') }}</p>
      <h1>{{ t('codeGenerationTemplates.title') }}</h1>
      <p>{{ t('codeGenerationTemplates.description') }}</p>
    </header>

    <p v-if="savedOutsidePage" role="status" data-testid="codegen-template-outside-page">
      {{ t('codeGenerationTemplates.savedOutsidePage') }}
    </p>
    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
      <code v-if="problem.traceId" translate="no">{{ problem.traceId }}</code>
      <ElButton v-if="problem.code === 'client.codegen_template_refresh_failed'" :disabled="changing || loading" @click="load">
        {{ t('codeGeneration.templatesRefresh') }}
      </ElButton>
    </div>

    <ElCard class="art-card">
      <template #header>
        <h2>{{ t('codeGeneration.templatesTitle') }}</h2>
      </template>
      <div class="art-form-grid" data-testid="codegen-template-filters">
        <ElInput
          v-model="filterName"
          data-testid="codegen-template-filter-name"
          clearable
          :placeholder="t('codeGeneration.templateName')"
          @keyup.enter="search"
        />
        <ElInput
          v-model="filterTableName"
          data-testid="codegen-template-filter-table"
          clearable
          :placeholder="t('codeGenerationTemplates.table')"
          @keyup.enter="search"
        />
        <div class="art-form-actions">
          <ElButton type="primary" data-testid="codegen-template-filter-search" :disabled="changing" :loading="loading" @click="search">
            {{ t('codeGenerationTemplates.search') }}
          </ElButton>
          <ElButton data-testid="codegen-template-filter-reset" :disabled="loading || changing" @click="resetFilters">
            {{ t('codeGenerationTemplates.resetFilters') }}
          </ElButton>
          <PermissionGate code="codegen.templates.create">
            <ElButton plain data-testid="codegen-template-new" :disabled="changing" @click="clearSelection">
              {{ t('codeGenerationTemplates.createTitle') }}
            </ElButton>
          </PermissionGate>
        </div>
      </div>
      <p v-if="!templates.length && !loading && !problem" class="art-empty-state">{{ t('codeGeneration.templatesEmpty') }}</p>
      <ElTable v-if="templates.length" :data="templates" stripe data-testid="codegen-template-table">
        <ElTableColumn prop="name" :label="t('codeGeneration.templateName')" min-width="160" />
        <ElTableColumn :label="t('codeGenerationTemplates.table')" min-width="180">
          <template #default="{ row }">
            {{ (row as CodeGenerationTemplateResponse).schema.databaseTableName }}
          </template>
        </ElTableColumn>
        <ElTableColumn :label="t('codeGenerationTemplates.scene')" min-width="110">
          <template #default="{ row }">
            {{ 'scene' in (row as CodeGenerationTemplateResponse).schema
              ? (row as CodeGenerationTemplateResponse).schema.scene
              : '—' }}
          </template>
        </ElTableColumn>
        <ElTableColumn :label="t('codeGenerationTemplates.moduleKey')" min-width="100">
          <template #default="{ row }">
            {{ (row as CodeGenerationTemplateResponse).schema.moduleKey }}
          </template>
        </ElTableColumn>
        <ElTableColumn :label="t('codeGenerationTemplates.entityKey')" min-width="100">
          <template #default="{ row }">
            {{ (row as CodeGenerationTemplateResponse).schema.entityKey }}
          </template>
        </ElTableColumn>
        <ElTableColumn :label="t('codeGenerationTemplates.version')" width="90">
          <template #default="{ row }">
            v{{ (row as CodeGenerationTemplateResponse).version }}
          </template>
        </ElTableColumn>
        <ElTableColumn :label="t('users.columnActions')" width="280" fixed="right">
          <template #default="{ row }">
            <ElButton
              plain
              size="small"
              :disabled="changing || loading"
              data-testid="codegen-template-load"
              @click="loadTemplate(row as CodeGenerationTemplateResponse)"
            >
              {{ t(canUpdate ? 'codeGenerationTemplates.editAction' : 'codeGenerationTemplates.viewAction') }}
            </ElButton>
            <ElButton
              plain
              size="small"
              v-if="session.can('codegen.previews.read')"
              :disabled="changing || loading"
              data-testid="codegen-template-preview-link"
              @click="openPreview(row as CodeGenerationTemplateResponse)"
            >
              {{ t('codeGenerationTemplates.previewAction') }}
            </ElButton>
            <PermissionGate code="codegen.templates.create">
              <ElButton
                plain
                size="small"
                data-testid="codegen-template-copy"
                :disabled="changing || loading"
                @click="copyTemplate(row as CodeGenerationTemplateResponse)"
              >
                {{ t('codeGenerationTemplates.copyAction') }}
              </ElButton>
            </PermissionGate>
          </template>
        </ElTableColumn>
      </ElTable>
      <div class="art-table__pagination center custom-pagination">
        <ElPagination
          :disabled="changing"
          v-model:current-page="page"
          v-model:page-size="pageSize"
          :total="total"
          background
          layout="total, sizes, prev, pager, next, jumper"
          :page-sizes="[10, 20, 50, 100]"
          @current-change="load"
          @size-change="load"
        />
      </div>
    </ElCard>

    <ElCard v-if="showForm" class="art-card" :aria-busy="changing">
      <template #header>
        <h2 v-if="readOnly">{{ selectedTemplate?.name }}</h2>
        <h2 v-else>{{ selectedTemplate ? t('codeGenerationTemplates.editTitle') : t('codeGenerationTemplates.createTitle') }}</h2>
      </template>
      <div v-if="readOnly">
        <p v-if="selectedTemplate?.description">{{ selectedTemplate.description }}</p>
        <ElInput
          :model-value="schemaText"
          data-testid="codegen-template-detail"
          type="textarea"
          readonly
          :rows="16"
          spellcheck="false"
          :aria-label="t('codeGenerationTemplates.tabJson')"
        />
      </div>
      <ElTabs v-else v-model="activeTab" :before-leave="beforeTabChange" :inert="changing">
        <ElTabPane :label="t('codeGenerationTemplates.tabBasics')" name="basics">
          <div class="art-form-grid">
            <ElInput v-model="templateName" data-testid="codegen-template-name" maxlength="128" :placeholder="t('codeGeneration.templateName')" />
            <ElInput v-model="templateDescription" type="textarea" :rows="2" maxlength="512" :placeholder="t('codeGeneration.templateDescription')" />
            <ElSelect
              v-if="canReadCatalog"
              v-model="schema.databaseTableName" :aria-label="t('codeGenerationTemplates.table')"
              filterable
              data-testid="codegen-template-database-table"
              :placeholder="t('codeGenerationTemplates.table')"
            >
              <ElOption v-for="tableName in tableNames" :key="tableName" :label="tableName" :value="tableName" />
            </ElSelect>
            <ElInput v-else v-model="schema.databaseTableName" :placeholder="t('codeGenerationTemplates.table')" />
            <div class="art-form-actions">
              <PermissionGate code="codegen.catalog.read">
                <ElButton data-testid="codegen-template-load-table" :disabled="changing || loading" @click="loadColumns(false)">
                  {{ t('codeGenerationTemplates.loadTable') }}
                </ElButton>
                <ElButton data-testid="codegen-template-sync-columns" :disabled="changing || loading" @click="loadColumns(true)">
                  {{ t('codeGenerationTemplates.syncColumns') }}
                </ElButton>
              </PermissionGate>
            </div>
            <ElInput v-model="schema.ownerKey" :placeholder="t('codeGenerationTemplates.ownerKey')" />
            <ElInput v-model="schema.moduleKey" :placeholder="t('codeGenerationTemplates.moduleKey')" />
            <ElInput v-model="schema.entityKey" :placeholder="t('codeGenerationTemplates.entityKey')" />
            <ElInput v-model="schema.rootNamespace" :placeholder="t('codeGenerationTemplates.rootNamespace')" />
            <ElInput v-model="schema.clrTypeName" :placeholder="t('codeGenerationTemplates.clrTypeName')" />
            <ElInput v-model="schema.apiResourceName" :placeholder="t('codeGenerationTemplates.apiResourceName')" />
            <ElInput v-model="schema.permissionResourceName" :placeholder="t('codeGenerationTemplates.permissionResourceName')" />
            <ElSelect v-model="schema.dataScope" :aria-label="t('codeGenerationTemplates.dataScope')" :placeholder="t('codeGenerationTemplates.dataScope')">
              <ElOption label="TenantRequired" value="TenantRequired" />
              <ElOption label="HostOnly" value="HostOnly" />
              <ElOption label="Global" value="Global" />
            </ElSelect>
            <ElSelect v-if="'scene' in schema" v-model="schema.scene" :aria-label="t('codeGenerationTemplates.scene')" :placeholder="t('codeGenerationTemplates.scene')">
              <ElOption label="single" value="single" />
              <ElOption label="tree" value="tree" />
              <ElOption label="master.detail" value="master.detail" />
              <ElOption label="many.to.many" value="many.to.many" />
            </ElSelect>
          </div>
        </ElTabPane>

        <ElTabPane v-if="capabilities" :label="t('codeGenerationTemplates.tabCapabilities')" name="capabilities">
          <div class="art-form-grid">
            <ElSelect v-model="capabilities.deleteMode" :aria-label="t('codeGenerationTemplates.deleteMode')" :placeholder="t('codeGenerationTemplates.deleteMode')">
              <ElOption label="soft.delete" value="soft.delete" />
              <ElOption label="hard.delete" value="hard.delete" />
              <ElOption label="immutable" value="immutable" />
            </ElSelect>
            <ElSelect v-model="capabilities.ownershipMode" :aria-label="t('codeGenerationTemplates.ownershipMode')" :placeholder="t('codeGenerationTemplates.ownershipMode')">
              <ElOption label="none" value="none" />
              <ElOption label="organization.unit" value="organization.unit" />
            </ElSelect>
            <label>
              {{ t('codeGenerationTemplates.hasCreatedAudit') }}
              <ElSwitch v-model="capabilities.hasCreatedAudit" />
            </label>
            <label>
              {{ t('codeGenerationTemplates.hasUpdatedAudit') }}
              <ElSwitch v-model="capabilities.hasUpdatedAudit" />
            </label>
            <label>
              {{ t('codeGenerationTemplates.hasDeletedAudit') }}
              <ElSwitch v-model="capabilities.hasDeletedAudit" />
            </label>
            <label>
              {{ t('codeGenerationTemplates.hasVersion') }}
              <ElSwitch v-model="capabilities.hasVersion" />
            </label>
          </div>
        </ElTabPane>

        <ElTabPane :label="t('codeGenerationTemplates.tabColumns')" name="columns">
          <p v-if="skippedColumnNames.length">
            {{ t('codeGenerationTemplates.skippedColumns', { names: skippedColumnNames.join(', ') }) }}
          </p>
          <p v-if="addedColumnNames.length">
            {{ t('codeGenerationTemplates.addedColumns', { names: addedColumnNames.join(', ') }) }}
          </p>
          <ElTable :data="schema.columns" stripe data-testid="codegen-template-columns">
            <ElTableColumn prop="databaseName" :label="t('codeGenerationTemplates.columnName')" min-width="120" />
            <ElTableColumn prop="scalarType" :label="t('codeGenerationTemplates.scalarType')" min-width="100" />
            <ElTableColumn :label="t('codeGenerationTemplates.controlKind')" min-width="120">
              <template #default="{ row }">
                <ElSelect v-if="row.ui" v-model="row.ui.controlKind">
                  <ElOption label="text" value="text" :disabled="!isControlAllowed(row.scalarType, 'text')" />
                  <ElOption label="textarea" value="textarea" :disabled="!isControlAllowed(row.scalarType, 'textarea')" />
                  <ElOption label="number" value="number" :disabled="!isControlAllowed(row.scalarType, 'number')" />
                  <ElOption label="switch" value="switch" :disabled="!isControlAllowed(row.scalarType, 'switch')" />
                  <ElOption label="datetime" value="datetime" :disabled="!isControlAllowed(row.scalarType, 'datetime')" />
                  <ElOption label="uuid" value="uuid" :disabled="!isControlAllowed(row.scalarType, 'uuid')" />
                </ElSelect>
              </template>
            </ElTableColumn>
            <ElTableColumn :label="t('codeGenerationTemplates.queryKind')" min-width="110">
              <template #default="{ row }">
                <ElSelect v-if="row.ui" v-model="row.ui.queryKind" data-testid="codegen-column-query-kind">
                  <ElOption label="none" value="none" />
                  <ElOption label="equals" value="equals" />
                  <ElOption label="contains" value="contains" />
                  <ElOption label="range" value="range" />
                </ElSelect>
              </template>
            </ElTableColumn>
            <ElTableColumn :label="t('codeGenerationTemplates.showInList')" width="80">
              <template #default="{ row }">
                <ElSwitch v-if="row.ui" v-model="row.ui.showInList" />
              </template>
            </ElTableColumn>
            <ElTableColumn :label="t('codeGenerationTemplates.includeInCreate')" width="80">
              <template #default="{ row }">
                <ElSwitch v-if="row.ui" v-model="row.ui.includeInCreate" />
              </template>
            </ElTableColumn>
            <ElTableColumn :label="t('codeGenerationTemplates.includeInUpdate')" width="80">
              <template #default="{ row }">
                <ElSwitch v-if="row.ui" v-model="row.ui.includeInUpdate" />
              </template>
            </ElTableColumn>
            <ElTableColumn :label="t('codeGenerationTemplates.required')" width="80">
              <template #default="{ row }">
                <ElSwitch v-if="row.ui" v-model="row.ui.required" />
              </template>
            </ElTableColumn>
            <ElTableColumn :label="t('codeGenerationTemplates.sortable')" width="80">
              <template #default="{ row }">
                <ElSwitch v-if="row.ui" v-model="row.ui.sortable" data-testid="codegen-column-sortable" />
              </template>
            </ElTableColumn>
            <ElTableColumn :label="t('codeGenerationTemplates.queryable')" width="80">
              <template #default="{ row }">
                <ElSwitch v-if="row.ui" v-model="row.ui.queryable" />
              </template>
            </ElTableColumn>
            <ElTableColumn :label="t('codeGenerationTemplates.unique')" width="80">
              <template #default="{ row }">
                <ElSwitch v-if="row.ui" v-model="row.ui.unique" />
              </template>
            </ElTableColumn>
            <ElTableColumn :label="t('codeGenerationTemplates.includeInImportExport')" width="90">
              <template #default="{ row }">
                <ElSwitch v-if="row.ui" v-model="row.ui.includeInImportExport" disabled :title="t('codeGenerationTemplates.importExportUnavailable')" data-testid="codegen-column-import-export" />
              </template>
            </ElTableColumn>
          </ElTable>
          <p>{{ t('codeGenerationTemplates.importExportUnavailable') }}</p>
        </ElTabPane>

        <ElTabPane
          v-if="showRelationships"
          :label="t('codeGenerationTemplates.tabRelationships')"
          name="relationships"
        >
          <div class="art-form-actions">
            <ElButton data-testid="codegen-relationship-add" @click="addRelationship">
              {{ t('codeGenerationTemplates.addRelationship') }}
            </ElButton>
          </div>
          <ElCard
            v-for="(relationship, index) in relationships"
            :key="index"
            class="art-card"
            shadow="never"
          >
            <div class="art-form-grid">
              <ElInput v-model="relationship.principalEntityKey" :placeholder="t('codeGenerationTemplates.principalEntityKey')" />
              <ElInput v-model="relationship.principalColumnName" :placeholder="t('codeGenerationTemplates.principalColumnName')" />
              <ElSelect v-model="relationship.principalDataScope">
                <ElOption label="TenantRequired" value="TenantRequired" />
                <ElOption label="HostOnly" value="HostOnly" />
                <ElOption label="Global" value="Global" />
              </ElSelect>
              <ElInput v-model="relationship.dependentEntityKey" :placeholder="t('codeGenerationTemplates.dependentEntityKey')" />
              <ElInput v-model="relationship.dependentColumnName" :placeholder="t('codeGenerationTemplates.dependentColumnName')" />
              <ElSelect v-model="relationship.dependentDataScope">
                <ElOption label="TenantRequired" value="TenantRequired" />
                <ElOption label="HostOnly" value="HostOnly" />
                <ElOption label="Global" value="Global" />
              </ElSelect>
              <label>
                {{ t('codeGenerationTemplates.cascadeDelete') }}
                <ElSwitch v-model="relationship.cascadeDelete" />
              </label>
              <ElButton type="danger" plain @click="removeRelationship(index)">
                {{ t('codeGenerationTemplates.removeRelationship') }}
              </ElButton>
            </div>
          </ElCard>
        </ElTabPane>

        <ElTabPane :label="t('codeGenerationTemplates.tabJson')" name="json">
          <p>{{ t('codeGenerationTemplates.tabJsonHint') }}</p>
        </ElTabPane>
      </ElTabs>

      <ElInput
        v-if="!readOnly && activeTab === 'json'"
        :disabled="changing"
        v-model="schemaText"
        data-testid="codegen-template-schema"
        type="textarea"
        :rows="16"
        spellcheck="false"
        :aria-label="t('codeGenerationTemplates.tabJson')"
      />

      <div class="art-form-actions">
        <PermissionGate code="codegen.templates.create">
          <ElButton v-if="!selectedTemplate" data-testid="codegen-template-save" :disabled="changing || loading || !templateName.trim()" @click="saveTemplate">
            {{ t('codeGeneration.templateSave') }}
          </ElButton>
        </PermissionGate>
        <PermissionGate code="codegen.templates.update">
          <ElButton v-if="selectedTemplate" data-testid="codegen-template-update" :disabled="changing || loading || !templateName.trim()" @click="updateTemplate">
            {{ t('codeGeneration.templateUpdate') }}
          </ElButton>
        </PermissionGate>
        <PermissionGate code="codegen.templates.delete">
          <ElButton v-if="selectedTemplate" type="danger" plain data-testid="codegen-template-delete" :disabled="changing || loading" @click="removeTemplate">
            {{ t('codeGeneration.templateDelete') }}
          </ElButton>
        </PermissionGate>
      </div>
    </ElCard>
  </section>
</template>
