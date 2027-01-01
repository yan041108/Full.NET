<script setup lang="ts">
import { onBeforeUnmount, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { isReferralAppealDetail, type ReferralAppealDetail } from '@fullnet/client-contracts';
import { HttpProblem } from '../../api/problem-details';
import { httpClient, identitySession } from '../../features/identity/application-session';

const props = defineProps<{ bindingId: string }>();
const { t } = useI18n();
const appeal = ref<ReferralAppealDetail>();
const reason = ref('');
const checked = ref(false);
const busy = ref(false);
const failed = ref(false);
let revision = 0;

function clear() {
  revision++;
  appeal.value = undefined;
  reason.value = '';
  checked.value = busy.value = failed.value = false;
}

async function run(submit: boolean) {
  const note = reason.value.trim();
  if (busy.value || !identitySession.can('growth.referrals.read_self')
    || (submit && (!note || !identitySession.can('growth.referral_appeals.create')))) return;
  const id = props.bindingId;
  const current = revision;
  busy.value = true;
  failed.value = false;
  try {
    const value = await httpClient.request<unknown>({
      path: '/api/v1/growth/me/referrals/' + encodeURIComponent(id) + '/appeal',
      ...(submit ? { method: 'POST', data: { reason: note } } : {})
    });
    if (!isReferralAppealDetail(value) || value.bindingId !== id) throw new TypeError('growth.referral_case.invalid');
    if (current === revision) { appeal.value = value; checked.value = true; reason.value = ''; }
  } catch (error) {
    if (current === revision) {
      if (!submit && error instanceof HttpProblem && error.status === 404) checked.value = true;
      else failed.value = true;
    }
  } finally {
    if (current === revision) busy.value = false;
  }
}

watch(() => props.bindingId, clear, { flush: 'sync' });
const unsubscribe = identitySession.subscribe(clear);
onBeforeUnmount(() => { clear(); unsubscribe(); });
</script>

<template>
  <view class="referral-appeal">
    <button size="mini" :disabled="busy" @click="run(false)">{{ t('referralAppeal.check') }}</button>
    <template v-if="appeal">
      <text>{{ t('referralAppeal.' + appeal.status) }}</text>
      <text v-if="appeal.note">{{ appeal.note }}</text>
      <text v-if="appeal.status === 'Paid'">{{ t('referralAppeal.paid', { points: appeal.recipientSupplement }) }}</text>
    </template>
    <template v-else-if="checked && identitySession.can('growth.referral_appeals.create')">
      <textarea v-model="reason" :placeholder="t('referralAppeal.note')" :aria-label="t('referralAppeal.note')" maxlength="240" />
      <button size="mini" :disabled="busy || !reason.trim()" @click="run(true)">{{ t('referralAppeal.submit') }}</button>
    </template>
    <text v-if="failed">{{ t('referralAppeal.failed') }}</text>
  </view>
</template>

<style scoped>
.referral-appeal { display: flex; flex-direction: column; gap: 8rpx; }
.referral-appeal button { align-self: flex-start; margin: 0; }
.referral-appeal textarea { width: 100%; min-height: 100rpx; }
</style>
