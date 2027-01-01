<script setup lang="ts">
import { onHide, onShow } from '@dcloudio/uni-app';
import { onBeforeUnmount, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import CheckinPanel from './CheckinPanel.vue';
import GrowthProgressPanel from './GrowthProgressPanel.vue';
import ActivationReward from './ActivationReward.vue';
import DailyTasks from './DailyTasks.vue';
import MallPanel from './MallPanel.vue';
import PhysicalMallPanel from './PhysicalMallPanel.vue';
import RewardHistory from './RewardHistory.vue';
import PromoterPanel from './PromoterPanel.vue';
import ReferralLinksPanel from './ReferralLinksPanel.vue';
import ReferralAttributionPanel from './ReferralAttributionPanel.vue';
import { historyKinds } from '../../features/growth/reward-history';
import {
  isPointsBatch, isPointsEntry, isPointsWallet, isHistoricalWallet, pointsList, type HistoricalWallet,
  type PointsBatch, type PointsEntry, type PointsWallet
} from '@fullnet/client-contracts';
import {
  httpClient, identitySession, loginEntryReporter, isBusinessRuntimeAvailable, restoreIdentitySession
} from '../../features/identity/application-session';

const { t } = useI18n();
const wallet = ref<PointsWallet>();
const growthRevision = ref(0);
const entries = ref<PointsEntry[]>([]);
const batches = ref<PointsBatch[]>([]);
const more = ref(false);
const busy = ref(false);
const failed = ref(false);
const history = ref<HistoricalWallet[]>([]);
const historyPage = ref(0);
const showRecords = ref(false);
const hasRecordsAccess = ref(historyKinds(identitySession).length > 0);
const selected = ref<string>();
let revision = 0;

function clear() {
  revision++;
  wallet.value = undefined;
  entries.value = [];
  batches.value = [];
  busy.value = false;
  more.value = false;
}

function reset() {
  clear();
  showRecords.value = false;
  selected.value = undefined;
  history.value = [];
  historyPage.value = 0;
  failed.value = false;
}

const unsubscribe = identitySession.subscribe(() => {
  reset();
  hasRecordsAccess.value = historyKinds(identitySession).length > 0;
});
onBeforeUnmount(() => { unsubscribe(); reset(); });
let visible = false;
onHide(() => { visible = false; reset(); });
onShow(() => {
  visible = true;
  void load(false);
});

async function browse(page: number) {
  if (busy.value || !identitySession.can('points.wallets.read')) return;
  clear();
  showRecords.value = false;
  const current = revision;
  busy.value = true;
  failed.value = false;
  try {
    const result = await httpClient.request<unknown>({ path: '/api/v1/points/me/history?page=' + page });
    if (revision !== current || !identitySession.can('points.wallets.read')) return;
    history.value = pointsList(result, isHistoricalWallet);
    historyPage.value = page;
  } catch {
    if (revision === current) { reset(); failed.value = true; }
  } finally {
    if (revision === current) busy.value = false;
  }
}

function browseRewards() {
  if (busy.value || !historyKinds(identitySession).length) return;
  reset();
  showRecords.value = true;
}

function selectWallet(program?: string) {
  if (busy.value) return;
  reset();
  selected.value = program;
  void load(false);
}

// 离开页面立即丢弃旧会话响应，不把钱包或流水落入本地存储。
async function load(append: boolean) {
  if (busy.value) return;
  if (!append) clear();
  let current = ++revision;
  busy.value = true;
  failed.value = false;
  try {
    if (!isBusinessRuntimeAvailable) throw new Error('points.unavailable');
    if (identitySession.snapshot().state !== 'authenticated') {
      const authenticated = await restoreIdentitySession();
      if (!visible) return;
      if (!authenticated) {
        await uni.reLaunch({ url: '/pages/identity/login' });
        return;
      }
      // 恢复会话会触发订阅清理，重新绑定到已恢复的身份。
      current = ++revision;
      busy.value = true;
    }
    if (!identitySession.can('points.wallets.read')) throw new Error('points.denied');
    if (revision !== current) return;
    const query = selected.value ? '?program=' + selected.value : '';
    const account = await httpClient.request<unknown>({ path: '/api/v1/points/me/accounts' + query });
    if (revision !== current) return;
    if (!isPointsWallet(account) || (selected.value && account.programId !== selected.value)) throw new Error('points.invalid');
    const previous = append && wallet.value?.programId === account.programId ? entries.value : [];
    const after = previous[previous.length - 1]?.sequenceNo ?? '0';
    const [activity, expiry] = await Promise.all([
      httpClient.request<unknown>({ path: '/api/v1/points/me/entries?program=' + account.programId + '&after=' + after }),
      httpClient.request<unknown>({ path: '/api/v1/points/me/batches?program=' + account.programId })
    ]);
    const page = pointsList(activity, isPointsEntry);
    const lots = pointsList(expiry, isPointsBatch);
    if (revision !== current || !identitySession.can('points.wallets.read')) return;
    if (!append && !selected.value) loginEntryReporter.productOpened();
    wallet.value = account;
    entries.value = [...previous, ...page];
    batches.value = lots;
    more.value = page.length === 100;
  } catch {
    if (revision === current) { clear(); failed.value = true; }
  } finally {
    if (revision === current) busy.value = false;
  }
}
</script>

<template>
  <view class="wallet">
    <view class="tabs">
      <button size="mini" :disabled="busy" @click="selectWallet()">{{ t('points.current') }}</button>
      <button size="mini" :disabled="busy" @click="browse(1)">{{ t('points.history') }}</button>
      <button v-if="hasRecordsAccess" size="mini" :disabled="busy" :class="{ active: showRecords }"
        data-testid="reward-history" @click="browseRewards">{{ t('growth.history') }}</button>
    </view>
    <RewardHistory v-if="showRecords" />
    <PromoterPanel v-if="wallet && !showRecords && !historyPage && !selected && identitySession.can('growth.promoters.read_self')" />
    <ReferralLinksPanel v-if="wallet && !showRecords && !historyPage && !selected && identitySession.can('growth.referral_links.read')" />
    <ReferralAttributionPanel v-if="wallet && !showRecords && !historyPage && !selected && identitySession.can('growth.referrals.read_self')" />
    <view v-if="historyPage">
      <text v-if="!history.length">{{ t('points.empty') }}</text>
      <button v-for="item in history" :key="item.programId" :disabled="busy" @click="selectWallet(item.programId)">
        {{ item.createdAtUtc.slice(0, 10) }} · {{ item.programId.slice(-8) }}
      </button>
      <button v-if="historyPage > 1" :disabled="busy" @click="browse(historyPage - 1)">{{ t('points.previous') }}</button>
      <button v-if="history.length === 20" :disabled="busy" @click="browse(historyPage + 1)">{{ t('points.more') }}</button>
    </view>
    <view v-if="wallet" class="balance">
      <text v-if="selected">{{ t('points.history') }} · {{ selected.slice(-8) }}</text>
      <text>{{ wallet.productCode }} · {{ t('points.available') }}</text>
      <text class="total">{{ wallet.available }}</text>
      <text>{{ t('points.frozen') }} · {{ wallet.frozen }}</text>
      <text>{{ t('points.debt') }} · {{ wallet.debt }}</text>
      <text v-if="wallet.debt !== '0'" class="date">{{ t('points.debtHint') }}</text>
      <text>{{ t('points.pending') }} · {{ wallet.pending }}</text>
      <text v-if="wallet.blocked">{{ t('points.blocked') }}</text>
    </view>
    <MallPanel v-if="!showRecords && !historyPage && !selected && ((wallet && identitySession.can('mall.catalog.read'))
      || ((wallet || failed) && identitySession.can('mall.orders.read')))"
      :key="'mall-' + (wallet?.programId ?? 'orders')" :program-id="wallet?.programId" />
    <PhysicalMallPanel v-if="!showRecords && !historyPage && !selected && identitySession.can('mall.physical_catalog.read')"
      :key="'physical-mall-' + (wallet?.programId ?? 'orders')" :program-id="wallet?.programId" />
    <text v-if="failed">{{ t('points.failed') }}</text>
    <button v-if="!historyPage && !showRecords" :disabled="busy" :loading="busy" @click="load(false)">{{ t('points.retry') }}</button>
    <GrowthProgressPanel v-if="!showRecords && !historyPage && !selected && identitySession.can('growth.progress.read_self')"
      :revision="growthRevision" />
    <CheckinPanel v-if="wallet && !selected && identitySession.can('growth.checkins.read')"
      :key="wallet.programId" :program-id="wallet.programId" @changed="growthRevision++" />
    <ActivationReward v-if="wallet && !selected && identitySession.can('growth.activation.read')"
      :key="'activation-' + wallet.programId" />
    <DailyTasks v-if="wallet && !selected && identitySession.can('growth.tasks.read')"
      :key="'tasks-' + wallet.programId" :program-id="wallet.programId" />
    <view v-if="batches.length">
      <text class="title">{{ t('points.batches') }}</text>
      <view v-for="batch in batches" :key="batch.id" class="row">
        <text>{{ batch.expiresAtUtc.slice(0, 16).replace('T', ' ') }} UTC</text><text>{{ batch.remaining }}</text>
      </view>
    </view>
    <view v-if="entries.length">
      <text class="title">{{ t('points.entries') }}</text>
      <view v-for="entry in entries" :key="entry.sequenceNo" class="row">
        <view><text>{{ t('points.' + entry.entryKind) }}</text>
          <text class="date">{{ entry.createdAtUtc.slice(0, 10) }}</text></view>
        <view v-if="entry.frozenDelta !== '0' || entry.debtDelta !== '0' || entry.expiredAmount !== '0'" class="changes">
          <text v-if="entry.availableDelta !== '0'">{{ t('points.available') }} · {{ entry.availableDelta }}</text>
          <text v-if="entry.frozenDelta !== '0'">{{ t('points.frozen') }} · {{ entry.frozenDelta }}</text>
          <text v-if="entry.debtDelta !== '0'">{{ t('points.debt') }} · {{ entry.debtDelta }}</text>
          <text v-if="entry.expiredAmount !== '0'" class="date">{{ t('points.expiredPart') }} · {{ entry.expiredAmount }}</text>
        </view>
        <text v-else>{{ entry.availableDelta === '0' ? entry.pendingDelta : entry.availableDelta }}</text>
      </view>
      <button v-if="more" :disabled="busy" @click="load(true)">{{ t('points.more') }}</button>
    </view>
  </view>
</template>

<style scoped>
.wallet { padding: 32rpx; }
.tabs { display: flex; flex-wrap: wrap; gap: 10rpx; margin-bottom: 28rpx; }
.tabs button { flex: 1; margin: 0; padding: 0 12rpx; }
.tabs .active { background: #123b48; color: #fff; }
.balance { background: #123b48; color: #fff; padding: 40rpx; border-radius: 24rpx; margin-bottom: 24rpx; }
.balance text, .title, .date { display: block; }
.total { font-size: 64rpx; font-weight: 700; margin: 12rpx 0; overflow-wrap: anywhere; }
.title { margin: 40rpx 0 12rpx; font-weight: 600; }
.row { display: flex; justify-content: space-between; gap: 16rpx; padding: 24rpx 0; border-bottom: 1px solid #e1e9ec; }
.changes { text-align: right; min-width: 0; overflow-wrap: anywhere; }
.changes text { display: block; }
.date { color: #576574; font-size: 24rpx; }
</style>
