<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue';
import { ElButton, ElOption, ElSelect, ElSwitch } from 'element-plus';
import type { WorkflowFormField } from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import { getSubprocessAsset, listSubprocessDefinitions, listSubprocessVersions } from '../api/workflow-subprocesses';
import { useAdminI18n } from '../i18n/adminI18n';
import { subprocessTables, subprocessColumnMappings } from './workflow-subprocess-columns';
import { supportsMultiSource, supportsMultiTarget, type WorkflowSubprocessColumns, readWorkflowMultiInstance, readWorkflowSubprocess, readWorkflowSubprocessStarter, type WorkflowSubprocessTimeoutPolicy, type WorkflowSubprocessConfiguration } from './workflow-subprocess';
import WorkflowMultiInstanceEditor from './WorkflowMultiInstanceEditor.vue';
import WorkflowSubprocessStarterEditor from './WorkflowSubprocessStarterEditor.vue';
import WorkflowSubprocessTimeoutEditor from './WorkflowSubprocessTimeoutEditor.vue';
const props = defineProps<{ modelValue?: unknown; parentDefinitionId?: string; fields: readonly WorkflowFormField[]; targets?: readonly { key: string; label: string }[]; disabled: boolean }>();
const emit = defineEmits<{ save: [value: WorkflowSubprocessConfiguration]; cancel: [] }>();
const { t } = useAdminI18n(); const session = useSessionStore();
const definitions = ref<Awaited<ReturnType<typeof listSubprocessDefinitions>>>([]);
const versions = ref<Awaited<ReturnType<typeof listSubprocessVersions>>>([]);
const manualStart = ref(false);
const definitionId = ref(''); const versionId = ref(''); const asset = ref<Awaited<ReturnType<typeof getSubprocessAsset>>>();
const isParent = (id: string) => !!id && id.toLowerCase() === props.parentDefinitionId?.toLowerCase();
const referenceIssue = computed(() => isParent(definitionId.value) ? 'cycle' : asset.value?.referenceIssue);
const referenceMessages = {
  cycle: 'workflowDesigner.subprocess.cycle',
  limit: 'workflowDesigner.subprocess.referenceLimit',
  rootOnly: 'workflowDesigner.subprocess.rootOnly'
} as const;
const needsConfirmation = computed(() => asset.value?.requiresManualStart && !manualStart.value);
const inputs = ref<Record<string, string>>({}); const outputs = ref<Record<string, string>>({});
const multi = ref<unknown>();
const starter = ref<unknown>();
const timeout = ref<WorkflowSubprocessTimeoutPolicy | null>();
const loading = ref(false); const failed = ref(false); let generation = 0; let controller: AbortController | undefined;
const supported = (field: WorkflowFormField) => ['text', 'textarea', 'integer', 'decimal', 'money', 'date', 'time', 'datetime', 'radio', 'select', 'checkbox', 'switch', 'attachment', 'subtable'].includes(field.fieldTypeKey);
const childFields = computed(() => asset.value?.fields.filter(supported) ?? []);
const resultField = ref('');
const parentFields = computed(() => props.fields.filter(supported));
const inputColumns = ref<WorkflowSubprocessColumns>({});
const outputColumns = ref<WorkflowSubprocessColumns>({});
const inputTables = computed(() => subprocessTables(childFields.value, parentFields.value, inputs.value, inputColumns.value));
const outputTables = computed(() => subprocessTables(parentFields.value, childFields.value, outputs.value, outputColumns.value));
function editColumn(input: boolean, table: ReturnType<typeof subprocessTables>[number], key: string, value: unknown): void {
  const mapping = { ...table.selected };
  if (typeof value === 'string' && value) mapping[key] = value;
  else delete mapping[key];
  (input ? inputColumns : outputColumns).value[table.key] = mapping;
}
function sameField(left: WorkflowFormField, right: WorkflowFormField): boolean {
  return left.fieldTypeKey === right.fieldTypeKey;
}
const compatible = (target: WorkflowFormField) => parentFields.value.filter(field => sameField(field, target));
function reset(): void { controller?.abort(); generation++; definitions.value = []; versions.value = []; asset.value = undefined; definitionId.value = ''; versionId.value = ''; manualStart.value = false; inputs.value = {}; outputs.value = {}; inputColumns.value = {}; outputColumns.value = {}; multi.value = undefined; starter.value = undefined; timeout.value = undefined; resultField.value = ''; }
async function load(mode: 'initial' | 'definition' | 'version' = 'initial'): Promise<void> {
  controller?.abort(); controller = new AbortController(); const signal = controller.signal; const expected = ++generation;
  loading.value = true; failed.value = false; asset.value = undefined;
  try {
    if (mode === 'initial') {
      const foundDefinitions = await listSubprocessDefinitions(signal); if (expected !== generation) return;
      definitions.value = foundDefinitions;
      if (versionId.value) {
        const fixed = await getSubprocessAsset(versionId.value, signal, props.parentDefinitionId); if (expected !== generation) return;
        definitionId.value = fixed.definitionId; asset.value = fixed;
      }
    }
    if (isParent(definitionId.value)) return;
    if (definitionId.value && mode !== 'version') {
      const found = await listSubprocessVersions(definitionId.value, signal); if (expected !== generation) return; versions.value = found;
    }
    if (versionId.value && !asset.value) {
      const found = await getSubprocessAsset(versionId.value, signal, props.parentDefinitionId); if (expected !== generation) return;
      if (found.definitionId !== definitionId.value) throw new Error('client.invalid_workflow_subprocess_asset'); asset.value = found;
    }
  } catch { if (expected === generation) { failed.value = true; asset.value = undefined; } }
  finally { if (expected === generation) loading.value = false; }
}
function initialize(): void {
  reset();
  if (props.modelValue && typeof props.modelValue === 'object' && 'subprocessPolicy' in props.modelValue) {
    try { const config = readWorkflowSubprocess(props.modelValue); versionId.value = config.subprocessPolicy.definitionVersionId;
      manualStart.value = config.subprocessPolicy.manualStart === true;
      inputColumns.value = config.subprocessPolicy.inputColumns ?? {};
      outputColumns.value = config.subprocessPolicy.outputColumns ?? {};
      inputs.value = { ...config.subprocessPolicy.inputFields }; outputs.value = { ...config.subprocessPolicy.outputFields }; multi.value = config.multiInstancePolicy; starter.value = config.starterPolicy; timeout.value = config.childTimeoutPolicy; resultField.value = config.resultCallbackFieldKey ?? ''; }
    catch { failed.value = true; return; }
  }
  void load();
}
watch(() => [props.modelValue, props.parentDefinitionId, session.currentUser, session.switching] as const, () => { if (session.switching) { reset(); loading.value = true; } else initialize(); }, { immediate: true });
onBeforeUnmount(reset);
function chooseDefinition(value: unknown): void { definitionId.value = String(value); versionId.value = ''; versions.value = []; manualStart.value = false; inputs.value = {}; outputs.value = {}; inputColumns.value = {}; outputColumns.value = {}; multi.value = undefined; starter.value = undefined; timeout.value = undefined; resultField.value = ''; void load('definition'); }
function chooseVersion(value: unknown): void { versionId.value = String(value); manualStart.value = false; inputs.value = {}; outputs.value = {}; inputColumns.value = {}; outputColumns.value = {}; multi.value = undefined; starter.value = undefined; timeout.value = undefined; resultField.value = ''; void load('version'); }
const multiPolicy = computed(() => { try { return multi.value === undefined ? undefined : readWorkflowMultiInstance(multi.value); } catch { return undefined; } });
const itemFieldKey = computed(() => { try { return multi.value === undefined ? undefined : readWorkflowMultiInstance(multi.value).source.itemFieldKey; } catch { return undefined; } });
const configuration = computed(() => {
  if (!asset.value || referenceIssue.value || needsConfirmation.value || loading.value || failed.value || session.switching || !definitions.value.some(item => item.id === definitionId.value) ||
      !versions.value.some(item => item.id === versionId.value) || asset.value.fields.some(field => field.required && !supported(field))) return undefined;
  const grants: Record<string, string> = {}; const inputFields: Record<string, string> = {}; const outputFields: Record<string, string> = {};
  if (multi.value === null || starter.value === null || timeout.value === null) return undefined;
  let multiPolicy;
  try { multiPolicy = multi.value === undefined ? undefined : readWorkflowMultiInstance(multi.value); } catch { return undefined; }
  if (multiPolicy?.source.fieldKey) {
    const source = parentFields.value.find(field => field.fieldKey === multiPolicy.source.fieldKey);
    if (!source || !supportsMultiSource(source, multiPolicy.source.kindKey, multiPolicy.source.itemTypeKey)) return undefined;
    grants[source.fieldKey] = 'readOnly';
  }
  if (multiPolicy?.source.itemFieldKey) {
    const source = multiPolicy.source;
    const mapped = parentFields.value.find(field => field.fieldKey === (source.itemSourceFieldKey ?? source.fieldKey));
    if (source.itemSourceFieldKey) {
      if (!mapped || !['checkbox', 'attachment'].includes(mapped.fieldTypeKey)) return undefined;
      grants[source.itemSourceFieldKey] = 'readOnly';
    }
    if (!childFields.value.some(field => field.fieldKey === source.itemFieldKey && supportsMultiTarget(field, mapped))) return undefined;
  }
  for (const field of childFields.value) {
    if (field.fieldKey === multiPolicy?.source.itemFieldKey) continue;
    const source = inputs.value[field.fieldKey]; if (!source) { if (field.required) return undefined; continue; }
    if (!compatible(field).some(parent => parent.fieldKey === source)) return undefined;
    inputFields[field.fieldKey] = source; grants[source] = 'readOnly';
  }
  for (const [parentKey, childKey] of Object.entries(outputs.value)) {
    if (!childKey) continue;
    const parent = parentFields.value.find(field => field.fieldKey === parentKey); const child = childFields.value.find(field => field.fieldKey === childKey);
    if (!parent || !child || !sameField(parent, child) || parent.required && !child.required) return undefined;
    outputFields[parentKey] = childKey; grants[parentKey] = parent.required ? 'required' : 'editable';
  }
  let starterPolicy;
  try { starterPolicy = starter.value === undefined ? undefined : readWorkflowSubprocessStarter(starter.value, multiPolicy); } catch { return undefined; }
  if (starterPolicy?.source.fieldKey) grants[starterPolicy.source.fieldKey] ??= 'readOnly';
  if (starterPolicy?.resultFieldKey) {
    const field = parentFields.value.find(field => field.fieldKey === starterPolicy.resultFieldKey);
    if (!field || field.fieldTypeKey !== (multiPolicy ? 'checkbox' : 'text')) return undefined;
    grants[field.fieldKey] = field.required ? 'required' : 'editable';
  }
  const toChild = subprocessColumnMappings(inputTables.value, inputColumns.value);
  const toParent = subprocessColumnMappings(outputTables.value, outputColumns.value);
  if (toChild === null || toParent === null) return undefined;
  if (resultField.value) {
    const field = parentFields.value.find(field => field.fieldKey === resultField.value);
    if (!field || field.fieldTypeKey !== 'switch' || outputFields[field.fieldKey] || starterPolicy?.resultFieldKey === field.fieldKey) return undefined;
    grants[field.fieldKey] = field.required ? 'required' : 'editable';
  }
  try { return readWorkflowSubprocess({ ...(resultField.value ? { resultCallbackFieldKey: resultField.value } : {}), subprocessPolicy: { definitionVersionId: versionId.value, ...(manualStart.value ? { manualStart: true } : {}), inputFields, outputFields,
      ...(toChild ? { inputColumns: toChild } : {}), ...(toParent ? { outputColumns: toParent } : {}) }, fieldPolicies: grants,
    ...(multiPolicy ? { multiInstancePolicy: multiPolicy } : {}), ...(starterPolicy ? { starterPolicy } : {}), ...(timeout.value ? { childTimeoutPolicy: timeout.value } : {}) }); }
  catch { return undefined; }
});
</script>
<template>
  <section class="subprocess-editor">
    <p>{{ t('workflowDesigner.subprocess.help') }}</p>
    <label>{{ t('workflowDesigner.subprocess.definition') }}
      <ElSelect :model-value="definitionId" :disabled="disabled || loading" :aria-label="t('workflowDesigner.subprocess.definition')" @update:model-value="chooseDefinition">
        <ElOption v-for="item in definitions" :key="item.id" :value="item.id" :disabled="isParent(item.id)"
          :label="isParent(item.id) ? t('workflowDesigner.subprocess.currentDefinition', { name: item.definitionKey }) : item.definitionKey" />
      </ElSelect>
    </label>
    <label>{{ t('workflowDesigner.subprocess.version') }}
      <ElSelect :model-value="versionId" :disabled="disabled || loading || !definitionId || isParent(definitionId)" :aria-label="t('workflowDesigner.subprocess.version')" @update:model-value="chooseVersion">
        <ElOption v-for="item in versions" :key="item.id" :value="item.id" :label="`v${item.versionNumber}`" />
      </ElSelect>
    </label>
    <p v-if="failed" role="alert">{{ t('workflowDesigner.subprocess.loadFailed') }} <ElButton @click="load()">{{ t('workflowDesigner.subprocess.refresh') }}</ElButton></p>
    <p v-if="referenceIssue" role="alert" data-testid="subprocess-reference-issue">{{ t(referenceMessages[referenceIssue]) }}</p>
    <template v-else-if="asset">
      <ElSwitch data-testid="workflow-subprocess-auto-start" :model-value="!manualStart" :disabled="disabled || loading"
        :active-text="t('workflowDesigner.subprocess.autoStart')" :aria-label="t('workflowDesigner.subprocess.autoStart')"
        @update:model-value="manualStart = !$event" />
      <p v-if="needsConfirmation" role="alert" data-testid="subprocess-confirmation-required">{{ t('workflowDesigner.subprocess.confirmationRequired') }}</p>
      <p v-else>{{ t('workflowDesigner.subprocess.autoStartHelp') }}</p>
      <h3>{{ t('workflowDesigner.subprocess.inputs') }}</h3>
      <label v-for="field in childFields.filter(field => field.fieldKey !== itemFieldKey)" :key="field.fieldKey">{{ field.fieldKey }}{{ field.required ? ' *' : '' }}
        <ElSelect v-model="inputs[field.fieldKey]" @update:model-value="delete inputColumns[field.fieldKey]" :disabled="disabled || loading" :clearable="!field.required" :aria-label="`${t('workflowDesigner.subprocess.inputs')} ${field.fieldKey}`">
          <ElOption v-for="parent in compatible(field)" :key="parent.fieldKey" :value="parent.fieldKey" :label="parent.fieldKey" />
        </ElSelect>
      </label>
      <fieldset v-for="table in inputTables" :key="'input-' + table.key">
        <legend>{{ t('workflowDesigner.subprocess.columns', { source: table.source, target: table.key }) }}</legend>
        <label v-for="row in table.rows" :key="row.key">{{ row.key }}{{ row.required ? ' *' : '' }}
          <ElSelect :model-value="row.selected" :disabled="disabled || loading" :clearable="!row.required"
            :data-testid="'subprocess-input-column-' + table.key + '-' + row.key" :aria-label="table.key + '.' + row.key"
            @update:model-value="editColumn(true, table, row.key, $event)">
            <ElOption v-for="option in row.options" :key="option.key" :value="option.key" :label="option.key" />
          </ElSelect>
        </label>
      </fieldset>
      <WorkflowMultiInstanceEditor v-model="multi" :fields="parentFields" :child-fields="childFields" :output-keys="Object.keys(outputs).filter(key => outputs[key])" :disabled="disabled || loading" />
      <WorkflowSubprocessTimeoutEditor v-model="timeout" :targets="targets ?? []" :disabled="disabled || loading" />
      <WorkflowSubprocessStarterEditor v-model="starter" :fields="parentFields" :output-keys="Object.keys(outputs).filter(key => outputs[key])" :multi="multiPolicy" :multiple="multi !== undefined" :disabled="disabled || loading" />
      <label>{{ t('workflowDesigner.subprocess.result') }}
        <ElSelect v-model="resultField" data-testid="subprocess-result" clearable :disabled="disabled || loading" :aria-label="t('workflowDesigner.subprocess.result')">
          <ElOption v-for="field in parentFields.filter(item => item.fieldTypeKey === 'switch' && !outputs[item.fieldKey])" :key="field.fieldKey" :value="field.fieldKey" :label="field.fieldKey" />
        </ElSelect>
      </label>
      <p>{{ t('workflowDesigner.subprocess.resultHelp') }}</p>
      <h3>{{ t('workflowDesigner.subprocess.outputs') }}</h3>
      <label v-for="field in parentFields" :key="field.fieldKey">{{ field.fieldKey }}
        <ElSelect v-model="outputs[field.fieldKey]" @update:model-value="delete outputColumns[field.fieldKey]" :data-testid="`subprocess-output-${field.fieldKey}`" :disabled="disabled || loading || field.fieldKey === resultField" clearable :aria-label="`${t('workflowDesigner.subprocess.outputs')} ${field.fieldKey}`">
          <ElOption v-for="child in childFields.filter(item => sameField(item, field) && (!field.required || item.required))" :key="child.fieldKey" :value="child.fieldKey" :label="child.fieldKey" />
        </ElSelect>
      </label>
      <fieldset v-for="table in outputTables" :key="'output-' + table.key">
        <legend>{{ t('workflowDesigner.subprocess.columns', { source: table.source, target: table.key }) }}</legend>
        <label v-for="row in table.rows" :key="row.key">{{ row.key }}{{ row.required ? ' *' : '' }}
          <ElSelect :model-value="row.selected" :disabled="disabled || loading" :clearable="!row.required"
            :data-testid="'subprocess-output-column-' + table.key + '-' + row.key" :aria-label="table.key + '.' + row.key"
            @update:model-value="editColumn(false, table, row.key, $event)">
            <ElOption v-for="option in row.options" :key="option.key" :value="option.key" :label="option.key" />
          </ElSelect>
        </label>
      </fieldset>
    </template>
    <p v-if="!configuration && !loading && !failed && !referenceIssue && !needsConfirmation" role="status">{{ t('workflowDesigner.subprocess.invalid') }}</p>
    <div class="actions"><ElButton @click="emit('cancel')">{{ t('common.cancel') }}</ElButton>
      <ElButton type="primary" data-testid="subprocess-save" :disabled="disabled || !configuration" @click="configuration && emit('save', configuration)">{{ t('workflowDesigner.businessCommand.save') }}</ElButton></div>
  </section>
</template>
<style scoped>
.subprocess-editor { display: grid; gap: 16px; padding: 0 20px 20px; }
.subprocess-editor p { margin: 0; line-height: 1.6; }
.subprocess-editor label { display: grid; grid-template-columns: minmax(100px, 1fr) minmax(160px, 2fr); gap: 12px; align-items: center; }
.subprocess-editor fieldset { display: grid; min-width: 0; gap: 10px; border: 1px solid var(--el-border-color); }
.subprocess-editor h3 { margin: 8px 0 0; font-size: 1rem; }
.actions { display: flex; justify-content: flex-end; gap: 12px; }
@media (max-width: 480px) { .subprocess-editor label { grid-template-columns: 1fr; } }
</style>
