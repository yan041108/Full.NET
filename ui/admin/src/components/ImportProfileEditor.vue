<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue';
import { ElAlert, ElButton, ElCheckbox, ElFormItem, ElInput, ElOption, ElMessageBox, ElSelect } from 'element-plus';
import { isFullNetProblemDetails, type ImportColumnMappingRequest, type ImportProfileSummary } from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import { isTenantSessionContext } from '../auth/tenant-session-context';
import { useAdminI18n } from '../i18n/adminI18n';
import { showProblem, showSuccess } from '../feedback/fullNetMessage';
import { listImportProfiles, getImportProfile, saveImportProfile, deleteImportProfile, validImportMapping } from '../api/import-profiles';

const props = defineProps<{ schemaKey: string; worksheetKey: string; headers: readonly string[]; active: boolean; disabled?: boolean }>();
const mapping = defineModel<ImportColumnMappingRequest | undefined>();
const emit = defineEmits<{ busy: [value: boolean]; changed: [] }>();
const session = useSessionStore(), { t } = useAdminI18n();
const custom = ref(false), aliases = ref<string[]>([]), name = ref('');
const items = ref<ImportProfileSummary[]>([]), selected = ref<ImportProfileSummary>();
const busy = ref(false), confirming = ref(false);
const issue = ref<'importProfiles.failed' | 'importProfiles.readbackFailed'>();
let generation = 0, requests = new AbortController();
const eligible = computed(() => {
  const user = session.currentUser;
  return props.active && !!props.schemaKey && !!props.worksheetKey && session.isAuthenticated && !session.switching
    && !!user?.id && !!user.sessionId && !user.passwordChangeRequired && isTenantSessionContext(user);
});
const can = (action: string) => eligible.value && session.can(`import_export.import_profiles.${action}`);
const disabled = computed(() => !!props.disabled || busy.value || confirming.value || !eligible.value);
const blocked = computed(() => disabled.value || !!issue.value);
const value = () => ({ headerColumns: [...props.headers], columns: props.headers.map((targetColumn, index) => ({ targetColumn, sourceHeader: aliases.value[index]?.trim() ?? '' })) });
function publish() { mapping.value = custom.value ? value() : undefined; emit('changed'); }
watch([custom, aliases], publish, { deep: true });
watch(busy, loading => emit('busy', loading), { flush: 'sync' });
function reset() {
  generation++;
  if (confirming.value) { confirming.value = false; ElMessageBox.close(); }
  requests.abort(); requests = new AbortController(); busy.value = false;
  items.value = []; clearSelection();
  issue.value = undefined; custom.value = false; aliases.value = [...props.headers]; mapping.value = undefined;
}
function clearSelection() {
  selected.value = undefined; name.value = '';
}
function accept(detail: Awaited<ReturnType<typeof getImportProfile>>, previous?: ImportProfileSummary) {
  const row = detail.summary;
  if (previous && (row.id !== previous.id || row.version < previous.version)) throw new TypeError('client.invalid_import_profile');
  selected.value = row; name.value = row.name;
  const index = items.value.findIndex(item => item.id === row.id);
  if (index < 0) items.value.unshift(row);
  else items.value[index] = row;
  aliases.value = props.headers.map(header => detail.configuration?.columns.find(column => column.targetColumn === header)?.sourceHeader ?? header);
  custom.value = true;
}
async function reload() {
  if (busy.value || confirming.value || !can('read')) return;
  const current = generation; busy.value = true;
  try {
    const rows = await listImportProfiles(props.schemaKey, props.worksheetKey, requests.signal);
    if (current !== generation) return;
    const target = rows.find(row => row.id === selected.value?.id);
    if (target && selected.value && target.version < selected.value.version) throw new TypeError('client.invalid_import_profile');
    const detail = target ? await getImportProfile(props.schemaKey, props.worksheetKey, target.id, props.headers, requests.signal) : undefined;
    if (current !== generation) return;
    items.value = rows;
    if (detail) accept(detail, target);
    else if (selected.value) clearSelection();
    issue.value = undefined;
  } catch (error) {
    if (current === generation) { issue.value ??= 'importProfiles.failed'; showProblem(error, t(issue.value)); }
  } finally { if (current === generation) busy.value = false; }
}
async function choose(id?: string) {
  if (blocked.value || !custom.value || !can('read')) return;
  if (!id) { clearSelection(); aliases.value = [...props.headers]; return; }
  const target = items.value.find(item => item.id === id);
  if (!target) return;
  const current = generation; busy.value = true;
  try {
    const detail = await getImportProfile(props.schemaKey, props.worksheetKey, id, props.headers, requests.signal);
    if (current === generation) accept(detail, target);
  } catch (error) {
    if (current === generation) { issue.value = 'importProfiles.failed'; showProblem(error, t(issue.value)); }
  } finally { if (current === generation) busy.value = false; }
}
// 写入回执与列表回读分开处理，避免刷新失败后重复提交已生效的操作。
async function mutate(operation: 'save' | 'delete', action: () => Promise<void>) {
  if (blocked.value || !custom.value) return;
  const current = generation; busy.value = true;
  const deleted = operation === 'delete' ? selected.value : undefined;
  let committed = false;
  try {
    await action();
    if (current !== generation) return;
    committed = true;
    if (can('read')) {
      const rows = await listImportProfiles(props.schemaKey, props.worksheetKey, requests.signal);
      if (current !== generation) return;
      const saved = selected.value;
      if ((deleted && rows.some(row => row.id === deleted.id))
        || (saved && !rows.some(row => row.id === saved.id && row.version === saved.version && row.name === saved.name)))
        throw new TypeError('client.invalid_import_profile');
      items.value = rows;
    }
    showSuccess(t(operation === 'delete' ? 'importProfiles.deletedOk' : 'importProfiles.savedOk'));
  } catch (error) {
    if (current !== generation) return;
    if (committed) issue.value = 'importProfiles.readbackFailed';
    else if (!isFullNetProblemDetails(error) || [404, 408, 409].includes(error.status ?? 0) || (error.status ?? 500) >= 500)
      issue.value = 'importProfiles.failed';
    showProblem(error, t(issue.value ?? 'importProfiles.failed'));
  } finally { if (current === generation) busy.value = false; }
}
async function save(copy: boolean) {
  const target = copy ? undefined : selected.value;
  if (blocked.value || !custom.value || !can(copy ? 'create' : 'update') || (copy ? items.value.length >= 32 : !target)) return;
  const configuration = value(), current = generation;
  if (!name.value.trim() || !validImportMapping(configuration, props.headers)) { showProblem({ title: t('importProfiles.invalid') }, t('importProfiles.invalid')); return; }
  await mutate('save', async () => {
    const result = await saveImportProfile(props.schemaKey, props.worksheetKey, target?.id,
      name.value.trim(), configuration, target?.version ?? 0, requests.signal);
    if (current !== generation) return;
    if (copy && items.value.some(row => row.id === result.summary.id)) throw new TypeError('client.invalid_import_profile');
    accept(result, target);
  });
}
async function remove() {
  const profile = selected.value;
  if (blocked.value || !custom.value || !profile || !can('delete')) return;
  const current = generation;
  confirming.value = true;
  try {
    await ElMessageBox.confirm(t('importProfiles.confirmDelete', { name: profile.name, version: profile.version }),
      t('importProfiles.delete'), { type: 'warning' });
  } catch (error) {
    if (current === generation && error !== 'cancel' && error !== 'close') showProblem(error, t('importProfiles.failed'));
    return;
  } finally { if (current === generation) confirming.value = false; }
  if (current !== generation || profile !== selected.value || !can('delete')) return;
  await mutate('delete', async () => {
    await deleteImportProfile(props.schemaKey, props.worksheetKey, profile.id, profile.version, requests.signal);
    if (current !== generation) return;
    clearSelection();
    items.value = items.value.filter(row => row.id !== profile.id);
  });
}
watch(() => [props.active, props.schemaKey, props.worksheetKey, props.headers.join('\0'), session.currentUser?.id,
  session.state, session.currentUser?.scope, session.currentUser?.passwordChangeRequired,
  session.currentUser?.tenantId, session.currentUser?.sessionId, session.currentUser?.permissions.join('|'), session.switching],
() => { reset(); if (props.active) void reload(); }, { immediate: true, flush: 'sync' });
onBeforeUnmount(reset);
</script>

