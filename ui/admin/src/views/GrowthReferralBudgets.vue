<script setup lang="ts">
import { onBeforeUnmount, ref, watch } from 'vue';
import { ElButton, ElCard, ElInput } from 'element-plus';
import { isPointsId, type ReferralBudgetDetail } from '@fullnet/client-contracts';
import { getReferralBudget } from '../api/growth-referral-budgets';
import GrowthReferralObservation from './GrowthReferralObservation.vue';
import GrowthReferralCases from './GrowthReferralCases.vue';
import { usePermission } from '../auth/permission';
import { useSessionStore } from '../auth/session';
import { showProblem } from '../feedback/fullNetMessage';
import { useAdminI18n } from '../i18n/adminI18n';

const session = useSessionStore();
const { can } = usePermission();
const { t } = useAdminI18n();
const id = ref('');
const budget = ref<ReferralBudgetDetail>();
const busy = ref(false);
const permission = 'growth.referral_budgets.read';
let revision = 0;

async function lookup() {
  const key = id.value.trim().toLowerCase();
  if (busy.value || !isPointsId(key) || !can(permission)) return;
  const requestRevision = revision;
  budget.value = undefined;
  busy.value = true;
  try {
    const result = await getReferralBudget(key);
    if (requestRevision === revision) budget.value = result;
  } catch (error) {
    if (requestRevision === revision) showProblem(error, t('referralBudget.failed'));
  } finally {
    if (requestRevision === revision) busy.value = false;
  }
}

// 账号、租户、会话或权限变化后清除查询输入和旧回执。
watch(() => [session.currentUser?.id, session.currentUser?.tenantId, session.currentUser?.sessionId, can(permission)], () => {
  revision++;
  id.value = '';
  budget.value = undefined;
  busy.value = false;
}, { flush: 'sync' });
watch(id, () => { budget.value = undefined; });
onBeforeUnmount(() => { revision++; });
</script>

<template>
  <ElCard class="referral-budget">
    <template #header><strong>{{ t('referralBudget.title') }}</strong></template>
    <form class="referral-budget-lookup" @submit.prevent="lookup">
      <ElInput v-model="id" :aria-label="t('referralBudget.binding')" :placeholder="t('referralBudget.binding')"
        maxlength="36" :disabled="busy" />
      <ElButton native-type="submit" type="primary" :loading="busy" :disabled="!isPointsId(id.trim())">
        {{ t('referralBudget.lookup') }}
      </ElButton>
    </form>
    <dl v-if="budget" class="referral-budget-details" aria-live="polite">
      <dt>{{ t('referralBudget.status') }}</dt><dd>{{ t(`referralBudget.${budget.status}`) }}</dd>
      <dt>{{ t('referralBudget.program') }}</dt><dd>{{ budget.programId }}</dd>
      <dt>{{ t('referralBudget.campaign') }}</dt><dd>{{ budget.campaignId }}</dd>
      <dt>{{ t('referralBudget.inviter') }}</dt><dd>{{ budget.inviterPoints }}</dd>
      <dt>{{ t('referralBudget.recipient') }}</dt><dd>{{ budget.recipientPoints }}</dd>
      <dt>{{ t('referralBudget.holdUntil') }}</dt><dd>{{ budget.holdUntilUtc }}</dd>
    </dl>
    <GrowthReferralObservation v-if="budget && can('growth.referral_observations.read')" :binding-id="budget.id" />
    <GrowthReferralCases v-if="budget" :budget="budget" />
  </ElCard>
</template>

<style scoped>
.referral-budget { overflow-wrap: anywhere; }
.referral-budget-lookup { display: flex; flex-wrap: wrap; gap: 8px; }
.referral-budget-lookup .el-input { width: min(100%, 360px); }
.referral-budget-details { display: grid; grid-template-columns: max-content minmax(0, 1fr); gap: 6px 12px; }
.referral-budget-details dd { margin: 0; }
</style>
