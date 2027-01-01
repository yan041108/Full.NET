<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import type { MyRewardPage, RewardKind } from '@fullnet/client-contracts';
import { historyKinds, loadMyRewards } from '../../features/growth/reward-history';
import { httpClient, identitySession } from '../../features/identity/application-session';

const { t } = useI18n();
const kinds = historyKinds(identitySession);
const kind = ref<RewardKind>(kinds[0] ?? 'Checkin');
const page = ref<MyRewardPage>();
const busy = ref(false);
const failed = ref(false);
const cursors = ref<string[]>([]);
let product: string | undefined;
let revision = 0;

function reset() {
  revision++;
  page.value = undefined;
  product = undefined;
  cursors.value = [];
  busy.value = failed.value = false;
}

const unsubscribe = identitySession.subscribe(reset);
onBeforeUnmount(() => { unsubscribe(); reset(); });
onMounted(() => void open(kind.value));

async function open(next: RewardKind, path: string[] = []) {
  const stamp = ++revision;
  kind.value = next;
  page.value = undefined;
  cursors.value = path;
  busy.value = true;
  failed.value = false;
  try {
    const result = await loadMyRewards(httpClient, identitySession, next, path[path.length - 1], product);
    if (stamp !== revision) return;
    product = result.productCode;
    page.value = result;
  } catch {
    if (stamp === revision) failed.value = true;
  } finally {
    if (stamp === revision) busy.value = false;
  }
}

function nextPage() {
  if (page.value?.nextBefore) void open(kind.value, [...cursors.value, page.value.nextBefore]);
}

function formatDay(day: number) {
  const date = String(day);
  return date.slice(0, 4) + '-' + date.slice(4, 6) + '-' + date.slice(6);
}
</script>

<template>
  <view class="rewards">
    <view class="kinds">
      <button v-for="key in kinds" :key="key" size="mini" :class="{ active: key === kind }"
        :aria-pressed="key === kind" :data-testid="'history-' + key" @click="open(key)">
        {{ t('growth.history' + key) }}
      </button>
    </view>
    <view class="line heading">
      <text>{{ t('growth.historyHint') }}</text>
      <button size="mini" :disabled="busy" :loading="busy" @click="open(kind)">{{ t('points.retry') }}</button>
    </view>
    <view v-if="failed" class="notice" role="alert">
      <text>{{ t('growth.historyFailed') }}</text>
      <button size="mini" @click="open(kind, cursors)">{{ t('growth.historyRetry') }}</button>
    </view>
    <text v-else-if="busy" class="notice">{{ t('growth.historyLoading') }}</text>
    <template v-else-if="page">
      <text v-if="!page.items.length" class="notice">{{ t('growth.historyEmpty') }}</text>
      <view v-for="item in page.items" :key="item.activityDate + item.programId" class="record" data-testid="reward-row">
        <view class="line">
          <text class="date">{{ formatDay(item.activityDate) }}</text>
          <text v-if="item.amount" :class="{ credited: item.status === 'Approved' }">
            {{ t('growth.historyAmount', { amount: item.amount }) }}
          </text>
        </view>
        <text class="status" :class="{ credited: item.status === 'Approved' }">
          {{ t('growth.' + (item.status === 'Queued' ? 'loginQueued' : item.status === 'Submitted' ? 'taskSubmitted' : item.status)) }}
        </text>
        <text class="meta" selectable>{{ page.productCode }} · {{ t('growth.historyProgram') }} {{ item.programId.slice(-8) }}
          {{ item.ruleVersion ? ' · ' + t('growth.historyVersion') + ' ' + item.ruleVersion : '' }}
        </text>
        <text v-if="item.rewardId" class="meta reference" selectable>{{ t('growth.historyId') }} {{ item.rewardId }}</text>
      </view>
    </template>
    <view v-if="!busy && (cursors.length || page?.nextBefore)" class="line paging">
      <button v-if="cursors.length" size="mini" @click="open(kind, cursors.slice(0, -1))">{{ t('points.previous') }}</button>
      <button v-if="page?.nextBefore" size="mini" @click="nextPage()">{{ t('growth.historyNext') }}</button>
    </view>
  </view>
</template>

<style scoped>
.rewards { color: #173e41; }
.kinds, .line, .notice { display: flex; align-items: center; gap: 14rpx; }
.kinds { flex-wrap: wrap; }
.rewards button { margin: 0; }
.kinds button { padding: 0 20rpx; border-radius: 24rpx; color: #19594d; background: #eaf4ef; }
.kinds .active { color: #fff; background: #116559; }
.line { justify-content: space-between; }
.heading { margin: 24rpx 0; color: #476368; font-size: 24rpx; }
.heading text { flex: 1; }
.record { margin-bottom: 18rpx; border-radius: 20rpx; padding: 26rpx; background: #f2f6fb; }
.date, .credited { font-weight: 600; }
.credited { color: #096347; }
.status, .meta { display: block; margin-top: 12rpx; }
.meta { font-size: 24rpx; color: #485d6d; overflow-wrap: anywhere; }
.reference { font-size: 22rpx; }
.notice { justify-content: center; margin: 56rpx 0; flex-wrap: wrap; }
.paging { padding-bottom: 32rpx; }
</style>
