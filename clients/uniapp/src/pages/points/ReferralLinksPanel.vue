<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { isReferralLink, isReferralLinkPage, type MyReferralLink, type ReferralLinkPage } from '@fullnet/client-contracts';
import { httpClient, identitySession } from '../../features/identity/application-session';
import ReferralChannelStats from './ReferralChannelStats.vue';
import ReferralShareCode from './ReferralShareCode.vue';

const { t } = useI18n();
const path = '/api/v1/growth/me/referral-links';
const page = ref<ReferralLinkPage>();
const busy = ref(false);
const failed = ref(false);
const channel = ref(1);
const pending = ref<{ requestId: string; channelNo: number; previousId: string | null }>();
const qrId = ref<string>();
const selected = computed(() => page.value?.items.find(item => item.channelNo === channel.value));
const labels = computed(() => Array.from({ length: 10 }, (_, index) => t('referrals.channel', { number: index + 1 })));
let active = true;

function clear() {
  active = false;
  qrId.value = undefined;
  page.value = undefined;
  pending.value = undefined;
}
const unsubscribe = identitySession.subscribe(clear);
onBeforeUnmount(() => { clear(); unsubscribe(); });

async function run(action: () => Promise<void>) {
  if (!active || busy.value || !identitySession.can('growth.referral_links.read')) return;
  busy.value = true;
  failed.value = false;
  try { await action(); }
  catch { if (active) failed.value = true; }
  finally { busy.value = false; }
}

async function load() {
  qrId.value = undefined;
  const result = await httpClient.request<unknown>({ path });
  if (!isReferralLinkPage(result)) throw new TypeError('growth.referral.invalid');
  if (active) {
    page.value = result;
    pending.value = undefined;
  }
}

function refresh() { void run(load); }
onMounted(refresh);

function select(event: { detail: { value: string | number } }) {
  const index = Number(event.detail.value);
  if (!busy.value && !pending.value && Number.isInteger(index) && index >= 0 && index < labels.value.length)
    channel.value = index + 1;
}

function replace(row: MyReferralLink) {
  if (!page.value) return;
  const items = page.value.items.filter(x => x.channelNo !== row.channelNo);
  page.value = { ...page.value, items: [...items, row].sort((a, b) => a.channelNo - b.channelNo) };
}

function issue() {
  const key = page.value?.requestId;
  if (!key || !identitySession.can('growth.referral_links.write')) return;
  void run(async () => {
    // 失败后仍以同一渠道、旧链接标识及请求键重试，刷新会先核对实际结果。
    const input = pending.value ?? { requestId: key, channelNo: channel.value, previousId: selected.value?.id ?? null };
    pending.value = input;
    if (qrId.value === input.previousId) qrId.value = undefined;
    const result = await httpClient.request<unknown>({ path, method: 'POST', data: input });
    if (!isReferralLink(result) || result.channelNo !== input.channelNo) throw new TypeError('growth.referral.invalid');
    if (!active) return;
    replace(result);
    if (page.value) page.value = { ...page.value, requestId: null };
    pending.value = undefined;
    await load();
  });
}

function revoke(row: MyReferralLink) {
  if (pending.value || !identitySession.can('growth.referral_links.write')) return;
  if (qrId.value === row.id) qrId.value = undefined;
  void run(async () => {
    const result = await httpClient.request<unknown>({ path: path + '/' + row.id + '/revocations', method: 'POST' });
    if (!isReferralLink(result) || result.id !== row.id || result.status !== 'Revoked') throw new TypeError('growth.referral.invalid');
    if (active) replace(result);
  });
}

function toggleQr(row: MyReferralLink) {
  if (!active || !row.shareUrl || busy.value || !identitySession.can('growth.referral_links.read')) return;
  if (qrId.value === row.id) {
    qrId.value = undefined;
  } else if (Date.parse(row.expiresAtUtc) > Date.now()) {
    qrId.value = row.id;
  } else {
    refresh();
  }
}

function qrFailed() {
  qrId.value = undefined;
  failed.value = true;
}

function copy(row: MyReferralLink) {
  if (active && row.shareUrl && identitySession.can('growth.referral_links.read'))
    uni.setClipboardData({ data: row.shareUrl, fail: () => { if (active) failed.value = true; } });
}
</script>

<template>
  <view class="referral-links">
    <view class="referral-heading">
      <text>{{ t('referrals.title') }}</text>
      <button size="mini" :disabled="busy" @click="refresh">{{ t('points.retry') }}</button>
    </view>
    <view v-if="page?.requestId && identitySession.can('growth.referral_links.write')" class="referral-issue">
      <picker :range="labels" :value="channel - 1" :disabled="busy || !!pending" @change="select">
        <text class="referral-picker">{{ labels[channel - 1] }} ▾</text>
      </picker>
      <button size="mini" :loading="busy" :disabled="busy" @click="issue">{{ t(selected ? 'referrals.rotate' : 'referrals.create') }}</button>
    </view>
    <text v-if="selected && page?.requestId" class="referral-note">{{ t('referrals.rotateHint') }}</text>
    <text v-if="page && !page.requestId && !page.items.length">{{ t('referrals.unavailable') }}</text>
    <view v-for="row in page?.items" :key="row.id" class="referral-row">
      <text>{{ t('referrals.channel', { number: row.channelNo }) }} · {{ t('referrals.' + row.status) }}</text>
      <text class="referral-note">{{ t('referrals.expiry') }} {{ row.expiresAtUtc }}</text>
      <view class="referral-issue">
        <button v-if="row.shareUrl" size="mini" :disabled="busy" @click="copy(row)">{{ t('referrals.copy') }}</button>
        <button v-if="row.shareUrl" size="mini" :disabled="busy" @click="toggleQr(row)">
          {{ t(qrId === row.id ? 'referrals.hideQr' : 'referrals.qr') }}
        </button>
        <button v-if="row.status !== 'Revoked' && identitySession.can('growth.referral_links.write')" size="mini"
          :disabled="busy || !!pending" @click="revoke(row)">{{ t('referrals.revoke') }}</button>
      </view>
      <ReferralShareCode v-if="qrId === row.id && row.shareUrl" :key="row.id" :value="row.shareUrl"
        :label="t('referrals.qrFor', { number: row.channelNo })" @failed="qrFailed" />
    </view>
    <ReferralChannelStats v-if="page" />
    <text v-if="failed">{{ t('referrals.failed') }}</text>
  </view>
</template>

<style scoped>
.referral-links { margin-top: 28rpx; padding: 28rpx; border-radius: 24rpx; background: #f4f7fc; color: #24374f; }
.referral-heading, .referral-issue { display: flex; align-items: center; flex-wrap: wrap; gap: 12rpx; }
.referral-heading { justify-content: space-between; font-weight: 600; }
button { margin: 0; }
.referral-picker { display: inline-block; padding: 12rpx; }
.referral-note { display: block; font-size: 24rpx; overflow-wrap: anywhere; }
.referral-issue, .referral-row { margin-top: 12rpx; }
</style>
