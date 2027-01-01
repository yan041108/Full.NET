<script setup lang="ts">
import { onBeforeUnmount, ref, watch } from 'vue';
import { ElButton, ElCard, ElMessageBox, ElOption, ElSelect } from 'element-plus';
import { mergeCaseStates, type MergeCaseDetail, type MergeCasePage, type MergeCaseStatus } from '@fullnet/client-contracts';
import { getMergeCase, listMergeCases, reviewMergeCase } from '../api/growth-merge-cases';
import { usePermission } from '../auth/permission';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { showProblem, showSuccess } from '../feedback/fullNetMessage';

const { can } = usePermission();
const session = useSessionStore();
const { t } = useAdminI18n();
const status = ref<MergeCaseStatus>('Open');
const page = ref<MergeCasePage>();
const detail = ref<MergeCaseDetail>();
const cursor = ref<string>();
const busy = ref(false);
let epoch = 0;

async function run(task: (stamp: number) => Promise<void>) {
  if (busy.value || !can('growth.merge_cases.read')) return;
  const stamp = epoch;
  busy.value = true;
  try {
    await task(stamp);
  } catch (error) {
    if (stamp !== epoch) return;
    detail.value = undefined;
    showProblem(error, t('mergeCase.failed'));
  } finally {
    if (stamp === epoch) busy.value = false;
  }
}

async function refresh(stamp: number, after?: string) {
  detail.value = undefined;
  const previous = page.value?.productCode;
  page.value = undefined;
  const result = await listMergeCases(status.value, after);
  if (stamp !== epoch) return;
  if (after && previous && previous !== result.productCode) {
    cursor.value = undefined;
    throw new Error('growth.cases.changed');
  }
  cursor.value = after;
  page.value = result;
}

function load(after?: string) {
  void run(stamp => refresh(stamp, after));
}

watch(() => [status.value, session.currentUser?.tenantId, session.currentUser?.id, session.currentUser?.sessionId,
  can('growth.merge_cases.read'), can('growth.merge_cases.review')], () => {
  epoch++;
  busy.value = false;
  detail.value = undefined;
  cursor.value = undefined;
  page.value = undefined;
  load();
}, { immediate: true, flush: 'sync' });
onBeforeUnmount(() => { epoch++; });

function inspect(id: string) {
  const product = page.value?.productCode;
  if (!product) return;
  void run(async stamp => {
    detail.value = undefined;
    const result = await getMergeCase(id, product);
    if (stamp === epoch) detail.value = result;
  });
}

function review(selected: MergeCaseDetail) {
  const action = selected.action;
  if (action === 'Wait' || !can('growth.merge_cases.review')) return;
  void run(async stamp => {
    try { await ElMessageBox.confirm(t(`mergeCase.${action}Hint` as const), t('mergeCase.title')); }
    catch { return; }
    // 确认框存续期间可能切换会话。旧工单禁止在新身份下提交，失败也不能自动重试。
    if (stamp !== epoch || selected !== detail.value || !can('growth.merge_cases.review')) return;
    await reviewMergeCase(selected);
    if (stamp !== epoch) return;
    showSuccess(t('points.done'));
    await refresh(stamp);
  });
}
</script>

<template>
  <ElCard class="merge-cases">
    <template #header><strong>{{ t('mergeCase.title') }}</strong></template>
    <p>{{ t('mergeCase.hint') }}</p>
    <div class="bar">
      <ElSelect v-model="status" :aria-label="t('mergeCase.status')" :disabled="busy">
        <ElOption v-for="key in mergeCaseStates" :key="key" :value="key" :label="t(`mergeCase.${key}` as const)" />
      </ElSelect>
      <ElButton :loading="busy" @click="load(cursor)">{{ t('points.refresh') }}</ElButton>
      <strong v-if="page">{{ page.productCode }}</strong>
    </div>
    <section v-if="detail" aria-live="polite">
      <strong>{{ t(`mergeCase.${detail.item.status}` as const) }} · {{ detail.item.id }}</strong>
      <p v-if="detail.item.reviewerId">{{ t('mergeCase.reviewer') }} · {{ detail.item.reviewerId }} · {{ detail.item.reviewedAtUtc }}</p>
      <ol>
        <li v-for="claim in detail.claims" :key="claim.rewardId">
          <div>{{ t('mergeCase.program') }} · {{ claim.programId }}</div>
          <div>{{ t('mergeCase.reward') }} · {{ claim.rewardId }}</div>
          {{ claim.activityDate }} · {{ t('recovery.state') }} {{ t(`recovery.${claim.status}` as const) }}
          · {{ t('recovery.points') }} {{ claim.pointsStatus ? t(`recovery.${claim.pointsStatus}` as const) : t('recovery.none') }}
          <b v-if="!claim.aligned"> · {{ t('mergeCase.unaligned') }}</b>
        </li>
      </ol>
      <p v-if="detail.action === 'Wait' && detail.item.status === 'Open'">{{ t('mergeCase.wait') }}</p>
      <ElButton v-else-if="detail.action !== 'Wait' && can('growth.merge_cases.review')" :disabled="busy"
        :type="detail.action === 'Retain' ? 'primary' : 'warning'" @click="review(detail)">
        {{ t(`mergeCase.${detail.action}` as const) }}
      </ElButton>
    </section>
    <p v-if="page && !page.items.length" role="status">{{ t('mergeCase.empty') }}</p>
    <article v-for="item in page?.items" :key="item.id" class="bar">
      <div><strong>{{ item.claimCount }} {{ t('mergeCase.claims') }}</strong> · {{ item.createdAtUtc }}<br>{{ item.id }}</div>
      <ElButton :disabled="busy" @click="inspect(item.id)">{{ t('mergeCase.inspect') }}</ElButton>
    </article>
    <ElButton v-if="cursor" :disabled="busy" @click="load()">{{ t('recovery.first') }}</ElButton>
    <ElButton v-if="page?.nextAfter" :disabled="busy" @click="load(page.nextAfter)">{{ t('recovery.next') }}</ElButton>
  </ElCard>
</template>

<style scoped>
.merge-cases { overflow-wrap: anywhere; }
.bar { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
.bar .el-select { width: 180px; max-width: 100%; }
article { justify-content: space-between; border-top: 1px solid var(--el-border-color-lighter); padding: 12px 0; }
section { margin: 16px 0; padding: 16px; background: var(--el-fill-color-light); border-radius: 8px; }
li { margin-block: 10px; }
ol { padding-inline-start: 20px; }
</style>
