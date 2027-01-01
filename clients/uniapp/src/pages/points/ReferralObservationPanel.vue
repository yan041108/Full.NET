<script setup lang="ts">
import { onBeforeUnmount, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { isReferralObservationDetail, type ReferralObservationDetail } from '@fullnet/client-contracts';
import { httpClient, identitySession } from '../../features/identity/application-session';
import ReferralAppealPanel from './ReferralAppealPanel.vue';

const props = defineProps<{ bindingId: string }>();
const { t } = useI18n();
const detail = ref<ReferralObservationDetail>();
const busy = ref(false);
const failed = ref(false);
let revision = 0;

function clear() {
  revision++;
  detail.value = undefined;
  busy.value = false;
  failed.value = false;
}

async function refresh() {
  if (busy.value || !identitySession.can('growth.referrals.read_self')) return;
  const current = revision;
  const id = props.bindingId;
  busy.value = true;
  failed.value = false;
  try {
    const value = await httpClient.request<unknown>({ path: '/api/v1/growth/me/referral-observations/' + encodeURIComponent(id) });
    if (!isReferralObservationDetail(value) || value.bindingId !== id) throw new TypeError('growth.referral_observation.invalid');
    if (current === revision) detail.value = value;
  } catch {
    if (current === revision) failed.value = true;
  } finally {
    if (current === revision) busy.value = false;
  }
}

watch(() => props.bindingId, () => { clear(); void refresh(); }, { immediate: true, flush: 'sync' });
const unsubscribe = identitySession.subscribe(clear);
onBeforeUnmount(() => { clear(); unsubscribe(); });
</script>

<template>
  <view class="referral-observation">
    <view class="observation-heading">
      <text>{{ t('referralObservation.title') }}</text>
      <button size="mini" :disabled="busy" @click="refresh">{{ t('referralObservation.refresh') }}</button>
    </view>
    <view v-if="detail" class="observation-body">
      <text>{{ t('referralObservation.' + detail.status) }}</text>
      <text v-if="detail.reviewStatus">{{ t('referralObservation.review' + detail.reviewStatus) }}</text>
      <text>{{ t('referralObservation.activeDays', { count: detail.activeDays }) }}</text>
      <text v-if="detail.milestones.length">{{ detail.milestones.map(kind => t('referralObservation.' + kind)).join(' · ') }}</text>
      <text>{{ t('referralObservation.recipient', { points: detail.recipientCandidatePoints }) }}</text>
      <text v-if="detail.installments && !detail.settlement">
        {{ t('referralObservation.installmentIssued', { points: detail.installments.recipientIssued }) }}
      </text>
      <template v-if="detail.settlement">
        <text>{{ t('referralObservation.recipientIssued', { points: detail.settlement.recipientIssued }) }}</text>
        <text>{{ t('referralObservation.recipientReleased', { points: detail.settlement.recipientReleased }) }}</text>
      </template>
      <text>{{ t('referralObservation.observeUntil') }} {{ detail.observeUntilUtc }}</text>
      <text>{{ t('referralObservation.graceUntil') }} {{ detail.graceUntilUtc }}</text>
      <ReferralAppealPanel v-if="detail.settlement" :binding-id="bindingId" />
    </view>
    <text v-if="failed">{{ t('referralObservation.failed') }}</text>
  </view>
</template>

<style scoped>
.referral-observation { margin-top: 14rpx; border-top: 1px solid #d8e3f2; padding-top: 12rpx; }
.observation-heading { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: 10rpx; font-weight: 600; }
.observation-body { display: flex; flex-direction: column; gap: 8rpx; margin-top: 8rpx; font-size: 24rpx; overflow-wrap: anywhere; }
button { margin: 0; }
</style>
