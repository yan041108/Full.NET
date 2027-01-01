<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue';
import { ElButton, ElCard, ElInput, ElMessageBox, ElOption, ElSelect } from 'element-plus';
import { isPointsId, rewardKinds, rewardStatuses, type RewardKind, type RewardPage,
  type RewardStatus, type RewardInspection } from '@fullnet/client-contracts';
import { listRewards, inspectReward, recoverReward } from '../api/growth-rewards';
import { usePermission } from '../auth/permission';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { showProblem, showSuccess } from '../feedback/fullNetMessage';

const props = defineProps<{ programId: string; historical?: boolean }>();
const session = useSessionStore();
const { can } = usePermission();
const { t } = useAdminI18n();
const kind = ref<RewardKind>('Checkin');
const status = ref<RewardStatus>('Submitted');
const page = ref<RewardPage>();
const detail = ref<RewardInspection>();
const before = ref<number>();
const readOnly = computed(() => props.historical || page.value?.historical || detail.value?.historical);
const search = ref('');
const cursor = ref<string>();
const busy = ref(false);
let epoch = 0;

async function run(work: (stamp: number) => Promise<void>) {
  if (busy.value || !can('growth.rewards.read')) return;
  const stamp = epoch;
  busy.value = true;
  try {
    await work(stamp);
  } catch (error) {
    if (epoch === stamp) {
      detail.value = undefined;
      showProblem(error, t('points.failed'));
    }
  } finally {
    if (epoch === stamp) busy.value = false;
  }
}

async function refresh(stamp: number, after?: string) {
  page.value = undefined;
  const result = await listRewards(props.programId, kind.value, status.value, after);
  if (epoch !== stamp) return;
  cursor.value = after;
  page.value = result;
}

function load(after?: string) {
  detail.value = undefined;
  void run(stamp => refresh(stamp, after));
}

watch(() => [props.programId, props.historical, session.currentUser?.tenantId, session.currentUser?.id,
  session.currentUser?.sessionId, can('growth.rewards.read'), can('growth.rewards.recover'), kind.value, status.value], () => {
  epoch++;
  busy.value = false;
  page.value = undefined;
  cursor.value = undefined;
  search.value = '';
  load();
}, { immediate: true, flush: 'sync' });
onBeforeUnmount(() => { epoch++; });

function inspect(id: string, beforeAttempt?: number) {
  if (!isPointsId(id)) return;
  void run(async stamp => {
    detail.value = undefined;
    const row = await inspectReward(props.programId, kind.value, id.toLowerCase(), beforeAttempt);
    if (stamp !== epoch) return;
    before.value = beforeAttempt;
    detail.value = row;
  });
}

function recover(item: RewardInspection) {
  if (readOnly.value || before.value || !can('growth.rewards.recover') || (item.decision !== 'Retry' && item.decision !== 'Sync')) return;
  void run(async stamp => {
    const hint = item.decision === 'Retry' ? t('recovery.retryHint') : t('recovery.syncHint');
    try { await ElMessageBox.confirm(hint, t('recovery.title')); }
    catch { return; }
    // 对话框打开期间可能切换会话或撤销授权，旧选择不能带入新范围。
    if (epoch !== stamp || readOnly.value || !can('growth.rewards.recover') || detail.value !== item) return;
    await recoverReward(item);
    if (epoch !== stamp) return;
    detail.value = undefined;
    showSuccess(t('points.done'));
    await refresh(stamp, cursor.value);
    if (epoch !== stamp) return;
    const current = await inspectReward(props.programId, item.kind, item.reward.id);
    if (epoch === stamp) detail.value = current;
  });
}
</script>

