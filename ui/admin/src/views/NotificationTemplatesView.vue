<script setup lang="ts">
import { computed, reactive, ref, shallowRef, toRaw, watch } from 'vue';
import {
  ElButton,
  ElCard,
  ElForm,
  ElFormItem,
  ElInput,
  ElInputNumber,
  ElCheckbox,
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
  readNotificationTemplateBody,
  readNotificationTemplateParameterSchema,
  type FullNetProblemDetails,
  type NotificationTemplateParameterDefinition,
  type NotificationTemplateResponse
} from '@fullnet/client-contracts';
import { workflowTemplateScenes, workflowTemplateKey, workflowParameters, type WorkflowTemplateScene } from '../workflow/workflow-notification-templates';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { useAuthorizedViewScope } from '../composables/useAuthorizedViewScope';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';
import PermissionGate from '../components/PermissionGate.vue';
import { useArtPagedTableInCard } from '../framework/art-design/composables/useArtPagedTableInCard';
import {
  createNotificationTemplate,
  listNotificationProviderTypes,
  listNotificationTemplates,
  publishNotificationTemplate,
  updateNotificationTemplate
} from '../api/notification-platform';

/** 生产未安装 Provider 时渠道只允许 inbox；参数类型闭合为 string/integer/boolean。 */
const session = useSessionStore();
const { t } = useAdminI18n();
const items = shallowRef<NotificationTemplateResponse[]>([]);
const page = ref(1);
const pageSize = ref(20);
const total = ref(0);
const selected = shallowRef<NotificationTemplateResponse>();
const editorFormRef = ref<FormInstance>();
const editorForm = reactive({
  templateKey: '',
  localeTag: 'zh-CN',
  defaultLocaleTag: 'zh-CN',
  channelKey: 'inbox',
  contentCategoryKey: 'transactional',
  draftSubject: '',
  draftBody: ''
});
const workflowScene = ref<WorkflowTemplateScene>();
const parameterName = ref('');
const parameterTypeKey = ref('string');
const parameterRequired = ref(false);
const parameters = ref<NotificationTemplateParameterDefinition[]>([]);
const classificationKey = ref('c1');
const channelOptions = ref<string[]>(['inbox']);
const loading = ref(false);
const { tableMainRef, tableHeight, syncTableLayout } = useArtPagedTableInCard(loading);
const changing = ref(false);
const problem = ref<FullNetProblemDetails>();
const validationProblem = ref<FullNetProblemDetails>();
const staleIds = reactive(new Set<string>());
const stale = computed(() => !!selected.value && staleIds.has(selected.value.id));
const busy = computed(() => loading.value || changing.value);
const savedDraft = ref('');
const dirty = computed(() => !!selected.value && (!!parameterName.value.trim() || savedDraft.value !== draftSnapshot()));
const canRead = computed(() => {
  const user = session.currentUser;
  if (!user || session.switching || !session.can('notifications.templates.read')) return false;
  return user.tenantId === null ? user.scope === 'host'
    : isGuid(user.tenantId) && user.scope === 'tenant:' + user.tenantId.replaceAll('-', '').toLowerCase();
});
const canCreate = computed(() => canRead.value && session.can('notifications.templates.create'));
const canUpdate = computed(() => canRead.value && session.can('notifications.templates.update'));
const canPublish = computed(() => canRead.value && session.can('notifications.templates.publish'));
const localeOptions = ['zh-CN', 'en-US'] as const;
const showForm = computed(() => !loading.value && !problem.value &&
  (selected.value ? (canUpdate.value || canPublish.value) : canCreate.value));
const editable = computed(() => showForm.value && !busy.value && !stale.value &&
  (selected.value ? canUpdate.value : canCreate.value));
const canChoosePreset = computed(() => editable.value && !selected.value &&
  editorForm.contentCategoryKey === 'transactional' &&
  (!!workflowScene.value || (!editorForm.templateKey && !parameters.value.length && !parameterName.value)));