<template>
  <fieldset class="import-profile-editor" :disabled="disabled" :aria-busy="busy">
    <legend>{{ t('importProfiles.title') }}</legend>
    <el-checkbox v-model="custom" :disabled="disabled" data-testid="import-profile-custom">{{ t('importProfiles.custom') }}</el-checkbox>
    <p>{{ t('importProfiles.help') }}</p>
    <template v-if="custom">
      <el-form-item v-if="can('read')" :label="t('importProfiles.saved')">
        <el-select :model-value="selected?.id" :disabled="blocked" clearable :placeholder="t('importProfiles.none')" data-testid="import-profile-select" @change="choose">
          <el-option v-for="item in items" :key="item.id" :value="item.id" :label="item.name" />
        </el-select>
      </el-form-item>
      <el-alert v-if="selected?.isCompatible === false" :title="t('importProfiles.incompatible')" type="warning" :closable="false" />
      <el-form-item v-for="(header, index) in headers" :key="header" :label="`${header} → ${t('importProfiles.source')}`" required>
        <el-input v-model="aliases[index]" :maxlength="128" :disabled="disabled" :aria-label="`${header} ${t('importProfiles.source')}`" :data-testid="`import-profile-header-${index}`" />
      </el-form-item>
      <el-form-item :label="t('importProfiles.name')">
        <el-input v-model="name" :maxlength="64" :disabled="disabled" :aria-label="t('importProfiles.name')" data-testid="import-profile-name" />
      </el-form-item>
      <div class="profile-actions">
        <el-button v-if="can('create')" :disabled="blocked || items.length >= 32" data-testid="import-profile-save" @click="save(true)">{{ t('importProfiles.saveNew') }}</el-button>
        <el-button v-if="can('update')" :disabled="blocked || !selected" data-testid="import-profile-update" @click="save(false)">{{ t('importProfiles.update') }}</el-button>
        <el-button v-if="can('delete')" type="danger" plain :disabled="blocked || !selected" data-testid="import-profile-delete" @click="remove">{{ t('importProfiles.delete') }}</el-button>
        <el-button v-if="can('read')" :disabled="disabled" data-testid="import-profile-reload" @click="!disabled && reload()">{{ t('importProfiles.reload') }}</el-button>
      </div>
    </template>
    <p v-if="busy" role="status">{{ t('importProfiles.loading') }}</p>
    <el-alert v-if="issue" :title="t(issue)" type="warning" :closable="false" />
    <p>{{ t('importProfiles.frozen') }}</p>
  </fieldset>
</template>

<style scoped>
.import-profile-editor { min-width: 0; margin: 16px 0; border: 1px solid var(--el-border-color); border-radius: 6px; }
.import-profile-editor p { overflow-wrap: anywhere; }
.profile-actions { display: flex; flex-wrap: wrap; gap: 8px; }
.profile-actions :deep(.el-button + .el-button) { margin-left: 0; }
</style>
