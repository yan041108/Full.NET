<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { isTaskCalendar, isDailyTaskResult, type TaskCalendar } from '@fullnet/client-contracts';
import { httpClient, identitySession, loginEntryReporter } from '../../features/identity/application-session';

const props = defineProps<{ programId: string }>();
const { t } = useI18n();
const path = '/api/v1/growth/me/tasks';
const calendar = ref<TaskCalendar>();
const busy = ref(false);
const failed = ref(false);
let active = true;
const unsubscribe = identitySession.subscribe(() => { active = false; calendar.value = undefined; });
let reloadAfterRequest = false;
const stopListening = loginEntryReporter.onRecorded(() => {
  if (busy.value) reloadAfterRequest = true;
  else void refresh();
});
onBeforeUnmount(() => { active = false; unsubscribe(); stopListening(); });
onMounted(() => void refresh());

async function refresh() {
  if (!active || busy.value || !identitySession.can('growth.tasks.read')) return;
  busy.value = true;
  failed.value = false;
  try {
    const response = await httpClient.request<unknown>({ path });
    if (!isTaskCalendar(response) || response.programId !== props.programId) throw new Error('growth.calendar.invalid');
    if (active) calendar.value = response;
  } catch {
    if (active) failed.value = true;
  } finally {
    busy.value = false;
    if (reloadAfterRequest) { reloadAfterRequest = false; void refresh(); }
  }
}

async function confirmLogin() {
  const current = calendar.value;
  if (!active || busy.value || !current?.canConfirm || !identitySession.can('growth.tasks.confirm_login')) return;
  busy.value = true;
  failed.value = false;
  try {
    const item = await httpClient.request<unknown>({
      path: path + '/login', method: 'POST', data: {
        programId: current.programId, ruleVersion: current.ruleVersion, activityDate: current.today
      }
    });
    if (!isDailyTaskResult(item) || item.kind !== 'Login' || item.activityDate !== current.today)
      throw new Error('growth.login.invalid');
    if (active) calendar.value = { ...current, canConfirm: false, days: [item, ...current.days] };
  } catch {
    if (active) failed.value = true;
  } finally {
    busy.value = false;
    if (reloadAfterRequest) { reloadAfterRequest = false; void refresh(); }
  }
}

function done(kind: string) {
  return calendar.value?.days.some(row => row.activityDate === calendar.value?.today && row.kind === kind);
}

function formatDay(value: number) {
  const text = String(value);
  return text.slice(0, 4) + '-' + text.slice(4, 6) + '-' + text.slice(6, 8);
}
</script>

<template>
  <view class="tasks">
    <view class="line">
      <text class="heading">{{ t('growth.tasks') }}</text>
      <button size="mini" :disabled="busy" @click="refresh">{{ t('points.retry') }}</button>
    </view>
    <template v-if="calendar">
      <text class="muted">{{ formatDay(calendar.today) }} · {{ calendar.timeZoneId }}</text>
      <text v-if="!calendar.ruleVersion" class="muted">{{ t('growth.noCampaign') }}</text>
      <view v-if="calendar.stackingMode !== 'Independent'" class="muted">
        <text>{{ t('growth.' + calendar.stackingMode) }}</text>
        <text v-if="calendar.groupClaimed">{{ t('growth.groupClaimed') }}</text>
      </view>
      <text v-if="calendar.loginQueued" class="muted">{{ t('growth.loginQueued') }}</text>
      <view v-else-if="calendar.loginEnabled && !done('Login')" class="line">
        <text>{{ t('growth.Login') }} · +{{ calendar.loginAmount }}</text>
        <button v-if="calendar.canConfirm && identitySession.can('growth.tasks.confirm_login')"
          size="mini" class="action" :disabled="busy" @click="confirmLogin">{{ t('growth.confirm') }}</button>
        <text v-else-if="!calendar.canConfirm" class="muted">{{ t('growth.hint') }}</text>
      </view>
      <view v-if="calendar.workflowEnabled && !done('Workflow')" class="line">
        <text>{{ t('growth.Workflow') }} · +{{ calendar.workflowAmount }}</text>
      </view>
      <view v-if="calendar.learningAmount === '3' && !done('Learning')" class="line">
        <text>{{ t('growth.Learning') }} · +{{ calendar.learningAmount }}</text>
      </view>
      <view v-if="calendar.days.length" class="history">
        <text class="muted">{{ t('growth.taskHistory') }}</text>
        <view v-for="day in calendar.days" :key="day.id" class="line">
          <text>{{ formatDay(day.activityDate) }} · {{ t('growth.' + day.kind) }}</text>
          <text>{{ t('growth.' + (day.status === 'Submitted' ? 'taskSubmitted' : day.status)) }} · {{ day.amount }}</text>
        </view>
      </view>
    </template>
    <text v-if="failed">{{ t('growth.taskFailed') }}</text>
  </view>
</template>

<style scoped>
.tasks { margin-top: 28rpx; padding: 28rpx; background: #f2f6fb; color: #173e41; border-radius: 24rpx; }
.heading { font-size: 34rpx; font-weight: 600; }
.line { display: flex; justify-content: space-between; align-items: center; gap: 16rpx; padding: 12rpx 0; }
.line button { margin: 0; }
.action { background: #116559; color: #fff; }
.muted, .history { font-size: 24rpx; color: #45625f; }
.history { max-height: 330rpx; overflow-y: auto; border-top: 1px solid #cfe3de; margin-top: 12rpx; padding-top: 16rpx; }
</style>
