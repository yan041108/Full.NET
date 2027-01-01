<script setup lang="ts">
import { onBeforeUnmount, ref, watch } from 'vue';
import { ElButton, ElInput } from 'element-plus';
import { isPointsAmount, type ReferralAppealDetail, type ReferralAppealFundDetail, type ReferralBudgetDetail,
  type ReferralReviewDetail } from '@fullnet/client-contracts';
import { decideReferralAppeal, decideReferralReview, flagReferralReview, getReferralAppeal, getReferralReview,
  type ReferralDecision } from '../api/growth-referral-cases';
import { referralAppealFund } from '../api/points-referral-appeal-funds';
import { usePermission } from '../auth/permission';
import { useSessionStore } from '../auth/session';
import { showProblem } from '../feedback/fullNetMessage';
import { useAdminI18n } from '../i18n/adminI18n';

const props = defineProps<{ budget: ReferralBudgetDetail }>();
const { can } = usePermission();
const { t } = useAdminI18n();
const session = useSessionStore();
const perms = {
  review: 'growth.referral_reviews.read', flag: 'growth.referral_reviews.flag', reviewDecision: 'growth.referral_reviews.decide',
  appeal: 'growth.referral_appeals.read', appealDecision: 'growth.referral_appeals.decide',
  fund: 'points.referral_appeal_funds.read', increase: 'points.referral_appeal_funds.increase',
};
const review = ref<ReferralReviewDetail>();
const appeal = ref<ReferralAppealDetail>();
const fund = ref<ReferralAppealFundDetail>();
const reviewNote = ref('');
const appealNote = ref('');
const limit = ref('');
const busy = ref(false);
let revision = 0;

async function run(action: () => Promise<() => void>) {
  if (busy.value) return;
  const current = revision;
  busy.value = true;
  try {
    const update = await action();
    if (current === revision) update();
  } catch (error) {
    if (current === revision) showProblem(error, t('referralCase.failed'));
  } finally {
    if (current === revision) busy.value = false;
  }
}

function refresh() {
  const { id, programId, campaignId } = props.budget;
  void run(async () => {
    const jobs: Promise<() => void>[] = [];
    if (can(perms.review)) jobs.push(getReferralReview(id).then(x => () => { review.value = x; }));
    if (can(perms.appeal)) jobs.push(getReferralAppeal(id).then(x => () => { appeal.value = x; }));
    if (can(perms.fund)) jobs.push(referralAppealFund(programId, campaignId).then(x => () => { fund.value = x; }));
    const outcomes = await Promise.allSettled(jobs);
    return () => {
      for (const item of outcomes) {
        if (item.status === 'fulfilled') item.value();
        else showProblem(item.reason, t('referralCase.failed'));
      }
    };
  });
}

function mark() {
  const note = reviewNote.value.trim();
  if (!can(perms.flag) || !note || review.value?.status !== 'Open') return;
  void run(async () => {
    const result = await flagReferralReview(props.budget.id, note);
    return () => { review.value = result; reviewNote.value = ''; };
  });
}

function reviewDecision(outcome: ReferralDecision) {
  const note = reviewNote.value.trim();
  if (!can(perms.reviewDecision) || !note || !['Pending', 'Overdue'].includes(review.value?.status ?? '')) return;
  void run(async () => {
    const result = await decideReferralReview(props.budget.id, outcome, note);
    return () => { review.value = result; reviewNote.value = ''; };
  });
}

function appealDecision(outcome: ReferralDecision) {
  const item = appeal.value;
  const note = appealNote.value.trim();
  if (!can(perms.appealDecision) || item?.status !== 'Pending' || !note) return;
  void run(async () => {
    const result = await decideReferralAppeal(item.id, item.bindingId, outcome, note);
    return () => { appeal.value = result; appealNote.value = ''; };
  });
}

function increase() {
  const amount = limit.value.trim();
  if (!can(perms.increase) || !isPointsAmount(amount) || amount === '0') return;
  void run(async () => {
    const result = await referralAppealFund(props.budget.programId, props.budget.campaignId, amount);
    return () => { fund.value = result; limit.value = ''; };
  });
}

function clear() {
  revision++;
  busy.value = false;
  review.value = appeal.value = fund.value = undefined;
  reviewNote.value = appealNote.value = limit.value = '';
}
watch(() => [props.budget.id, session.currentUser?.sessionId, session.currentUser?.tenantId, session.currentUser?.id,
  ...Object.values(perms).map(can)], () => { clear(); refresh(); }, { immediate: true, flush: 'sync' });
