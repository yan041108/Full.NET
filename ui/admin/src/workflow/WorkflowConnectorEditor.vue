<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue';
import { ElButton, ElCheckbox, ElInput, ElInputNumber, ElOption, ElSelect, ElSwitch } from 'element-plus';
import type { WorkflowFormField } from '@fullnet/client-contracts';
import { listWorkflowConnectors, type WorkflowConnectorCatalogItem } from '../api/workflow-connectors';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { allowsListenerField } from './workflow-activity-listeners';
import { connectorRouteTargets } from './workflow-designer-graph';
import type { WorkflowVue3Node } from './workflow-vue3-adapter';
import { isConnectorHeader, readWorkflowConnector, type ConnectorLiteral, type WorkflowConnectorConfiguration } from './workflow-connector';
const props = defineProps<{ modelValue?: unknown; fields: readonly WorkflowFormField[]; disabled: boolean; ownerAccess?: Readonly<Record<string, string>>; decisionOnly?: boolean; asynchronous?: boolean; routeStart?: WorkflowVue3Node | null; endKey?: string }>();
const emit = defineEmits<{ save: [value: WorkflowConnectorConfiguration]; cancel: [] }>();
const { t } = useAdminI18n();
const session = useSessionStore();
const entries = ref<WorkflowConnectorCatalogItem[]>([]); const selected = ref(''); const inputs = ref<Record<string, string>>({}); const outputs = ref<Record<string, string>>({});
const constants = ref<Record<string, ConnectorLiteral>>({});
const scalarTypes = ['text', 'textarea', 'integer', 'switch', 'decimal', 'money', 'date', 'time', 'datetime', 'radio', 'select'];
function toggleConstant(key: string, type: string, enabled: boolean): void {
  if (props.disabled) return;
  delete inputs.value[key];
  if (enabled) constants.value[key] = type === 'switch' ? false : '';
  else delete constants.value[key];
}
function parseConstant(type: string, raw: ConnectorLiteral): ConnectorLiteral | undefined {
  if (!scalarTypes.includes(type)) return undefined;
  if (type === 'switch') return typeof raw === 'boolean' ? raw : undefined;
  if (type === 'integer') return /^-?(0|[1-9]\d*)$/.test(String(raw)) && Number.isSafeInteger(Number(raw)) ? Number(raw) : undefined;
  return typeof raw === 'string' && raw.length ? raw : undefined;
}
const timeout = ref<number | null>(null);
const codePath = ref('');
const codeText = ref('');
const ignoredText = ref('');
const terminateText = ref('');
const rejectedText = ref('');
const fallback = ref('reject');
const fallbackTarget = ref('');
const routes = ref<{ code: string; nextNodeKey: string }[]>([]);
const targets = computed(() => connectorRouteTargets(props.routeStart, props.endKey));
function resetResponse(): void {
  timeout.value = null;
  changeCodePath('');
}
function changeCodePath(path: string): void {
  codePath.value = path;
  rejectedText.value = '';
  fallback.value = 'reject';
  fallbackTarget.value = '';
  codeText.value = '';
  ignoredText.value = '';
  terminateText.value = '';
  routes.value = [];
}
const original = ref<Record<string, string>>({}); const failed = ref(false); const invalid = ref(false); const loading = ref(false);
let generation = 0; let controller: AbortController | undefined;
const identity = (entry: WorkflowConnectorCatalogItem) => `${entry.connectorKey}@${entry.connectorVersion}`;
const current = computed(() => entries.value.find(item => identity(item) === selected.value));
const outputsForEditor = computed(() => (current.value?.outputParameters ?? []).filter(item => !props.decisionOnly || item.fieldTypeKey === 'switch'));
const codeOptions = computed(() => current.value?.outputParameters.filter(item => item.fieldTypeKey === 'integer') ?? []);
watch(() => props.modelValue, value => {
  resetResponse();
  inputs.value = {}; outputs.value = {}; constants.value = {}; original.value = {}; selected.value = ''; invalid.value = false;
  if (typeof value !== 'object' || value === null || !('connectorPolicy' in value)) return;
  try { const config = readWorkflowConnector(value); selected.value = `${config.connectorPolicy.connectorKey}@${config.connectorPolicy.connectorVersion}`;
    inputs.value = { ...config.connectorPolicy.inputFields };
    constants.value = { ...config.connectorPolicy.inputConstants };
    timeout.value = config.connectorPolicy.timeoutSeconds ?? null;
    codePath.value = config.connectorPolicy.codePath ?? '';
    codeText.value = config.connectorPolicy.acceptedCodes?.join(', ') ?? '';
    ignoredText.value = config.connectorPolicy.ignoredCodes?.join(', ') ?? '';
    terminateText.value = config.connectorPolicy.terminateCodes?.join(', ') ?? '';
    const rule = config.connectorPolicy.defaultCodeAction;
    fallback.value = rule?.action ?? 'reject';
    fallbackTarget.value = rule?.action === 'route' ? rule.nextNodeKey : '';
    rejectedText.value = config.connectorPolicy.rejectedCodes?.join(', ') ?? '';
    routes.value = config.connectorPolicy.routeCodes?.map(row => ({ ...row, code: String(row.code) })) ?? [];
    outputs.value = Object.fromEntries(Object.entries(config.connectorPolicy.outputFields).map(([field, parameter]) => [parameter, field])); original.value = config.fieldPolicies;
  } catch { invalid.value = true; }
}, { immediate: true });
async function load(): Promise<void> {
  if (session.switching) return;
  entries.value = []; controller?.abort(); controller = new AbortController(); const expected = ++generation; loading.value = true; failed.value = false;
  try { const result = await listWorkflowConnectors(controller.signal); if (expected === generation) entries.value = [...result.items]; }
  catch { if (expected === generation) { entries.value = []; failed.value = true; } }
  finally { if (expected === generation) loading.value = false; }
}
// 身份变化时立即清空目录与映射，防止旧作用域迟到的结果重新进入抽屉。
watch(() => [session.currentUser, session.switching] as const, (_, previous) => {
  if (previous) {
    generation++; controller?.abort(); entries.value = []; loading.value = true;
    choose('');
  }
  if (!session.switching) void load();
}, { immediate: true, flush: 'sync' });
onBeforeUnmount(() => { generation++; controller?.abort(); });
function choose(value: unknown): void { resetResponse(); selected.value = String(value); inputs.value = {}; outputs.value = {}; constants.value = {}; original.value = {}; invalid.value = false; }
const fieldsFor = (type: string, output = false) => props.fields.filter(field =>
  field.fieldTypeKey === type && allowsListenerField(props.ownerAccess, field.fieldKey, output));
