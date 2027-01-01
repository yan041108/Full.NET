<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { isCheckinCalendar, isCheckinItem, type CheckinCalendar } from '@fullnet/client-contracts';
import { httpClient, identitySession } from '../../features/identity/application-session';

const props = defineProps<{ programId: string }>();
const emit = defineEmits<{ changed: [] }>();
const { t } = useI18n();
const path = '/api/v1/growth/me/checkins';
const calendar = ref<CheckinCalendar>();
const busy = ref(false);
const failed = ref(false);
const today = computed(() => calendar.value?.days.find(item => item.activityDate === calendar.value?.today));
let active = true;
const unsubscribe = identitySession.subscribe(() => { active = false; calendar.value = undefined; });
onBeforeUnmount(() => { active = false; unsubscribe(); });
onMounted(() => void refresh());

async function refresh() {
  if (!active || busy.value || !identitySession.can('growth.checkins.read')) return;
  busy.value = true;
  failed.value = false;
  try {
    const response = await httpClient.request<unknown>({ path });
    if (!isCheckinCalendar(response) || response.programId !== props.programId) throw new Error('growth.calendar.invalid');
    if (active) calendar.value = response;
  } catch {
    if (active) failed.value = true;
  } finally { busy.value = false; }
}

async function submit(makeup = false) {
  const current = calendar.value;
  if (!active || busy.value || !current) return;
  const activityDate = makeup ? current.makeupDate : current.today;
  const requestId = makeup ? current.makeupRequestId : current.requestId;
  if (!activityDate || !requestId || !identitySession.can(makeup ? 'growth.checkins.makeup' : 'growth.checkins.create')
      || (!makeup && !current.canCheckin)) return;
  busy.value = true;
  failed.value = false;
  try {
    // 响应丢失时保留日历下发的同一请求键。服务端同时按本人和活动日去重。
    const response = await httpClient.request<unknown>({
      path: makeup ? path + '/makeups' : path, method: 'POST', data: {
        requestId, programId: current.programId, activityDate
      }
    });
    if (!isCheckinItem(response) || response.activityDate !== activityDate) throw new Error('growth.checkin.invalid');
    if (!active) return;
    calendar.value = { ...current, streakDay: response.streakDay, canCheckin: makeup && current.canCheckin,
      makeupDate: null, makeupRequestId: null,
      days: [response, ...current.days.filter(day => day.activityDate !== activityDate)].slice(0, 31) };
    emit('changed');
  } catch {
    if (active) failed.value = true;
  } finally { busy.value = false; }
  if (makeup && !failed.value) await refresh();
}

function formatDay(value: number) {
  const text = String(value);
  return text.slice(0, 4) + '-' + text.slice(4, 6) + '-' + text.slice(6, 8);
}
</script>

<template>
  <view class="checkin">
    <view class="line">
      <text class="heading">{{ t('growth.title') }}</text>
      <button size="mini" :disabled="busy" @click="refresh">{{ t('points.retry') }}</button>
    </view>
    <template v-if="calendar">
      <text class="muted">{{ formatDay(calendar.today) }} · {{ calendar.timeZoneId }}</text>
      <view class="line">
        <text>{{ t('growth.streak') }} · {{ calendar.streakDay }} / 30</text>
        <text v-if="today">{{ t('growth.' + today.status) }}</text>
        <text v-else-if="!calendar.canCheckin">{{ t('growth.paused') }}</text>
      </view>
      <view v-if="calendar.canCheckin && identitySession.can('growth.checkins.create')" class="line">
        <text>{{ t('growth.today') }} +{{ calendar.todayAmount }}</text>
        <button size="mini" class="action" :disabled="busy" :loading="busy" @click="submit()">{{ t('growth.action') }}</button>
      </view>
      <view v-if="calendar.makeupDate && identitySession.can('growth.checkins.makeup')" class="line">
        <text>{{ formatDay(calendar.makeupDate) }}</text>
        <button size="mini" class="action" :disabled="busy" @click="submit(true)">{{ t('growth.makeup') }}</button>
      </view>
      <view v-if="calendar.days.length" class="history">
        <text class="muted">{{ t('growth.recent') }}</text>
        <view v-for="day in calendar.days" :key="day.id" class="line">
          <text>{{ formatDay(day.activityDate) }}</text>
          <text>{{ t('growth.' + day.status) }} · {{ day.amount }}</text>
        </view>
      </view>
    </template>
    <text v-if="failed">{{ t('growth.failed') }}</text>
  </view>
</template>

<style scoped>
.checkin { margin-top: 28rpx; padding: 28rpx; background: #f0f8f6; color: #173e41; border-radius: 24rpx; }
.heading { font-size: 34rpx; font-weight: 600; }
.line { display: flex; justify-content: space-between; align-items: center; gap: 16rpx; padding: 12rpx 0; }
.line button { margin: 0; }
.action { background: #116559; color: #fff; }
.muted, .history { font-size: 24rpx; color: #45625f; }
.history { max-height: 330rpx; overflow-y: auto; border-top: 1px solid #cfe3de; margin-top: 12rpx; padding-top: 16rpx; }
</style>
