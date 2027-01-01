<script setup lang="ts">
import { ref, watch, onBeforeUnmount } from 'vue';
import { ElButton, ElCard, ElInput, ElTag } from 'element-plus';
import type { MallAppeal } from '@fullnet/client-contracts';
import { listAppeals, reviewAppeal } from '../api/mall';
import { usePermission } from '../auth/permission';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { showProblem, showSuccess } from '../feedback/fullNetMessage';

const { can } = usePermission();
const { t } = useAdminI18n();
const session = useSessionStore();
const rows = ref<MallAppeal[]>([]);
const page = ref(1);
const busy = ref(false);
const draft = ref<{ id: string; outcome: 'Approve' | 'Reject'; note: string }>();
let epoch = 0;

async function load(index: number) {
  if (busy.value || !can('mall.appeals.read')) return;
  const stamp = epoch;
  busy.value = true;
  try {
    const result = await listAppeals(index);
    if (stamp !== epoch) return;
    rows.value = result;
    draft.value = undefined;
    page.value = index;
  } catch (error) {
    if (stamp === epoch) showProblem(error, t('points.failed'));
  } finally { if (stamp === epoch) busy.value = false; }
}

async function decide() {
  const current = draft.value;
  if (!current || !current.note.trim() || busy.value || !can('mall.after_sales.approve') || !can('mall.appeals.read')) return;
  const stamp = epoch;
  busy.value = true;
  try {
    const updated = await reviewAppeal(current.id, current.outcome, current.note.trim());
    if (stamp !== epoch) return;
    rows.value = rows.value.map(row => row.id === updated.id ? updated : row);
    draft.value = undefined;
    showSuccess(t('points.done'));
  } catch (error) {
    if (stamp === epoch) showProblem(error, t('points.failed'));
  } finally { if (stamp === epoch) busy.value = false; }
}

// 切换租户、会话或权限后，不能显示上一作用域的申诉或提交其草稿。
watch(() => [session.currentUser?.tenantId, session.currentUser?.sessionId,
  can('mall.appeals.read'), can('mall.after_sales.approve')], () => {
  epoch++;
  busy.value = false;
  rows.value = [];
  draft.value = undefined;
  void load(1);
}, { immediate: true, flush: 'sync' });
onBeforeUnmount(() => { epoch++; });
</script>

<template>
  <ElCard class="mall-appeals">
    <template #header>
      <div class="bar"><strong>{{ t('mall.appeals') }}</strong>
        <ElButton :loading="busy" @click="load(page)">{{ t('points.refresh') }}</ElButton>
      </div>
    </template>
    <p>{{ t('mall.reviewHint') }}</p>
    <p v-if="!busy && !rows.length">{{ t('mall.empty') }}</p>
    <article v-for="row in rows" :key="row.id">
      <div class="bar">
        <strong>{{ row.title }} · {{ row.price }} {{ t('mall.price') }}</strong>
        <ElTag :type="row.status === 'Appealed' ? 'warning' : 'info'">{{ t(`mall.${row.status}` as const) }}</ElTag>
      </div>
      <p>{{ row.createdAtUtc.slice(0, 10) }} · {{ t('mall.order') }} {{ row.orderId }}</p>
      <div class="text">{{ row.reason }}</div>
      <p v-if="row.reviewNote" class="text">{{ t('mall.reply') }} · {{ row.reviewNote }}</p>
      <template v-if="row.status === 'Appealed' && can('mall.after_sales.approve')">
        <div v-if="draft && draft.id === row.id">
          <p>{{ draft.outcome === 'Approve' ? t('mall.approveHint') : t('mall.rejectHint') }}</p>
          <ElInput v-model="draft.note" type="textarea" maxlength="240" :rows="3" show-word-limit
            :disabled="busy" :placeholder="t('mall.note')" :aria-label="t('mall.note')" />
          <div class="buttons">
            <ElButton :disabled="busy" @click="draft = undefined">{{ t('mall.back') }}</ElButton>
            <ElButton type="primary" :disabled="!draft.note.trim()" :loading="busy" @click="decide">
              {{ draft.outcome === 'Approve' ? t('mall.confirmApprove') : t('mall.confirmReject') }}
            </ElButton>
          </div>
        </div>
        <div v-else class="buttons">
          <ElButton :disabled="busy" @click="draft = { id: row.id, outcome: 'Reject', note: '' }">{{ t('mall.reject') }}</ElButton>
          <ElButton type="primary" :disabled="busy" @click="draft = { id: row.id, outcome: 'Approve', note: '' }">{{ t('mall.approve') }}</ElButton>
        </div>
      </template>
    </article>
    <div class="bar">
      <ElButton v-if="page > 1" :disabled="busy" @click="load(page - 1)">{{ t('mall.previous') }}</ElButton>
      <ElButton v-if="rows.length === 20" :disabled="busy" @click="load(page + 1)">{{ t('mall.next') }}</ElButton>
    </div>
  </ElCard>
</template>

<style scoped>
.bar, .buttons { display: flex; align-items: center; flex-wrap: wrap; gap: 8px; }
.bar { justify-content: space-between; }
.buttons { margin: 14px 0; }
article { border-top: 1px solid var(--el-border-color-lighter); padding: 16px 0; overflow-wrap: anywhere; }
.text { white-space: pre-wrap; }
p { color: var(--el-text-color-regular); }
</style>