const configuration = computed(() => {
  const entry = current.value; if (!entry?.allowNewBindings || session.switching || loading.value || failed.value || invalid.value) return undefined;
  if ([...Object.keys(inputs.value), ...Object.keys(constants.value)].some(key => !entry.inputParameters.some(parameter => parameter.parameterKey === key)) ||
    Object.keys(outputs.value).some(key => !entry.outputParameters.some(parameter => parameter.parameterKey === key))) return undefined;
  try {
    const inputFields: Record<string, string> = {}; const outputFields: Record<string, string> = {}; const access = { ...original.value };
    const inputConstants: Record<string, ConnectorLiteral> = {};
    for (const parameter of entry.inputParameters) {
      const key = parameter.parameterKey;
      if (Object.hasOwn(constants.value, key)) {
        const literal = parseConstant(parameter.fieldTypeKey, constants.value[key]!);
        if (literal === undefined || Object.hasOwn(inputs.value, key)) return undefined;
        inputConstants[key] = literal;
        continue;
      }
      const field = inputs.value[parameter.parameterKey]; if (!field) { if (parameter.required) return undefined; continue; }
      if (!fieldsFor(parameter.fieldTypeKey).some(item => item.fieldKey === field)) return undefined;
      inputFields[parameter.parameterKey] = field; if (!['editable', 'required'].includes(access[field] ?? '')) access[field] = 'readOnly';
    }
    for (const parameter of entry.outputParameters) {
      const field = outputs.value[parameter.parameterKey]; if (!field) continue;
      if (!fieldsFor(parameter.fieldTypeKey, true).some(item => item.fieldKey === field) || field in outputFields) return undefined;
      outputFields[field] = parameter.parameterKey; access[field] = access[field] === 'required' ? 'required' : 'editable';
    }
    if (props.decisionOnly && (Object.keys(outputFields).length !== 1 ||
      !outputsForEditor.value.some(item => Object.values(outputFields).includes(item.parameterKey)))) return undefined;
    if (timeout.value != null && timeout.value > entry.timeoutSeconds) return undefined;
    const codes = codeText.value.split(/[,，]/u).map(code => code.trim());
    const ignored = ignoredText.value.trim() ? ignoredText.value.split(/[,，]/u).map(code => code.trim()) : [];
    const terminate = terminateText.value.trim() ? terminateText.value.split(/[,，]/u).map(code => code.trim()) : [];
    const rejected = rejectedText.value.trim() ? rejectedText.value.split(/[,，]/u).map(code => code.trim()) : [];
    if (fallback.value === 'route' && !targets.value.some(target => target.key === fallbackTarget.value)) return undefined;
    if (props.decisionOnly && ['ignore', 'route'].includes(fallback.value)) return undefined;
    if (routes.value.some(row => !/^-?(0|[1-9]\d*)$/u.test(row.code.trim()) ||
      !targets.value.some(target => target.key === row.nextNodeKey))) return undefined;
    if (codePath.value && (!codeOptions.value.some(item => item.parameterKey === codePath.value) ||
      [...codes, ...ignored, ...terminate, ...rejected].some(code => !/^-?(0|[1-9]\d*)$/u.test(code)))) return undefined;
    return readWorkflowConnector({ fieldPolicies: access, connectorPolicy: {
      connectorKey: entry.connectorKey, connectorVersion: entry.connectorVersion, inputFields, outputFields,
      ...(Object.keys(inputConstants).length ? { inputConstants } : {}),
      ...(timeout.value != null ? { timeoutSeconds: timeout.value } : {}),
      ...(codePath.value ? { codePath: codePath.value, acceptedCodes: codes.map(Number) } : {}),
      ...(codePath.value && ignored.length ? { ignoredCodes: ignored.map(Number) } : {}),
      ...(codePath.value && terminate.length ? { terminateCodes: terminate.map(Number) } : {}),
      ...(codePath.value && rejected.length ? { rejectedCodes: rejected.map(Number) } : {}),
      ...(codePath.value && fallback.value !== 'reject' ? { defaultCodeAction: fallback.value === 'route'
        ? { action: 'route', nextNodeKey: fallbackTarget.value } : { action: fallback.value } } : {}),
      ...(codePath.value && routes.value.length ? { routeCodes: routes.value.map(row => ({ ...row, code: Number(row.code) })) } : {})
    } }, props.asynchronous);
  } catch { return undefined; }
});
</script>
<template>
  <div class="workflow-connector-editor">
    <p>{{ t('workflowDesigner.connector.help') }}</p>
    <ElSelect filterable :model-value="selected" :disabled="disabled || loading || failed" :aria-label="t('workflowDesigner.connector.version')" @update:model-value="choose">
      <ElOption v-for="entry in entries" :key="identity(entry)" :value="identity(entry)" :disabled="!entry.allowNewBindings || (decisionOnly && !entry.outputParameters.some(item => item.fieldTypeKey === 'switch'))" :label="entry.allowNewBindings ? identity(entry) : identity(entry) + ' · ' + t('workflowDesigner.connector.retired')" />
    </ElSelect>
    <div><ElButton :disabled="loading || session.switching" data-testid="connector-refresh" @click="load">{{ t('workflowDesigner.connector.refresh') }}</ElButton></div>
    <p v-if="failed" role="alert">{{ t('workflowDesigner.connector.loadFailed') }}</p>
    <p v-else-if="!loading && selected && !current" role="alert">{{ t('workflowDesigner.connector.unavailable') }}</p>
    <p v-else-if="!loading && !entries.length" role="status">{{ t('workflowDesigner.connector.emptyCatalog') }}</p>
    <template v-if="current">
      <p v-if="!current.allowNewBindings" role="alert">{{ t('workflowDesigner.connector.retired') }}</p>
      <p>{{ t(current.supportsIdempotency ? 'workflowDesigner.connector.idempotent' : 'workflowDesigner.connector.nonIdempotent') }}
        · {{ t('workflowDesigner.connector.limits', { seconds: current.timeoutSeconds, attempts: current.maximumAttempts }) }}</p>
      <label>{{ t('workflowDesigner.connector.timeout') }}
        <ElInputNumber v-model="timeout" data-testid="connector-timeout" :disabled="disabled" :min="1" :max="120"
          :placeholder="String(current.timeoutSeconds)" :precision="0" :controls="false" />
      </label>
      <h3>{{ t('workflowDesigner.connector.inputs') }}</h3>
      <p v-if="current.inputParameters.some(item => isConnectorHeader(item.parameterKey))">{{ t('workflowDesigner.connector.headerHelp') }}</p>
      <p v-if="Object.keys(constants).length">{{ t('workflowDesigner.connector.literalHelp') }}</p>
      <div v-for="parameter in current.inputParameters" :key="parameter.parameterKey" class="connector-parameter">
        <div><strong v-if="isConnectorHeader(parameter.parameterKey)">{{ t('workflowDesigner.connector.header') }} · </strong>{{ parameter.parameterKey.replace(/^header\./u, '') }} ({{ parameter.fieldTypeKey }}){{ parameter.required ? ' *' : '' }}
          <ElCheckbox v-if="scalarTypes.includes(parameter.fieldTypeKey)" :data-testid="'connector-fixed-' + parameter.parameterKey"
            :model-value="Object.hasOwn(constants, parameter.parameterKey)" :disabled="disabled"
            @update:model-value="toggleConstant(parameter.parameterKey, parameter.fieldTypeKey, $event === true)">{{ t('workflowDesigner.connector.literal') }}</ElCheckbox>
        </div>
        <template v-if="Object.hasOwn(constants, parameter.parameterKey)">
          <ElSwitch v-if="parameter.fieldTypeKey === 'switch'" v-model="constants[parameter.parameterKey]" :disabled="disabled" :aria-label="parameter.parameterKey" />
          <ElInput v-else :model-value="String(constants[parameter.parameterKey])" :maxlength="1024" :disabled="disabled"
            :aria-label="parameter.parameterKey" :data-testid="'connector-literal-' + parameter.parameterKey"
            @update:model-value="constants[parameter.parameterKey] = $event" />
        </template>
        <ElSelect v-else v-model="inputs[parameter.parameterKey]" :disabled="disabled" :clearable="!parameter.required" :aria-label="`${t('workflowDesigner.connector.inputs')} ${parameter.parameterKey}`">
          <ElOption v-for="field in fieldsFor(parameter.fieldTypeKey, false)" :key="field.fieldKey" :value="field.fieldKey" :label="field.fieldKey" />
        </ElSelect>
      </div>
      <h3>{{ t('workflowDesigner.connector.outputs') }}</h3>
      <p v-if="current.outputParameters.some(item => item.parameterKey.includes('.'))">{{ t('workflowDesigner.connector.nested') }}</p>
      <label v-for="parameter in outputsForEditor" :key="parameter.parameterKey">{{ parameter.parameterKey }} ({{ parameter.fieldTypeKey }})
        <ElSelect v-model="outputs[parameter.parameterKey]" :disabled="disabled" clearable :aria-label="`${t('workflowDesigner.connector.outputs')} ${parameter.parameterKey}`">
          <ElOption v-for="field in fieldsFor(parameter.fieldTypeKey, true)" :key="field.fieldKey" :value="field.fieldKey" :label="field.fieldKey" />
        </ElSelect>
      </label>
      <template v-if="codeOptions.length || codePath">
        <h3>{{ t('workflowDesigner.connector.codeTitle') }}</h3>
        <p>{{ t('workflowDesigner.connector.codeHelp') }}</p>
        <label>{{ t('workflowDesigner.connector.codePath') }}
          <ElSelect :model-value="codePath" clearable data-testid="connector-code-path" :disabled="disabled"
            :placeholder="t('workflowDesigner.connector.noCode')" @update:model-value="changeCodePath($event ?? '')">
            <ElOption v-for="item in codeOptions" :key="item.parameterKey" :value="item.parameterKey" :label="item.parameterKey" />
          </ElSelect>
        </label>
        <label v-if="codePath">{{ t('workflowDesigner.connector.acceptedCodes') }}
          <ElInput v-model="codeText" data-testid="connector-codes" :disabled="disabled" placeholder="0, 200" :maxlength="220" />
        </label>
        <template v-if="codePath">
          <label>{{ t('workflowDesigner.connector.fallback') }}
            <ElSelect v-model="fallback" data-testid="connector-default-action" :disabled="disabled">
              <ElOption value="reject" :label="t('workflowDesigner.connector.suspend')" />
              <ElOption v-if="!decisionOnly" value="ignore" :label="t('workflowDesigner.connector.ignore')" />
              <ElOption v-if="!asynchronous" value="terminate" :label="t('workflowDesigner.connector.terminate')" />
              <ElOption v-if="!asynchronous && !decisionOnly" value="route" :disabled="!targets.length" :label="t('workflowDesigner.connector.route')" />
            </ElSelect>
          </label>
          <label v-if="fallback === 'route'">{{ t('workflowDesigner.connector.routeTarget') }}
            <ElSelect v-model="fallbackTarget" data-testid="connector-default-target" :disabled="disabled">
              <ElOption v-for="target in targets" :key="target.key" :value="target.key" :label="target.label + ' · ' + target.key" />
            </ElSelect>
          </label>
          <label>{{ t('workflowDesigner.connector.rejectedCodes') }}
            <ElInput v-model="rejectedText" data-testid="connector-rejected-codes" :disabled="disabled" :maxlength="220" />
          </label>
        </template>
        <template v-if="codePath && !decisionOnly">
          <label>{{ t('workflowDesigner.connector.ignoredCodes') }}
            <ElInput v-model="ignoredText" data-testid="connector-ignored-codes" :disabled="disabled" :maxlength="220" />
          </label>
          <p>{{ t('workflowDesigner.connector.ignoreHelp') }}</p>
        </template>
        <template v-if="codePath && !asynchronous">
          <label>{{ t('workflowDesigner.connector.terminateCodes') }}
            <ElInput v-model="terminateText" data-testid="connector-terminate-codes" :disabled="disabled" :maxlength="220" />
          </label>
          <p>{{ t('workflowDesigner.connector.terminateHelp') }}</p>
          <section v-if="!decisionOnly" class="connector-routes">
            <h4>{{ t('workflowDesigner.connector.routes') }}</h4>
            <p>{{ t('workflowDesigner.connector.routeHelp') }}</p>
            <div v-for="(row, index) in routes" :key="index" class="connector-route">
              <ElInput v-model="row.code" :maxlength="12" data-testid="connector-route-code" :disabled="disabled"
                :aria-label="t('workflowDesigner.connector.routeCode')" :placeholder="t('workflowDesigner.connector.routeCode')" />
              <ElSelect v-model="row.nextNodeKey" data-testid="connector-route-target" :disabled="disabled"
                :aria-label="t('workflowDesigner.connector.routeTarget')" :placeholder="t('workflowDesigner.connector.routeTarget')">
                <ElOption v-for="target in targets" :key="target.key" :value="target.key" :label="target.label + ' · ' + target.key" />
              </ElSelect>
              <ElButton :disabled="disabled" @click="routes.splice(index, 1)">{{ t('workflowDesigner.listeners.remove') }}</ElButton>
            </div>
            <ElButton data-testid="connector-route-add" :disabled="disabled || !targets.length || routes.length >= 16"
              @click="routes.push({ code: '', nextNodeKey: '' })">{{ t('workflowDesigner.connector.routeAdd') }}</ElButton>
            <p v-if="!targets.length">{{ t('workflowDesigner.connector.routeEmpty') }}</p>
          </section>
        </template>
      </template>
    </template>
    <p v-if="!configuration && !loading && current?.allowNewBindings" role="alert">{{ t('workflowDesigner.connector.invalid') }}</p>
    <div><ElButton :disabled="disabled || !configuration" data-testid="connector-save" @click="!disabled && configuration && emit('save', configuration)">{{ t(decisionOnly ? 'workflowDesigner.connector.saveDecision' : 'workflowDesigner.connector.save') }}</ElButton><ElButton @click="emit('cancel')">{{ t('common.cancel') }}</ElButton></div>
  </div>
</template>
<style scoped>
.connector-route { display: grid; grid-template-columns: minmax(70px, 1fr) minmax(100px, 2fr) auto; gap: .5rem; margin-block: .5rem; }
.workflow-connector-editor { display: grid; gap: 16px; }
.workflow-connector-editor > label, .connector-parameter { display: grid; grid-template-columns: minmax(90px, 1fr) minmax(160px, 2fr); gap: 12px; align-items: center; }
@media (max-width: 480px) { .workflow-connector-editor > label, .connector-parameter { grid-template-columns: 1fr; } }
</style>
