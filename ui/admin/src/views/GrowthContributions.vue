<script setup lang="ts">
import { onBeforeUnmount, ref, watch } from 'vue';
import { ElButton, ElCard, ElForm, ElFormItem, ElInput, ElOption, ElSelect } from 'element-plus';
import { contributionKinds, isPointsId, type ContributionItem } from '@fullnet/client-contracts';
import { decideContribution, listContributions, recordContribution } from '../api/growth-contributions';
import { usePermission } from '../auth/permission';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { showProblem } from '../feedback/fullNetMessage';

const { can } = usePermission();
const { t } = useAdminI18n();
const session = useSessionStore();
const rows = ref<ContributionItem[]>([]);
const source = ref('');
const member = ref('');
const kind = ref<ContributionItem['kind']>('Correction');
const busy = ref(false);
const page = ref(1);
let active: AbortController | undefined;

function reset() {
  active?.abort();
  active = undefined;
  busy.value = false;
  source.value = member.value = '';
  rows.value = [];
  page.value = 1;
}
watch(() => [session.state, session.currentUser?.id, session.currentUser?.scope, session.currentUser?.sessionId,
  session.currentUser?.permissions], reset, { flush: 'sync' });
onBeforeUnmount(reset);

async function run(action: (signal: AbortSignal) => Promise<void>) {
  if (active) return;
  const controller = new AbortController();
  active = controller;
  busy.value = true;
  try { await action(controller.signal); }
  catch (error) { if (!controller.signal.aborted) showProblem(error, t('points.failed')); }
  finally { if (active === controller) { active = undefined; busy.value = false; } }
}

function load(index: number) {
  if (!can('growth.contributions.read')) return;
  void run(async signal => {
    const result = await listContributions(index, signal);
    if (!signal.aborted) { rows.value = result; page.value = index; }
  });
}

function insert(row: ContributionItem) {
  rows.value = [row, ...rows.value.filter(item => item.id !== row.id)].slice(0, 20);
}

function submit() {
  if (!can('growth.contributions.create') || !isPointsId(source.value) || !isPointsId(member.value)) return;
  void run(async signal => {
    const result = await recordContribution(source.value, member.value, kind.value, signal);
    if (!signal.aborted) { insert(result); source.value = member.value = ''; }
  });
}

function canDecide(row: ContributionItem) {
  return can('growth.contributions.review') && row.status === 'Reviewing'
    && row.authorId !== session.currentUser?.id && row.userId !== session.currentUser?.id;
}

function decide(row: ContributionItem, approve: boolean) {
  if (!canDecide(row)) return;
  void run(async signal => {
    const result = await decideContribution(row.id, approve, signal);
    if (!signal.aborted) insert(result);
  });
}
</script>

<template>
  <ElCard class="growth-contributions">
    <template #header>{{ t('incentive.contributions') }}</template>
    <ElForm v-if="can('growth.contributions.create')" label-position="top" :disabled="busy" @submit.prevent="submit">
      <ElFormItem :label="t('incentive.source')"><ElInput v-model.trim="source" maxlength="36" /></ElFormItem>
      <ElFormItem :label="t('points.user')"><ElInput v-model.trim="member" maxlength="36" /></ElFormItem>
      <ElFormItem :label="t('incentive.kind')">
        <ElSelect v-model="kind">
          <ElOption v-for="code in contributionKinds" :key="code" :value="code" :label="t(`incentive.${code}` as const)" />
        </ElSelect>
      </ElFormItem>
      <ElButton native-type="submit" :disabled="!isPointsId(source) || !isPointsId(member)">{{ t('incentive.record') }}</ElButton>
    </ElForm>
    <div class="contribution-actions">
      <ElButton v-if="can('growth.contributions.read')" :disabled="busy" @click="load(1)">{{ t('incentive.load') }}</ElButton>
      <ElButton v-if="page > 1" :disabled="busy" @click="load(page - 1)">{{ t('incentive.previous') }}</ElButton>
      <ElButton v-if="rows.length === 20" :disabled="busy" @click="load(page + 1)">{{ t('incentive.next') }}</ElButton>
    </div>
    <div v-for="row in rows" :key="row.id" class="contribution-result">
      <strong>{{ t(`incentive.${row.kind}` as const) }} · {{ row.amount }} · {{ t(`incentive.${row.status}` as const) }}</strong>
      <span>{{ row.sourceId }} · {{ row.userId }}</span>
      <div v-if="canDecide(row)" class="contribution-actions">
        <ElButton :disabled="busy" @click="decide(row, true)">{{ t('incentive.approve') }}</ElButton>
        <ElButton :disabled="busy" @click="decide(row, false)">{{ t('incentive.reject') }}</ElButton>
      </div>
    </div>
  </ElCard>
</template>

<style scoped>
.contribution-actions { display: flex; flex-wrap: wrap; gap: 8px; }
.contribution-actions :deep(.el-button) { margin-left: 0; }
.contribution-result { display: grid; gap: 6px; padding: 12px 0; overflow-wrap: anywhere; }
</style>
