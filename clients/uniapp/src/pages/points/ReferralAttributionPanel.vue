<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { isMyReferralAttribution, isReferralSourceConfirmation, isReferralSourceReference,
  type MyReferralAttribution } from '@fullnet/client-contracts';
import { httpClient, identitySession } from '../../features/identity/application-session';
import ReferralObservationPanel from './ReferralObservationPanel.vue';

const { t } = useI18n();
const root = '/api/v1/growth/me';
const state = ref<MyReferralAttribution>();
const reference = ref('');
const busy = ref(false);
const failed = ref(false);
let active = true;

function clear() {
  active = false;
  state.value = undefined;
  reference.value = '';
}
const unsubscribe = identitySession.subscribe(clear);
onBeforeUnmount(() => { clear(); unsubscribe(); });

async function run(action: () => Promise<void>) {
  if (!active || busy.value || !identitySession.can('growth.referrals.read_self')) return;
  busy.value = true;
  failed.value = false;
  try { await action(); }
  catch { if (active) failed.value = true; }
  finally { busy.value = false; }
}

async function read() {
  const value = await httpClient.request<unknown>({ path: root + '/referrals' });
  if (!isMyReferralAttribution(value)) throw new TypeError('growth.referral.invalid');
  if (active) state.value = value;
}
function refresh() { void run(read); }
onMounted(refresh);

function confirm() {
  const submitted = reference.value.trim();
  if (!isReferralSourceReference(submitted) || state.value?.status !== 'Open'
    || !identitySession.can('growth.referrals.confirm')) return;
  void run(async () => {
    const result = await httpClient.request<unknown>({
      path: root + '/referral-sources/confirmations', method: 'POST', data: { reference: submitted }
    });
    if (!isReferralSourceConfirmation(result)) throw new TypeError('growth.referral.invalid');
    // 已确认后刷新服务端的真实数量。未获回执时保留引用供幂等重试。
    if (active) { reference.value = ''; await read(); }
  });
}

function bind() {
  if (state.value?.status !== 'Open' || !state.value.confirmedSources || !identitySession.can('growth.referrals.confirm')) return;
  void run(async () => {
    const result = await httpClient.request<unknown>({ path: root + '/referral-bindings', method: 'POST' });
    if (!isMyReferralAttribution(result) || result.status !== 'Attributed')
      throw new TypeError('growth.referral.invalid');
    if (active) { state.value = result; reference.value = ''; }
  });
}
</script>

<template>
  <view class="referral-attribution">
    <view class="attribution-heading">
      <text>{{ t('attribution.title') }}</text>
      <button size="mini" :disabled="busy" @click="refresh">{{ t('points.retry') }}</button>
    </view>
    <text v-if="state">{{ t('attribution.' + state.status) }}</text>
    <text v-if="state?.status === 'Attributed'" class="attribution-detail">
      {{ t('referrals.channel', { number: state.channelNo }) }} · {{ state.boundAtUtc }}
    </text>
    <view v-if="state?.status === 'Attributed' && state.budgetStatus !== 'NotOffered'" class="attribution-detail">
      <text>{{ t('attribution.budget.' + state.budgetStatus) }}</text>
      <text class="attribution-detail" :selectable="true">{{ t('attribution.binding') }} {{ state.bindingId }}</text>
    </view>
    <ReferralObservationPanel v-if="state?.status === 'Attributed' && state.bindingId && state.budgetStatus !== 'NotOffered'"
      :binding-id="state.bindingId" />
    <view v-if="state?.status === 'Open' && identitySession.can('growth.referrals.confirm')" class="attribution-form">
      <input v-model="reference" maxlength="40" :disabled="busy" :placeholder="t('attribution.reference')" />
      <button size="mini" :loading="busy" :disabled="busy || !isReferralSourceReference(reference.trim())" @click="confirm">
        {{ t('attribution.confirm') }}
      </button>
      <text>{{ t('attribution.count', { count: state.confirmedSources }) }}</text>
      <text v-if="state.confirmedSources" class="attribution-detail">{{ t('attribution.hint') }}</text>
      <button v-if="state.confirmedSources" size="mini" :disabled="busy" @click="bind">{{ t('attribution.bind') }}</button>
    </view>
    <text v-if="failed">{{ t('attribution.failed') }}</text>
  </view>
</template>

<style scoped>
.referral-attribution { margin-top: 28rpx; padding: 28rpx; border-radius: 24rpx; background: #f4f7fc; color: #24374f; }
.attribution-heading { display: flex; justify-content: space-between; align-items: center; margin-bottom: 12rpx; font-weight: 600; }
.attribution-form { display: flex; flex-direction: column; gap: 12rpx; margin-top: 12rpx; }
.attribution-form input { padding: 12rpx; background: white; border-radius: 8rpx; }
.attribution-detail { display: block; font-size: 24rpx; overflow-wrap: anywhere; }
button { margin: 0; }
</style>
