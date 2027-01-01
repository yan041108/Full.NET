<script setup lang="ts">
import { onBeforeUnmount, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { isGrowthProgress, type GrowthProgress } from '@fullnet/client-contracts';
import { httpClient, identitySession } from '../../features/identity/application-session';

const props = defineProps<{ revision: number }>();
const { t } = useI18n();
const progress = ref<GrowthProgress>();
let generation = 0;
const unsubscribe = identitySession.subscribe(() => { progress.value = undefined; void refresh(); });
onBeforeUnmount(() => { generation++; unsubscribe(); });

async function refresh() {
  const request = ++generation;
  if (!identitySession.can('growth.progress.read_self')) return;
  try {
    const result = await httpClient.request<unknown>({ path: '/api/v1/growth/me/progress' });
    if (request === generation && isGrowthProgress(result)) progress.value = result;
  } catch { if (request === generation) progress.value = undefined; }
}
watch(() => props.revision, refresh, { immediate: true });
</script>

<template>
  <view v-if="progress" class="growth-progress">
    <text>{{ t('growth.levelLabel', { level: progress.level }) }} · {{ t('growth.experience', { value: progress.experience }) }}</text>
    <view class="growth-achievements">
      <text v-for="code in progress.achievements" :key="code">{{ t('growth.badges.' + code) }}</text>
    </view>
  </view>
</template>

<style scoped>
.growth-progress { display: grid; gap: 16rpx; padding: 24rpx; border-radius: 24rpx; background: #eef5fa; color: #213d55; }
.growth-achievements { display: flex; gap: 16rpx; flex-wrap: wrap; }
</style>
