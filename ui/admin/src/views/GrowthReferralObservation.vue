<script setup lang="ts">
import { onBeforeUnmount, ref, watch } from 'vue';
import { ElButton } from 'element-plus';
import type { ReferralObservationDetail } from '@fullnet/client-contracts';
import { getReferralObservation } from '../api/growth-referral-observations';
import { usePermission } from '../auth/permission';
import { useSessionStore } from '../auth/session';
import { showProblem } from '../feedback/fullNetMessage';
import { useAdminI18n } from '../i18n/adminI18n';

const props = defineProps<{ bindingId: string }>();
const { t } = useAdminI18n();
const { can } = usePermission();
const session = useSessionStore();
const detail = ref<ReferralObservationDetail>();
const busy = ref(false);
const permission = 'growth.referral_observations.read';
let revision = 0;

async function refresh() {
  if (busy.value || !can(permission)) return;
  const current = revision;
  busy.value = true;
  try {
    const value = await getReferralObservation(props.bindingId);
    if (current === revision) detail.value = value;
  } catch (error) {
    if (current === revision) showProblem(error, t('referralObservation.failed'));
  } finally {
    if (current === revision) busy.value = false;
  }
}

watch(() => [props.bindingId, session.currentUser?.id, session.currentUser?.tenantId, session.currentUser?.sessionId, can(permission)],
  () => {
    revision++;
    detail.value = undefined;
    busy.value = false;
    void refresh();
  }, { immediate: true, flush: 'sync' });
onBeforeUnmount(() => { revision++; });
</script>

<template>
  <section class="referral-observation">
    <header>
      <strong>{{ t('referralObservation.title') }}</strong>
      <ElButton size="small" :loading="busy" @click="refresh">{{ t('referralObservation.refresh') }}</ElButton>
    </header>
    <dl v-if="detail" aria-live="polite">
      <dt>{{ t('referralObservation.status') }}</dt><dd>{{ t(`referralObservation.${detail.status}`) }}</dd>
      <dt>{{ t('referralObservation.activeDays') }}</dt><dd>{{ detail.activeDays }}</dd>
      <template v-if="detail.milestones.length">
        <dt>{{ t('referralObservation.milestones') }}</dt>
        <dd>{{ detail.milestones.map(kind => t(`referralObservation.${kind}`)).join(' · ') }}</dd>
      </template>
      <dt>{{ t('referralObservation.inviter') }}</dt><dd>{{ detail.inviterCandidatePoints }}</dd>
      <dt>{{ t('referralObservation.recipient') }}</dt><dd>{{ detail.recipientCandidatePoints }}</dd>
      <template v-if="detail.installments && !detail.settlement">
        <dt>{{ t('referralObservation.inviterInstallment') }}</dt><dd>{{ detail.installments.inviterIssued }}</dd>
        <dt>{{ t('referralObservation.recipientInstallment') }}</dt><dd>{{ detail.installments.recipientIssued }}</dd>
      </template>
      <template v-if="detail.settlement">
        <dt>{{ t('referralObservation.inviterIssued') }}</dt><dd>{{ detail.settlement.inviterIssued }}</dd>
        <dt>{{ t('referralObservation.recipientIssued') }}</dt><dd>{{ detail.settlement.recipientIssued }}</dd>
        <dt>{{ t('referralObservation.inviterReleased') }}</dt><dd>{{ detail.settlement.inviterReleased }}</dd>
        <dt>{{ t('referralObservation.recipientReleased') }}</dt><dd>{{ detail.settlement.recipientReleased }}</dd>
        <dt>{{ t('referralObservation.settledAt') }}</dt><dd>{{ detail.settlement.settledAtUtc }}</dd>
      </template>
      <dt>{{ t('referralObservation.observeUntil') }}</dt><dd>{{ detail.observeUntilUtc }}</dd>
      <dt>{{ t('referralObservation.graceUntil') }}</dt><dd>{{ detail.graceUntilUtc }}</dd>
      <template v-if="detail.verifiedAtUtc">
        <dt>{{ t('referralObservation.verifiedAt') }}</dt><dd>{{ detail.verifiedAtUtc }}</dd>
      </template>
    </dl>
  </section>
</template>

<style scoped>
.referral-observation { border-top: 1px solid var(--el-border-color-light); padding-top: 12px; }
header { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: 8px; }
dl { display: grid; grid-template-columns: max-content minmax(0, 1fr); gap: 6px 12px; }
dd { margin: 0; overflow-wrap: anywhere; }
</style>
