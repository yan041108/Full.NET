<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { isActivationStatus, type ActivationStatus } from '@fullnet/client-contracts';
import { httpClient, identitySession } from '../../features/identity/application-session';

const { t } = useI18n();
const status = ref<ActivationStatus>();
const busy = ref(false);
const failed = ref(false);
let active = true;
// 切换租户或账号后，旧响应不得重新渲染到新钱包。
const unsubscribe = identitySession.subscribe(() => { active = false; status.value = undefined; });
onBeforeUnmount(() => { active = false; unsubscribe(); });
onMounted(() => void refresh());

async function refresh() {
  if (!active || busy.value || !identitySession.can('growth.activation.read')) return;
  busy.value = true;
  failed.value = false;
  try {
    const value = await httpClient.request<unknown>({ path: '/api/v1/growth/me/activation' });
    if (!isActivationStatus(value)) throw new Error('growth.activation.invalid');
    if (active) status.value = value;
  } catch {
    if (active) { status.value = undefined; failed.value = true; }
  } finally { busy.value = false; }
}
</script>

<template>
  <view class="activation">
    <view class="heading">
      <text>{{ t('growth.activation') }}<template v-if="status"> · {{ status.amount }}</template></text>
      <button size="mini" :disabled="busy" :loading="busy" @click="refresh">{{ t('points.retry') }}</button>
    </view>
    <text v-if="status">{{ t('growth.' + (status.status === 'Submitted' ? 'taskSubmitted' : status.status)) }}</text>
    <text v-if="failed">{{ t('growth.taskFailed') }}</text>
  </view>
</template>

<style scoped>
.activation { margin-top: 28rpx; padding: 28rpx; background: #f9f5ec; color: #5c4426; border-radius: 24rpx; font-size: 26rpx; }
.heading { display: flex; justify-content: space-between; align-items: center; gap: 16rpx; margin-bottom: 12rpx; font-size: 32rpx; font-weight: 600; }
.heading button { margin: 0; }
</style>