const canPublishDraft = computed(() => !!selected.value && canPublish.value && !busy.value && !stale.value && !dirty.value);
const editorRules = computed<FormRules>(() => {
  const message = t('notificationTemplates.validationRequired');
  const requiredTextRule = {
    validator: (_rule: unknown, value: unknown, callback: (error?: Error) => void) => {
      if (typeof value !== 'string' || !value.trim()) {
        callback(new Error(message));
        return;
      }
      callback();
    },
    trigger: ['blur', 'change'] as const
  };
  const rules: FormRules = {
    draftSubject: [requiredTextRule],
    draftBody: [requiredTextRule]
  };
  if (!selected.value) {
    rules.templateKey = [requiredTextRule];
  }
  return rules;
});

const scope = useAuthorizedViewScope(session, resetView, load);
watch(() => session.switching, switching => {
  scope.invalidate();
  if (!switching) void load();
}, { flush: 'sync' });

function resetView(): void {
  items.value = [];
  page.value = 1;
  total.value = 0;
  staleIds.clear();
  loading.value = changing.value = false;
  channelOptions.value = ['inbox'];
  problem.value = undefined;
  resetCreateForm();
}

async function load(target = page.value, saved?: NotificationTemplateResponse): Promise<void> {
  if (!canRead.value || loading.value || (changing.value && !saved)) return;
  const request = scope.begin('notifications.templates.read');
  if (!request) return;
  loading.value = true;
  problem.value = undefined;
  resetCreateForm();
  try {
    // 渠道目录只为新建模板提供额外选项，读取失败时站内信和已有模板仍可用。
    const catalog = canCreate.value && session.can('notifications.provider_profiles.read')
      ? listNotificationProviderTypes(request.signal).catch(() => null) : [];
    const [result, types] = await Promise.all([listNotificationTemplates(target, pageSize.value, request.signal), catalog]);
    if (!request.current()) return;
    if (!types) showWarning(t('notificationTemplates.catalogFailed'));
    channelOptions.value = [...new Set(['inbox', ...(types ?? []).flatMap(type => type.supportedChannelKeys)])];
    items.value = result.items;
    page.value = result.page;
    pageSize.value = result.pageSize;
    total.value = result.total;
    staleIds.clear();
    const row = saved && result.items.find(item => item.id === saved.id && item.version === saved.version);
    if (row && (canUpdate.value || canPublish.value)) openDraft(row);
  } catch (error) {
    if (!request.current()) return;
    items.value = [];
    total.value = 0;
    problem.value = isFullNetProblemDetails(error) ? error
      : { status: 500, code: 'notificationTemplates.loadFailed', title: t('notificationTemplates.loadFailed') };
  } finally {
    if (request.current()) {
      loading.value = false;
      void syncTableLayout();
    }
    request.finish();
  }
}

function selectItem(row: NotificationTemplateResponse): void {
  const item = toRaw(row);
  if (busy.value || !(canUpdate.value || canPublish.value) || !items.value.includes(item)
    || (stale.value && selected.value === item)) return;
  openDraft(item);
}

function draftSnapshot(): string {
  return JSON.stringify([editorForm.draftSubject, editorForm.draftBody, parameters.value]);
}

function openDraft(item: NotificationTemplateResponse): void {
  resetCreateForm();
  try {
    const body = readNotificationTemplateBody(JSON.parse(item.draftBodyJson));
    const schema = readParameters(item.draftParameterSchemaJson);
    if (!body.text.trim() || !item.draftSubject.trim() || !isGuid(item.id)
      || !Number.isSafeInteger(item.version) || item.version < 1) throw new Error();
    selected.value = item;
    editorForm.templateKey = item.templateKey;
    editorForm.localeTag = item.localeTag;
    editorForm.defaultLocaleTag = item.defaultLocaleTag;
    editorForm.channelKey = item.channelKey;
    editorForm.contentCategoryKey = item.contentCategoryKey;
    editorForm.draftSubject = item.draftSubject;
    editorForm.draftBody = body.text;
    parameters.value = schema;
    classificationKey.value = item.latestContentClassificationKey ?? 'c1';
    savedDraft.value = draftSnapshot();
  } catch {
    showWarning(t('notificationTemplates.invalidDraft'));
  }
}

