<script setup lang="ts">
import { onBeforeUnmount, ref, watch } from 'vue';
import { ElButton, ElCard, ElInput, ElTag } from 'element-plus';
import { isPointsId, type MallInspection, type MallOrder } from '@fullnet/client-contracts';
import { inspectOrder, retryOrder, unsettledOrders } from '../api/mall';
import { usePermission } from '../auth/permission';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';

const { can } = usePermission();
const { t } = useAdminI18n();
const session = useSessionStore();
const rows = ref<MallOrder[]>([]);
const page = ref(1);
const query = ref('');
const state = ref<MallInspection>();
const reason = ref('');
const busy = ref(false);
let epoch = 0;

async function run(action: (stamp: number) => Promise<void>) {
  if (busy.value || !can('mall.orders.inspect')) return;
  const stamp = epoch;
  busy.value = true;
  try { await action(stamp); }
  catch (error) { if (stamp === epoch) showProblem(error, t('points.failed')); }
  finally { if (stamp === epoch) busy.value = false; }
}

function load(index: number) {
  void run(async stamp => {
    const list = await unsettledOrders(index);
    if (stamp === epoch) { rows.value = list; page.value = index; }
  });
}

function inspect(id: string) {
  if (!isPointsId(id)) return showWarning(t('mall.badId'));
  void run(async stamp => {
    state.value = undefined;
    query.value = id;
    reason.value = '';
    const result = await inspectOrder(id);
    if (stamp === epoch) state.value = result;
  });
}

function retry() {
  const current = state.value;
  const text = reason.value.trim();
  if (current?.decision !== 'Retry' || !text || !can('mall.orders.recover')) return;
  void run(async stamp => {
    // 回执丢失时保留旧快照与原因，重试仍使用同一序号。明确受理后才刷新。
    await retryOrder(current, text);
    if (stamp !== epoch) return;
    showSuccess(t('mall.queued'));
    reason.value = '';
    state.value = undefined;
    const updated = await inspectOrder(current.order.id);
    if (stamp === epoch) state.value = updated;
  });
}

watch(() => [session.currentUser?.tenantId, session.currentUser?.sessionId,
  can('mall.orders.inspect'), can('mall.orders.recover')], () => {
  epoch++;
  busy.value = false;
  page.value = 1;
  state.value = undefined;
  rows.value = [];
  query.value = reason.value = '';
  load(1);
}, { immediate: true, flush: 'sync' });
onBeforeUnmount(() => { epoch++; });
</script>

<template>
  <ElCard class="mall-recovery">
    <template #header>
      <div class="bar">
        <strong>{{ t('mall.recovery') }}</strong>
        <ElButton :loading="busy" @click="load(page)">{{ t('mall.reloadOrders') }}</ElButton>
      </div>
    </template>
    <form class="bar" @submit.prevent="inspect(query.trim())">
      <ElInput v-model="query" :disabled="busy" :aria-label="t('mall.order')" :placeholder="t('mall.orderSearch')"
        maxlength="36" clearable @input="state = undefined" />
      <ElButton native-type="submit" :disabled="busy || !query.trim()">{{ t('mall.inspect') }}</ElButton>
    </form>
    <section v-if="state">
      <strong>{{ state.order.title }} · {{ state.order.price }} {{ t('mall.price') }}</strong>
      <p>{{ t('mall.order') }} {{ state.order.id }}</p>
      <div class="bar">
        <ElTag>{{ t('mall.orderState') }} · {{ t(`mall.state.${state.order.status}` as const) }}</ElTag>
        <ElTag type="info">{{ t('mall.ledgerState') }} · {{ t(`mall.ledger.${state.pointsStatus}` as const) }}</ElTag>
      </div>
      <p>{{ t(`mall.decision.${state.decision}` as const) }}
        <span v-if="state.decision === 'Waiting'">{{ state.retryAfterUtc }}</span>
      </p>
      <div v-if="state.decision === 'Retry' && can('mall.orders.recover')">
        <ElInput v-model="reason" type="textarea" :disabled="busy" :rows="2" show-word-limit maxlength="240"
          :placeholder="t('mall.retryReason')" :aria-label="t('mall.retryReason')" />
        <ElButton type="primary" :loading="busy" :disabled="!reason.trim()" @click="retry">{{ t('mall.retry') }}</ElButton>
      </div>
      <div v-if="state.history.length">
        <h4>{{ t('mall.retryHistory') }}</h4>
        <article v-for="step in state.history" :key="step.attemptNo">
          <strong>#{{ step.attemptNo }} · {{ t(`mall.state.${step.orderStatus}` as const) }} · {{ t(`mall.ledger.${step.pointsStatus}` as const) }}</strong>
          <p>{{ step.createdAtUtc }} · {{ t('mall.operator') }} {{ step.actorId }}</p>
          <span>{{ step.reason }}</span>
        </article>
      </div>
    </section>
    <p>{{ t('mall.pendingHint') }}</p>
    <p v-if="!busy && !rows.length">{{ t('mall.noPending') }}</p>
    <article v-for="row in rows" :key="row.id">
      <div class="bar">
        <strong>{{ row.title }} · {{ t(`mall.state.${row.status}` as const) }}</strong>
        <ElButton :disabled="busy" @click="inspect(row.id)">{{ t('mall.inspect') }}</ElButton>
      </div>
      <p>{{ row.createdAtUtc }} · {{ row.id }}</p>
    </article>
    <div class="bar">
      <ElButton v-if="page > 1" :disabled="busy" @click="load(page - 1)">{{ t('mall.previous') }}</ElButton>
      <ElButton v-if="rows.length === 20" :disabled="busy" @click="load(page + 1)">{{ t('mall.next') }}</ElButton>
    </div>
  </ElCard>
</template>

<style scoped>
.mall-recovery { overflow-wrap: anywhere; }
.bar { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 10px; }
form .el-input { flex: 1 1 280px; min-width: 0; }
section { background: var(--el-fill-color-light); margin-top: 16px; padding: 16px; border-radius: 8px; }
article { border-top: 1px solid var(--el-border-color-lighter); padding-top: 12px; }
p { color: var(--el-text-color-regular); }
.el-textarea { margin-bottom: 12px; }
</style>
