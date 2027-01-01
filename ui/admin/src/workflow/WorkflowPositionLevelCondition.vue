<script setup lang="ts">
import { isTenantSessionContext } from '../auth/tenant-session-context';
import { computed, onBeforeUnmount, ref, watch } from 'vue';
import { ElButton, ElCheckbox, ElOption, ElPagination, ElSelect } from 'element-plus';
import { listOrganizationPositionLevels } from '../api/org-position-levels';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { readLevelRule, type WorkflowConditionConfig, type WorkflowLevelRule } from './workflow-conditions';

const props = defineProps<{ rule: WorkflowLevelRule; operator: string }>();
const emit = defineEmits<{ update: [condition: WorkflowConditionConfig] }>();
const { t } = useAdminI18n();
const session = useSessionStore();
const page = ref(1), total = ref(0), loading = ref(false), failed = ref(false);
const available = ref<string[]>([]);
const names = ref(new Map<string, string>());
const identity = computed(() => {
  const user = session.currentUser;
  return user && isTenantSessionContext(user) && session.can('organization.position_levels.read')
    ? [user.tenantId, user.id, user.sessionId].join('|') : '';
});
const owner = identity.value;
const active = computed(() => !!owner && identity.value === owner);
let request: AbortController | undefined;
const choices = ['equals', 'greaterThan', 'greaterThanOrEqual', 'lessThan', 'lessThanOrEqual', 'between'] as const;
const valid = computed(() => {
  try { readLevelRule(props.operator, props.rule); return true; } catch { return false; }
});
const label = (id: string) => names.value.get(id) ?? id;

// 限制每次查询的候选数量，保留跨页选择。会话或租户变化时销毁旧名称和在途请求。
async function load(target: number): Promise<void> {
  if (!active.value) return;
  request?.abort();
  const current = request = new AbortController();
  available.value = [];
  failed.value = false;
  loading.value = true;
  try {
    const result = await listOrganizationPositionLevels(target, 50, current.signal);
    if (current.signal.aborted) return;
    if (result.page !== target || result.pageSize !== 50 || result.items.length > 50 ||
        !Number.isSafeInteger(result.total) || result.total < 0) throw Error('client.invalid_organization_position_level_page');
    total.value = result.total;
    page.value = target;
    const known = new Map<string, string>();
    for (const id of props.rule.levelIds) if (names.value.has(id)) known.set(id, label(id));
    for (const item of result.items) {
      const id = item.id.toLowerCase();
      if (!item.isActive) { known.delete(id); continue; }
      known.set(id, item.name + ' (' + item.code + ')');
      available.value.push(id);
    }
    names.value = known;
  } catch { if (!current.signal.aborted) failed.value = true; }
  finally { if (!current.signal.aborted) loading.value = false; }
}
watch(identity, (key, old) => {
  request?.abort();
  names.value.clear();
  available.value = [];
  total.value = 0;
  if (key && old === undefined) void load(1);
}, { immediate: true, flush: 'sync' });
onBeforeUnmount(() => request?.abort());

function update(patch: Partial<WorkflowLevelRule>, operator = props.operator): void {
  if (!active.value) return;
  const next = { ...props.rule, ...patch };
  const levelIds = next.levelIds;
  const boundaryId = levelIds.includes(next.boundaryId) ? next.boundaryId : '';
  const upperId = next.upperId && levelIds.includes(next.upperId) ? next.upperId : '';
  emit('update', { operator, initiatorLevel: { levelIds, boundaryId, ...(operator === 'between'
    ? { upperId, includeLower: next.includeLower ?? true, includeUpper: next.includeUpper ?? true } : {}) } });
}
function move(index: number, offset: number): void {
  const ids = [...props.rule.levelIds];
  const [item] = ids.splice(index, 1);
  if (item && offset) ids.splice(index + offset, 0, item);
  update({ levelIds: ids });
}
</script>

<template>
  <div v-if="active" class="level-editor">
    <p>{{ t('workflowDesigner.conditions.levelHelp') }}</p>
    <el-select :model-value="operator" :aria-label="t('workflowDesigner.conditions.operator')" @update:model-value="update({}, $event)">
      <el-option v-for="op in choices" :key="op" :value="op" :label="op === 'between' ? t('workflowDesigner.conditions.range') : t(`workflowDesigner.conditions.${op}`)" />
    </el-select>
    <el-select model-value="" filterable :aria-label="t('workflowDesigner.conditions.levelAdd')" :placeholder="t('workflowDesigner.conditions.levelAdd')"
      :loading="loading" :disabled="rule.levelIds.length >= 32" @update:model-value="update({ levelIds: [...rule.levelIds, $event], boundaryId: rule.levelIds.length ? rule.boundaryId : $event })">
      <el-option v-for="id in available" :key="id" :value="id" :label="label(id)" :disabled="rule.levelIds.includes(id)" />
    </el-select>
    <el-button v-if="failed" @click="load(page)">{{ t('workflowDesigner.conditions.levelRetry') }}</el-button>
    <el-pagination v-if="total > 50" :current-page="page" :page-size="50" :total="total" :disabled="loading"
      layout="prev, pager, next" :pager-count="5" @current-change="load" />
    <ol v-if="rule.levelIds.length">
      <li v-for="(id, index) in rule.levelIds" :key="id">
        <span>{{ index + 1 }}. {{ label(id) }}</span>
        <el-button text :disabled="index === 0" @click="move(index, -1)">{{ t('workflowDesigner.conditions.levelDown') }}</el-button>
        <el-button text :disabled="index + 1 === rule.levelIds.length" @click="move(index, 1)">{{ t('workflowDesigner.conditions.levelUp') }}</el-button>
        <el-button text type="danger" @click="move(index, 0)">{{ t('workflowDesigner.conditions.remove') }}</el-button>
      </li>
    </ol>
    <template v-for="key in (operator === 'between' ? ['boundaryId', 'upperId'] : ['boundaryId'])" :key="key">
      <label>
        <span>{{ t(operator !== 'between' ? 'workflowDesigner.conditions.levelBoundary' : key === 'boundaryId' ? 'workflowDesigner.conditions.lower' : 'workflowDesigner.conditions.upper') }}</span>
        <el-select :model-value="key === 'boundaryId' ? rule.boundaryId : rule.upperId" @update:model-value="update({ [key]: $event })">
          <el-option v-for="id in rule.levelIds" :key="id" :value="id" :label="label(id)" />
        </el-select>
      </label>
      <el-checkbox v-if="operator === 'between'" :model-value="key === 'boundaryId' ? rule.includeLower : rule.includeUpper"
        @update:model-value="update({ [key === 'boundaryId' ? 'includeLower' : 'includeUpper']: $event })">
        {{ t('workflowDesigner.conditions.levelInclusive') }}
      </el-checkbox>
    </template>
    <p v-if="!valid" role="alert">{{ t('workflowDesigner.conditions.levelInvalid') }}</p>
  </div>
</template>

<style scoped>
.level-editor { display: grid; gap: 8px; min-width: 0; }
.level-editor p, .level-editor ol { margin: 0; padding: 0; line-height: 1.6; }
.level-editor li, .level-editor label { display: flex; gap: 6px; align-items: center; }
.level-editor label span { white-space: nowrap; }
.level-editor li span { flex: 1; overflow-wrap: anywhere; }
.level-editor li .el-button { margin: 0; padding: 3px; }
.level-editor [role=alert] { color: var(--el-color-danger); }
</style>