function resetCreateForm(): void {
  workflowScene.value = undefined;
  selected.value = undefined;
  editorForm.templateKey = '';
  editorForm.localeTag = 'zh-CN';
  editorForm.defaultLocaleTag = 'zh-CN';
  editorForm.channelKey = 'inbox';
  editorForm.contentCategoryKey = 'transactional';
  editorForm.draftSubject = '';
  editorForm.draftBody = '';
  parameters.value = [];
  parameterName.value = '';
  parameterTypeKey.value = 'string';
  parameterRequired.value = false;
  classificationKey.value = 'c1';
  savedDraft.value = '';
  clearEditorValidation();
}

async function validateEditorForm(): Promise<boolean> {
  const form = editorFormRef.value;
  if (!form) {
    return false;
  }

  try {
    return await form.validate() && !!editorForm.draftSubject.trim() && !!editorForm.draftBody.trim()
      && (!!selected.value || /^[^\s/\\]{1,128}$/.test(editorForm.templateKey.trim()));
  } catch {
    return false;
  }
}

function clearEditorValidation(): void {
  editorFormRef.value?.clearValidate();
  validationProblem.value = undefined;
}

function fieldError(field: string): string | undefined {
  const errors = validationProblem.value?.errors?.[field];
  return Array.isArray(errors) && typeof errors[0] === 'string' ? errors[0] : undefined;
}

const validParameterName = /^[A-Za-z][A-Za-z0-9_]{0,31}$/;

function readParameters(json: string): NotificationTemplateParameterDefinition[] {
  const raw = JSON.parse(json);
  if (raw?.schemaVersion !== 1 || !Array.isArray(raw.parameters) || raw.parameters.length > 32) throw new Error();
  // 持久化时非字符串参数省略 maxLength，HTTP 请求模型则明确使用 null。
  const schema = readNotificationTemplateParameterSchema({
    schemaVersion: 1,
    parameters: raw.parameters.map((entry: unknown) => {
      if (!entry || typeof entry !== 'object') throw new Error();
      return { maxLength: null, ...entry };
    })
  });
  const names = new Set<string>();
  for (const param of schema.parameters) {
    if (!validParameterName.test(param.name) || names.has(param.name)
      || (param.typeKey === 'string'
        ? param.maxLength === null || param.maxLength < 1 || param.maxLength > 512
        : !['integer', 'boolean'].includes(param.typeKey) || param.maxLength !== null)) throw new Error();
    names.add(param.name);
  }
  return [...schema.parameters];
}

// 只替换预设生成的键和参数，保留正文、标题和语言。手工填写过的模板不能被预设覆盖。
function chooseWorkflowScene(value: unknown): void {
  if (!canChoosePreset.value) return;
  const scene = workflowTemplateScenes.find(key => key === value);
  if (!scene && value != null && value !== '') return;
  workflowScene.value = scene;
  editorForm.templateKey = scene ? workflowTemplateKey(scene, editorForm.channelKey) : '';
  parameters.value = scene ? workflowParameters(scene) : [];
  clearEditorValidation();
}

watch(() => editorForm.channelKey, channel => {
  if (workflowScene.value && !selected.value) editorForm.templateKey = workflowTemplateKey(workflowScene.value, channel);
}, { flush: 'sync' });

function changeLength(name: string, length: number | null | undefined): void {
  if (!editable.value || workflowScene.value || !length || !Number.isInteger(length) || length < 1 || length > 512) return;
  parameters.value = parameters.value.map(item =>
    item.name === name && item.typeKey === 'string' ? { ...item, maxLength: length } : item);
}

function addParameter(): void {
  const name = parameterName.value.trim();
  if (!editable.value || workflowScene.value) return;
  if (!validParameterName.test(name) || parameters.value.length >= 32 || parameters.value.some(item => item.name === name)) {
    showWarning(t('notificationTemplates.invalidParameter'));
    return;
  }
  parameters.value = [
    ...parameters.value,
    {
      name,
      typeKey: parameterTypeKey.value,
      required: parameterRequired.value,
      maxLength: parameterTypeKey.value === 'string' ? 128 : null
    }
  ];
  parameterName.value = '';
  parameterRequired.value = false;
}

