<script setup lang="ts">
import { onBeforeUnmount, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { isReferralChannelSummary, type ReferralChannelSummary, type ReferralPeriod } from '@fullnet/client-contracts';
import { httpClient, identitySession } from '../../features/identity/application-session';

const { t } = useI18n();
const summary = ref<ReferralChannelSummary>();
const periods = [7, 30] as const;
const days = ref<ReferralPeriod>(30);
const started = ref(false);
const busy = ref(false);
const failed = ref(false);
let active = true;

async function load(period: ReferralPeriod) {
  if (!active || busy.value || !identitySession.can('growth.referral_links.read')) return;
  started.value = true;
  days.value = period;
  summary.value = undefined;
  busy.value = true;
  failed.value = false;
  try {
    const value = await httpClient.request<unknown>({ path: '/api/v1/growth/me/referral-channels?days=' + period });
    if (!isReferralChannelSummary(value)) throw new TypeError('growth.referral_channels.invalid');
    if (active) summary.value = value;
  } catch {
    if (active) failed.value = true;
  } finally {
    if (active) busy.value = false;
  }
}

onBeforeUnmount(() => { active = false; });
</script>

<template>
  <view class="referral-channel-stats">
    <button v-if="!started" size="mini" @click="load(days)">
      {{ t('referrals.stats') }}
    </button>
    <view v-else class="channel-actions">
      <button v-for="period in periods" :key="period" size="mini" :disabled="busy" :loading="busy && days === period"
        :class="{ 'period-selected': days === period }" :aria-pressed="days === period" @click="load(period)">
        {{ t('referrals.period', { days: period }) }}
      </button>
    </view>
    <text v-if="failed">{{ t('referrals.statsFailed') }}</text>
    <view v-if="summary">
      <text class="channel-window">{{ t('referrals.window', { from: summary.fromUtc, until: summary.untilUtc }) }}</text>
      <view v-for="row in summary.items" :key="row.channelNo" class="channel-stats-row">
        <text>{{ t('referrals.channel', { number: row.channelNo }) }}</text>
        <text>{{ t('referrals.counts', { captured: row.captured, attributed: row.attributed, requested: row.requested }) }}</text>
      </view>
    </view>
  </view>
</template>

<style scoped>
.referral-channel-stats { margin-top: 16rpx; }
.channel-actions { display: flex; flex-wrap: wrap; gap: 12rpx; }
.period-selected { background: #244876; color: #fff; }
.channel-window { display: block; margin: 12rpx 0; font-size: 24rpx; overflow-wrap: anywhere; }
.channel-stats-row { display: flex; justify-content: space-between; flex-wrap: wrap; gap: 8rpx; padding: 8rpx 0; }
button { margin: 0; }
</style>