onBeforeUnmount(clear);
</script>

<template>
  <section v-if="can(perms.review) || can(perms.appeal) || can(perms.fund)" class="referral-cases">
    <div class="case-actions">
      <strong>{{ t('referralCase.title') }}</strong>
      <ElButton size="small" :loading="busy" @click="refresh">{{ t('referralCase.refresh') }}</ElButton>
    </div>
    <div v-if="can(perms.review) && review" class="case-item">
      <strong>{{ t('referralCase.review') }}</strong>
      <span>{{ t(`referralCase.status.${review.status}`) }} · {{ t('referralCase.reviewDue') }} {{ review.reviewDueAtUtc }}</span>
      <span v-if="review.reason">{{ review.reason }}</span>
      <span v-if="review.note">{{ review.note }}</span>
      <form v-if="(can(perms.flag) && review.status === 'Open' && budget.status === 'Reserved')
        || (can(perms.reviewDecision) && ['Pending', 'Overdue'].includes(review.status))" class="case-item" @submit.prevent>
        <ElInput v-model="reviewNote" :aria-label="t('referralCase.note')" :placeholder="t('referralCase.note')"
          maxlength="240" :disabled="busy" />
        <div class="case-actions">
          <ElButton v-if="review.status === 'Open'" :disabled="busy || !reviewNote.trim()" @click="mark">{{ t('referralCase.flag') }}</ElButton>
          <template v-else>
            <ElButton :disabled="busy || !reviewNote.trim()" @click="reviewDecision('Approve')">{{ t('referralCase.approve') }}</ElButton>
            <ElButton :disabled="busy || !reviewNote.trim()" @click="reviewDecision('Reject')">{{ t('referralCase.reject') }}</ElButton>
          </template>
        </div>
      </form>
    </div>
    <div v-if="can(perms.appeal)" class="case-item">
      <strong>{{ t('referralCase.appeal') }}</strong>
      <template v-if="appeal">
        <span>{{ t(`referralCase.status.${appeal.status}`) }}</span>
        <span>{{ appeal.reason }}</span>
        <span v-if="appeal.note">{{ appeal.note }}</span>
        <span v-if="appeal.paidAtUtc">{{ t('referralCase.paidAmounts', { inviter: appeal.inviterSupplement, recipient: appeal.recipientSupplement }) }}</span>
        <form v-if="can(perms.appealDecision) && appeal.status === 'Pending'" class="case-item" @submit.prevent>
          <ElInput v-model="appealNote" :aria-label="t('referralCase.note')" :placeholder="t('referralCase.note')"
            maxlength="240" :disabled="busy" />
          <div class="case-actions">
            <ElButton :disabled="busy || !appealNote.trim()" @click="appealDecision('Approve')">{{ t('referralCase.approve') }}</ElButton>
            <ElButton :disabled="busy || !appealNote.trim()" @click="appealDecision('Reject')">{{ t('referralCase.reject') }}</ElButton>
          </div>
        </form>
      </template>
      <span v-else-if="!busy">{{ t('referralCase.noAppeal') }}</span>
    </div>
    <form v-if="can(perms.fund) && fund" class="case-item" @submit.prevent="increase">
      <strong>{{ t('referralCase.fund') }}</strong>
      <span>{{ t('referralCase.fundAmounts', { issued: fund.issued, limit: fund.budgetLimit, pending: fund.pendingCount }) }}</span>
      <span v-if="!fund.balanced">{{ t('referralCase.fundMismatch') }}</span>
      <div v-if="can(perms.increase)" class="case-actions">
        <ElInput v-model="limit" :aria-label="t('referralCase.newLimit')" :placeholder="t('referralCase.newLimit')" maxlength="19" :disabled="busy" />
        <ElButton native-type="submit" :disabled="busy || !isPointsAmount(limit.trim()) || limit.trim() === '0'">{{ t('referralCase.increase') }}</ElButton>
      </div>
    </form>
  </section>
</template>

<style scoped>
.referral-cases, .case-item { display: grid; gap: 8px; margin-top: 12px; }
.case-item { border-top: 1px solid var(--el-border-color); padding-top: 8px; overflow-wrap: anywhere; }
.case-actions { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; }
.case-actions .el-input { width: min(100%, 240px); }
.case-actions .el-button { margin: 0; }
</style>