function removeParameter(name: string): void {
  if (!editable.value || workflowScene.value) return;
  parameters.value = parameters.value.filter(item => item.name !== name);
}

function publishStateLabel(item: NotificationTemplateResponse): string {
  return item.latestPublishedVersionNumber == null
    ? t('notificationTemplates.draftState')
    : `${t('notificationTemplates.publishedState')} v${item.latestPublishedVersionNumber}`;
}

async function submit(action: 'create' | 'update' | 'publish'): Promise<void> {
  const current = selected.value;
  if (!showForm.value || (current && !items.value.includes(current)) || (action === 'create' ? !!current : !current)) return;
  if (action === 'publish' ? !canPublishDraft.value : !editable.value) return;
  const request = scope.begin('notifications.templates.' + action);
  if (!request) return;
  changing.value = true;
  validationProblem.value = undefined;
  try {
    let saved: NotificationTemplateResponse;
    if (action === 'publish') {
      if (!current || !['c0', 'c1', 's2'].includes(classificationKey.value)) return;
      saved = await publishNotificationTemplate(current.id, {
        version: current.version, contentClassificationKey: classificationKey.value
      }, request.signal);
    } else {
      const valid = await validateEditorForm();
      if (!request.current() || current !== selected.value) return;
      if (parameterName.value.trim() || !valid) {
        showWarning(t(parameterName.value.trim() ? 'notificationTemplates.pendingParameter' : 'notificationTemplates.invalidForm'));
        return;
      }
      const draft = {
        draftSubject: editorForm.draftSubject.trim(),
        draftBody: { text: editorForm.draftBody },
        parameterSchema: { schemaVersion: 1, parameters: parameters.value }
      };
      saved = current
        ? await updateNotificationTemplate(current.id, { ...draft, version: current.version }, request.signal)
        : await createNotificationTemplate({
            ...draft, templateKey: editorForm.templateKey.trim(), localeTag: editorForm.localeTag,
            defaultLocaleTag: editorForm.defaultLocaleTag, channelKey: editorForm.channelKey,
            contentCategoryKey: editorForm.contentCategoryKey
          }, request.signal);
    }
    if (!request.current()) return;
    showSuccess(t(action === 'create' ? 'notificationTemplates.createSuccess'
      : action === 'update' ? 'notificationTemplates.saveSuccess' : 'notificationTemplates.publishSuccess'));
    await load(current ? page.value : 1, saved);
  } catch (error) {
    if (!request.current()) return;
    if (isFullNetProblemDetails(error)) {
      validationProblem.value = error;
      if (current && [404, 409].includes(error.status)) staleIds.add(current.id);
    }
    showProblem(error, t('notificationTemplates.operationFailed'));
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
}
</script>

<template>
  <section class="notification-templates-view art-page-stack art-full-height" :aria-busy="loading">
    <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t('notificationTemplates.title') }}</h1>
    <p class="art-sr-heading">{{ t('notificationTemplates.description') }}</p>

    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
      <code v-if="problem.traceId" translate="no">{{ problem.traceId }}</code>
    </div>

    <div
      v-if="canRead"
      class="notification-templates-layout art-split-layout"
      :class="{ 'is-list-only': !showForm }"
    >
      <ElCard class="notification-templates-list art-table-card" shadow="never">
        <template #header>
          <div class="notification-templates-list__header">
            <h2>{{ t('notificationTemplates.listTitle') }}</h2>
            <ElButton size="small" :loading="loading" :disabled="busy" data-testid="notification-templates-refresh" @click="load()">
              {{ t('notificationPreferences.refresh') }}
            </ElButton>
            <PermissionGate code="notifications.templates.create">
              <ElButton plain size="small" :disabled="busy || !!problem" data-testid="notification-templates-reset" @click="resetCreateForm">
                {{ t('notificationTemplates.createTitle') }}
              </ElButton>
            </PermissionGate>
          </div>
        </template>

        <div ref="tableMainRef" class="art-crud-table-main">
        <ElTable
          v-loading="loading"
          :data="items"
          :height="tableHeight"
          class="notification-templates-table"
          highlight-current-row
          row-key="id"
          :current-row-key="selected?.id"
          empty-text=""
          @row-click="selectItem"
        >
          <ElTableColumn :label="t('notificationTemplates.fieldKey')" min-width="200" show-overflow-tooltip>
            <template #default="{ row }">
              <button
                type="button"
                :disabled="busy || !(canUpdate || canPublish)"
                class="notification-templates-table__key"
                data-testid="notification-templates-load"
                translate="no"
                @click.stop="selectItem(row as NotificationTemplateResponse)"
              >
                {{ row.templateKey }}
              </button>
            </template>
          </ElTableColumn>

          <ElTableColumn :label="t('notificationTemplates.fieldLocale')" width="96" align="center">
            <template #default="{ row }">
              <ElTag size="small" data-testid="notification-templates-locale-tag">{{ row.localeTag }}</ElTag>
            </template>
          </ElTableColumn>

          <ElTableColumn :label="t('notificationTemplates.fieldChannel')" width="88" prop="channelKey" />

          <ElTableColumn :label="t('notificationTemplates.fieldCategory')" width="120" align="center">
            <template #default="{ row }">
              <ElTag size="small" type="info">{{ row.contentCategoryKey }}</ElTag>
            </template>
          </ElTableColumn>

          <ElTableColumn :label="t('users.status')" min-width="120">
            <template #default="{ row }">
              <ElTag
                size="small"
                data-testid="notification-templates-state"
                :type="row.latestPublishedVersionNumber == null ? 'info' : 'success'"
              >
                {{ publishStateLabel(row as NotificationTemplateResponse) }}
              </ElTag>
            </template>
          </ElTableColumn>

          <template #empty>
            <p v-if="!loading && !problem" class="art-empty-state">{{ t('notificationTemplates.emptyList') }}</p>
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

      <ElCard v-if="showForm" class="notification-templates-editor art-form-card" shadow="never" :aria-busy="changing">
        <template #header>
          <h2>{{ selected ? t('notificationTemplates.editTitle') : t('notificationTemplates.createTitle') }}</h2>
        </template>

        <ElForm
          ref="editorFormRef"
          :model="editorForm"
          :rules="editorRules"
          :disabled="busy || stale"
          label-position="top"
          class="notification-templates-editor__grid"
          @submit.prevent
        >
          <ElFormItem v-if="!selected && canCreate" class="notification-templates-editor__full"
            :label="t('notificationTemplates.workflowPreset')">
            <ElSelect :model-value="workflowScene" filterable clearable :disabled="!canChoosePreset"
              data-testid="notification-templates-workflow" :placeholder="t('notificationTemplates.manualPreset')"
              @update:model-value="chooseWorkflowScene">
              <ElOption v-for="scene in workflowTemplateScenes" :key="scene" :value="scene"
                :label="t(`notificationTemplates.${scene}`) + ' · ' + scene" />
            </ElSelect>
            <small v-if="!workflowScene">{{ t('notificationTemplates.presetHelp') }}</small>
            <small v-else-if="editorForm.channelKey === 'inbox'" data-testid="notification-templates-inbox-hint">
              {{ t('notificationTemplates.presetInboxHelp') }}
            </small>
            <small v-else>{{ t('notificationTemplates.presetApplied') }}</small>
          </ElFormItem>
          <ElFormItem
            v-if="selected"
            :label="t('notificationTemplates.fieldKey')"
          >
            <ElInput v-model="editorForm.templateKey" data-testid="notification-templates-key" disabled maxlength="128" />
          </ElFormItem>
          <ElFormItem
            v-else
            prop="templateKey"
            :label="t('notificationTemplates.fieldKey')"
            :error="fieldError('templateKey')"
            required
          >
            <ElInput v-model="editorForm.templateKey" data-testid="notification-templates-key" :disabled="!!workflowScene" maxlength="128" />
          </ElFormItem>
          <ElFormItem :label="t('notificationTemplates.fieldLocale')" :required="!selected">
            <ElSelect v-model="editorForm.localeTag" data-testid="notification-templates-locale" :disabled="busy || !!selected">
              <ElOption v-for="option in localeOptions" :key="option" :label="option" :value="option" />
            </ElSelect>
          </ElFormItem>
          <ElFormItem v-if="selected" :label="t('notificationTemplates.fieldChannel')">
            <ElSelect v-model="editorForm.channelKey" data-testid="notification-templates-channel" disabled>
              <ElOption v-for="option in channelOptions" :key="option" :label="option" :value="option" />
            </ElSelect>
          </ElFormItem>
          <ElFormItem v-else :label="t('notificationTemplates.fieldDefaultLocale')" required>
            <ElSelect v-model="editorForm.defaultLocaleTag" data-testid="notification-templates-default-locale">
              <ElOption v-for="option in localeOptions" :key="option" :label="option" :value="option" />
            </ElSelect>
          </ElFormItem>
          <ElFormItem v-if="!selected" :label="t('notificationTemplates.fieldChannel')" :error="fieldError('channelKey')" required>
            <ElSelect v-model="editorForm.channelKey" data-testid="notification-templates-channel">
              <ElOption v-for="option in channelOptions" :key="option" :label="option" :value="option" />
            </ElSelect>
          </ElFormItem>
          <ElFormItem :label="t('notificationTemplates.fieldCategory')" :error="fieldError('contentCategoryKey')" :required="!selected">
            <ElSelect v-model="editorForm.contentCategoryKey" :disabled="busy || !!selected || !!workflowScene" data-testid="notification-templates-category">
              <ElOption :label="t('notificationTemplates.categoryMandatory')" value="mandatory" />
              <ElOption :label="t('notificationTemplates.categoryTransactional')" value="transactional" />
              <ElOption :label="t('notificationTemplates.categoryInformational')" value="informational" />
              <ElOption :label="t('notificationTemplates.categoryMarketing')" value="marketing" />
            </ElSelect>
          </ElFormItem>
          <ElFormItem v-if="selected && canPublish" :label="t('notificationTemplates.fieldClassification')" :error="fieldError('contentClassificationKey')" required>
            <ElSelect v-model="classificationKey" data-testid="notification-templates-classification">
              <ElOption label="c0" value="c0" />
              <ElOption label="c1" value="c1" />
              <ElOption label="s2" value="s2" />
            </ElSelect>
          </ElFormItem>
          <ElFormItem
            class="notification-templates-editor__full"
            prop="draftSubject"
            :label="t('notificationTemplates.fieldSubject')"
            :error="fieldError('draftSubject')"
            :required="selected ? canUpdate : canCreate"
          >
            <ElInput v-model="editorForm.draftSubject" :disabled="!editable" data-testid="notification-templates-subject" maxlength="200" />
          </ElFormItem>
          <ElFormItem
            class="notification-templates-editor__full"
            prop="draftBody"
            :label="t('notificationTemplates.fieldBody')"
            :error="fieldError('draftBody.text')"
            :required="selected ? canUpdate : canCreate"
          >
            <ElInput v-model="editorForm.draftBody" :disabled="!editable" maxlength="4000" type="textarea" :rows="4" data-testid="notification-templates-body" />
          </ElFormItem>

          <ElFormItem
            class="notification-templates-editor__full notification-templates-params"
            :label="t(workflowScene ? 'notificationTemplates.presetParameters' : 'notificationTemplates.addParameter')"
            :error="fieldError('parameterSchema.parameters') ?? fieldError('parameterSchema')"
          >
            <div v-if="!workflowScene && (selected ? canUpdate : canCreate)" class="notification-templates-params__row">
              <ElInput
                v-model="parameterName"
                data-testid="notification-templates-parameter-name"
                maxlength="32"
                :placeholder="t('notificationTemplates.fieldParameterName')"
              />
              <ElSelect v-model="parameterTypeKey" :aria-label="t('notificationTemplates.parameterType')" data-testid="notification-templates-parameter-type">
                <ElOption label="string" value="string" />
                <ElOption label="integer" value="integer" />
                <ElOption label="boolean" value="boolean" />
              </ElSelect>
              <ElCheckbox v-model="parameterRequired" data-testid="notification-templates-parameter-required">
                {{ t('notificationTemplates.requiredParameter') }}
              </ElCheckbox>
              <ElButton data-testid="notification-templates-parameter-add" @click="addParameter">
                {{ t('notificationTemplates.addParameter') }}
              </ElButton>
            </div>
            <ul v-if="parameters.length" class="notification-templates-param-list">
              <li v-for="item in parameters" :key="item.name">
                <span translate="no">{{ item.name }}</span>
                <ElTag size="small">{{ item.typeKey }}</ElTag>
                <ElTag v-if="item.required" type="warning" size="small">{{ t('notificationTemplates.requiredParameter') }}</ElTag>
                <template v-if="item.typeKey === 'string' && item.maxLength != null">
                  <label v-if="editable && !workflowScene" class="notification-templates-length">
                    {{ t('notificationTemplates.maxLength') }}
                    <ElInputNumber :model-value="item.maxLength" :min="1" :max="512" :precision="0"
                      :value-on-clear="item.maxLength" size="small" controls-position="right"
                      :aria-label="t('notificationTemplates.maxLength') + ' ' + item.name"
                      :data-testid="'notification-templates-length-' + item.name"
                      @update:model-value="changeLength(item.name, $event)" />
                  </label>
                  <span v-else>{{ t('notificationTemplates.maxLength') }} {{ item.maxLength }}</span>
                </template>
                <ElButton v-if="editable && !workflowScene" link data-testid="notification-templates-parameter-remove" @click="removeParameter(item.name)">
                  {{ t('notificationTemplates.removeParameter') }}
                </ElButton>
              </li>
            </ul>
          </ElFormItem>

          <div
            v-if="selected && (selected.publishedLocaleTags.length || selected.missingLocaleTags.length)"
            class="notification-templates-editor__full notification-templates-locale-hints"
            data-testid="notification-templates-locale-hints"
          >
            <p v-if="selected.publishedLocaleTags.length">
              <strong>{{ t('notificationTemplates.publishedLocales') }}:</strong>
              <ElTag
                v-for="tag in selected.publishedLocaleTags"
                :key="tag"
                data-testid="notification-templates-published-locale"
                type="success"
                size="small"
              >
                {{ tag }}
              </ElTag>
            </p>
            <p v-if="selected.missingLocaleTags.length">
              <strong>{{ t('notificationTemplates.missingLocales') }}:</strong>
              <ElTag
                v-for="tag in selected.missingLocaleTags"
                :key="tag"
                data-testid="notification-templates-missing-locale"
                type="warning"
                size="small"
              >
                {{ tag }}
              </ElTag>
              <span class="art-muted">{{ t('notificationTemplates.missingLocalesHint') }}</span>
            </p>
          </div>

          <p v-if="stale" role="alert" class="notification-templates-editor__full">{{ t('notificationTemplates.stale') }}</p>
          <p v-else-if="dirty && canPublish" class="notification-templates-editor__full">{{ t('notificationTemplates.dirty') }}</p>
          <div class="notification-templates-editor__full art-form-actions">
            <PermissionGate code="notifications.templates.create">
              <ElButton
                v-if="!selected"
                data-testid="notification-templates-create"
                type="primary"
                :disabled="!editable"
                @click="submit('create')"
              >
                {{ t('notificationTemplates.create') }}
              </ElButton>
            </PermissionGate>
            <PermissionGate code="notifications.templates.update">
              <ElButton v-if="selected" data-testid="notification-templates-save" type="primary" :disabled="!editable" @click="submit('update')">
                {{ t('notificationTemplates.save') }}
              </ElButton>
            </PermissionGate>
            <PermissionGate code="notifications.templates.publish">
              <ElButton v-if="selected" data-testid="notification-templates-publish" :disabled="!canPublishDraft" @click="submit('publish')">
                {{ t('notificationTemplates.publish') }}
              </ElButton>
            </PermissionGate>
          </div>
        </ElForm>
      </ElCard>
    </div>
  </section>