<template>
  <ElCard v-if="can('growth.rewards.read')" class="reward-inspection">
    <template #header><strong>{{ t('recovery.title') }}</strong></template>
    <p v-if="readOnly" role="status">{{ t('recovery.readOnly') }}</p>
    <div class="filters">
      <ElSelect v-model="kind" :aria-label="t('recovery.kind')" :disabled="busy">
        <ElOption v-for="key in rewardKinds" :key="key" :value="key" :label="t(`points.${key}` as const)" />
      </ElSelect>
      <ElSelect v-model="status" :aria-label="t('recovery.state')" :disabled="busy">
        <ElOption v-for="key in rewardStatuses" :key="key" :value="key" :label="t(`recovery.${key}` as const)" />
      </ElSelect>
      <ElButton :loading="busy" @click="load(cursor)">{{ t('points.refresh') }}</ElButton>
    </div>
    <form class="filters" @submit.prevent="inspect(search)">
      <ElInput v-model.trim="search" :placeholder="t('recovery.id')" :aria-label="t('recovery.id')" :disabled="busy" clearable />
      <ElButton native-type="submit" :disabled="busy || !isPointsId(search)">{{ t('recovery.lookup') }}</ElButton>
    </form>
    <section v-if="detail" aria-live="polite">
      <strong>{{ t(`points.${detail.kind}` as const) }} · {{ detail.reward.id }}</strong>
      <p>{{ t('recovery.date') }} {{ detail.reward.activityDate }} · {{ detail.reward.amount }} {{ t('recovery.amount') }}</p>
      <p>{{ t('recovery.state') }} · {{ t(`recovery.${detail.status}` as const) }}</p>
      <p>{{ t('recovery.points') }} · {{ detail.pointsStatus ? t(`recovery.${detail.pointsStatus}` as const) : t('recovery.none') }} {{ detail.grantId }}</p>
      <div v-if="detail.history.length || before" class="history">
        <strong>{{ t('recovery.history') }} · {{ detail.attemptNo }}</strong>
        <ol>
          <li v-for="step in detail.history" :key="step.attemptNo">
            <b>#{{ step.attemptNo }} · {{ t(`recovery.${step.actionCode}` as const) }}</b>
            {{ t(`recovery.${step.previousStatus}` as const) }} → {{ t(`recovery.${step.nextStatus}` as const) }}
            <div>{{ new Date(step.createdAtUtc).toISOString() }} · {{ step.operatorId }}</div>
            <code v-if="step.grantId">{{ t('recovery.points') }} · {{ step.grantId }}</code>
          </li>
        </ol>
        <ElButton v-if="before" :disabled="busy" @click="inspect(detail.reward.id)">{{ t('recovery.recent') }}</ElButton>
        <ElButton v-if="detail.nextBefore" :disabled="busy" @click="inspect(detail.reward.id, detail.nextBefore)">{{ t('recovery.older') }}</ElButton>
      </div>
      <template v-if="!readOnly && !before && (detail.decision === 'Sync' || detail.decision === 'Retry')">
        <ElButton v-if="can('growth.rewards.recover')" type="primary" :disabled="busy" @click="recover(detail)">
          {{ t(`recovery.${detail.decision}` as const) }}
        </ElButton>
        <span v-else>{{ t(`recovery.${detail.decision}` as const) }}</span>
      </template>
      <strong v-else-if="detail.decision !== 'Sync' && detail.decision !== 'Retry'">{{ t(`recovery.${detail.decision}` as const) }}</strong>
    </section>
    <template v-if="page">
      <p v-if="!page.items.length">{{ t('recovery.empty') }}</p>
      <article v-for="item in page.items" :key="item.id">
        <span>{{ item.activityDate }} · {{ item.amount }} {{ t('recovery.amount') }}</span>
        <code>{{ item.id }}</code>
        <ElButton :disabled="busy" @click="inspect(item.id)">{{ t('recovery.lookup') }}</ElButton>
      </article>
      <ElButton v-if="cursor" :disabled="busy" @click="load()">{{ t('recovery.first') }}</ElButton>
      <ElButton v-if="page.nextAfter" :disabled="busy" @click="load(page.nextAfter)">{{ t('recovery.next') }}</ElButton>
    </template>
  </ElCard>
</template>

<style scoped>
.filters, article { display: flex; align-items: center; flex-wrap: wrap; gap: 10px; margin-bottom: 12px; }
.history { margin: 16px 0; }
.history ol { padding: 0; list-style: none; max-height: 340px; overflow: auto; }
.history li { padding: 10px 0; border-top: 1px solid var(--el-border-color-lighter); }
.history li div { color: var(--el-text-color-secondary); font-size: 13px; }
.filters .el-select { width: 180px; }
.filters .el-input { max-width: 380px; }
article, section { overflow-wrap: anywhere; padding: 12px 0; border-top: 1px solid var(--el-border-color-lighter); }
article code { flex: 1; min-width: 150px; }
section { padding: 16px; background: var(--el-fill-color-light); border-radius: 6px; }
</style>
