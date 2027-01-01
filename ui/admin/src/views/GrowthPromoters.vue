<script setup lang="ts">
import { onBeforeUnmount, ref, watch } from 'vue';
import { ElButton, ElCard, ElInput, ElOption, ElSelect } from 'element-plus';
import { promoterStates, type PromoterApplication, type PromoterState } from '@fullnet/client-contracts';
import { decidePromoter, listPromoters } from '../api/growth-promoters';
import { usePermission } from '../auth/permission';
import { useSessionStore } from '../auth/session';
import { showProblem, showSuccess } from '../feedback/fullNetMessage';
import { useAdminI18n } from '../i18n/adminI18n';

const session = useSessionStore();
const { can } = usePermission();
const { t } = useAdminI18n();
const status = ref<PromoterState>('Pending');
const rows = ref<PromoterApplication[]>([]);
const page = ref(1);
const busy = ref(false);
const selected = ref<PromoterApplication>();
const action = ref<PromoterState>('Approved');
const note = ref('');
let revision = 0;

function actions(state: PromoterState): PromoterState[] {
  if (state === 'Pending') return ['Approved', 'Rejected'];
  if (state === 'Approved') return ['Paused', 'Revoked'];
  if (state === 'Paused') return ['Approved', 'Revoked'];
  return [];
}

async function run(task: (current: number) => Promise<void>) {
  if (busy.value || !can('growth.promoters.read')) return;
  const current = revision;
  busy.value = true;
  try { await task(current); }
  catch (error) { if (current === revision) showProblem(error, t('promoters.failed')); }
  finally { if (current === revision) busy.value = false; }
}

async function refresh(index: number, current: number) {
  const result = await listPromoters(status.value, index);
  if (current === revision) {
    selected.value = undefined;
    rows.value = result;
    page.value = index;
    if (!rows.value.length && index > 1) await refresh(index - 1, current);
  }
}

function load(index: number) { void run(current => refresh(index, current)); }

function inspect(row: PromoterApplication) {
  const next = actions(row.status)[0];
  if (!next || !can('growth.promoters.review')) return;
  selected.value = row;
  action.value = next;
  note.value = '';
}

function submit() {
  const row = selected.value;
  const next = action.value;
  const reason = note.value.trim();
  if (!row || !reason || !actions(row.status).includes(next) || !can('growth.promoters.review')) return;
  void run(async current => {
    await decidePromoter(row, next, reason);
    if (current !== revision) return;
    selected.value = undefined;
    rows.value = rows.value.filter(item => item.id !== row.id);
    showSuccess(t('promoters.saved'));
    await refresh(page.value, current);
  });
}

// 切换账号、租户或权限后，旧审核表单和迟到的列表响应不得重新渲染。
watch(() => [status.value, session.currentUser?.id, session.currentUser?.tenantId, session.currentUser?.sessionId,
  can('growth.promoters.read'), can('growth.promoters.review')], () => {
  revision++;
  busy.value = false;
  selected.value = undefined;
  rows.value = [];
  page.value = 1;
  load(1);
}, { immediate: true, flush: 'sync' });
onBeforeUnmount(() => { revision++; });
</script>

<template>
  <ElCard class="promoter-review">
    <template #header><strong>{{ t('promoters.title') }}</strong></template>
    <div class="promoter-actions">
      <ElSelect v-model="status" :aria-label="t('promoters.status')">
        <ElOption v-for="state in promoterStates" :key="state" :value="state" :label="t(`promoters.${state}`)" />
      </ElSelect>
      <ElButton :loading="busy" @click="load(page)">{{ t('promoters.refresh') }}</ElButton>
    </div>
    <p v-if="!busy && !rows.length">{{ t('promoters.empty') }}</p>
    <article v-for="row in rows" :key="row.id">
      <strong>{{ t(`promoters.${row.status}`) }} · {{ row.createdAtUtc }}</strong>
      <p>{{ t('promoters.user') }} {{ row.userId }}</p>
      <p>{{ t('promoters.terms') }} {{ row.termsVersion }}</p>
      <ElButton v-if="can('growth.promoters.review') && actions(row.status).length" :disabled="busy"
        @click="inspect(row)">{{ t('promoters.review') }}</ElButton>
      <form v-if="selected?.id === row.id" class="promoter-form" @submit.prevent="submit">
        <ElSelect v-model="action" :aria-label="t('promoters.decision')" :disabled="busy">
          <ElOption v-for="next in actions(row.status)" :key="next" :value="next" :label="t(`promoters.${next}`)" />
        </ElSelect>
        <ElInput v-model="note" :aria-label="t('promoters.note')" :placeholder="t('promoters.note')"
          :disabled="busy" type="textarea" maxlength="240" show-word-limit />
        <ElButton native-type="submit" type="primary" :loading="busy" :disabled="!note.trim()">{{ t('promoters.save') }}</ElButton>
      </form>
    </article>
    <div class="promoter-actions">
      <ElButton v-if="page > 1" :disabled="busy" @click="load(page - 1)">{{ t('mall.previous') }}</ElButton>
      <ElButton v-if="rows.length === 20" :disabled="busy" @click="load(page + 1)">{{ t('mall.next') }}</ElButton>
    </div>
  </ElCard>
</template>

<style scoped>
.promoter-review { overflow-wrap: anywhere; }
.promoter-actions { display: flex; flex-wrap: wrap; gap: 8px; }
.el-select { width: 180px; max-width: 100%; }
article { border-top: 1px solid var(--el-border-color-lighter); margin-top: 12px; padding-top: 12px; }
.promoter-form { display: grid; gap: 8px; margin-top: 12px; justify-items: start; }
</style>