</template>

<style scoped>
.notification-templates-view {
  min-height: 0;
}

.notification-templates-layout {
  display: flex;
  flex: 1;
  gap: 12px;
  min-height: 0;
}

.notification-templates-layout.is-list-only .notification-templates-list {
  flex: 1;
}

.notification-templates-list {
  flex: 1 1 0;
  display: flex;
  flex-direction: column;
  min-width: 0;
  min-height: 0;
}

.notification-templates-list :deep(.el-card__body) {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-height: 0;
  padding-top: 0;
}

.notification-templates-list__header {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  justify-content: space-between;
  gap: 12px;
}

.notification-templates-list__header h2 {
  margin: 0;
  font-size: 16px;
  font-weight: 600;
}

.notification-templates-table {
  flex: 1;
  min-height: 200px;
}

.notification-templates-table :deep(.el-table__row) {
  cursor: pointer;
}

.notification-templates-table__key {
  padding: 0;
  border: none;
  background: none;
  color: var(--el-color-primary);
  font: inherit;
  text-align: left;
  cursor: pointer;
}

.notification-templates-list__pagination {
  display: flex;
  justify-content: flex-end;
  padding-top: 12px;
}

.notification-templates-editor {
  overflow: auto;
  flex: 1 1 0;
  min-width: 0;
  min-height: 0;
}

.notification-templates-editor :deep(.el-card__header) {
  padding: 12px 16px;
}

.notification-templates-editor :deep(.el-card__body) {
  padding: 12px 16px 16px;
}

.notification-templates-list :deep(.el-card__header) {
  padding: 12px 16px;
}

.notification-templates-editor__grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 10px 12px;
  align-items: start;
}

.notification-templates-editor__grid :deep(.el-form-item) {
  margin-bottom: 0;
}

.notification-templates-editor__grid :deep(.el-form-item__label) {
  padding-bottom: 4px;
  line-height: 1.3;
}

.notification-templates-editor__full {
  grid-column: 1 / -1;
}

.notification-templates-params :deep(.el-form-item__content) {
  width: 100%;
}

.notification-templates-params__row {
  display: flex;
  flex-direction: row;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  width: 100%;
}

.notification-templates-params__row :deep(.el-input) {
  flex: 1 1 140px;
  min-width: 0;
}

.notification-templates-params__row :deep(.el-select) {
  width: 132px;
  flex-shrink: 0;
}

.notification-templates-params__row .el-button {
  flex-shrink: 0;
}

.notification-templates-length {
  display: inline-flex;
  align-items: center;
  gap: 6px;
}

.notification-templates-param-list {
  margin: 12px 0 0;
  padding: 0;
  list-style: none;
}

.notification-templates-param-list li {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  padding: 4px 0;
  border-bottom: 1px solid var(--el-border-color-lighter);
}

.notification-templates-locale-hints {
  font-size: 12px;
}

.notification-templates-locale-hints p {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  align-items: center;
  margin: 0 0 4px;
}

.notification-templates-editor__grid .art-form-actions {
  margin-top: 4px;
  gap: 8px;
}

.notification-templates-editor__grid :deep(.el-form-item__error) {
  position: static;
  line-height: 1.4;
  width: 100%;
}

@media (max-width: 768px) {
  .notification-templates-layout { flex-direction: column; overflow-y: auto; }
  .notification-templates-list { width: 100%; flex: none; height: 360px; }
  .notification-templates-layout:not(.is-list-only) .notification-templates-editor { flex: none; overflow: visible; }
  .notification-templates-editor__grid { grid-template-columns: 1fr; }
  .notification-templates-editor__grid .art-form-actions { flex-wrap: wrap; }
}
</style>
