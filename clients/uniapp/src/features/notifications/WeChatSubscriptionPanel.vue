<script setup lang="ts">
import { onMounted, onUnmounted } from 'vue';
import { useI18n } from 'vue-i18n';
import type { WeChatSubscriptionConfig } from './wechat-subscription';
import { getWeChatSubscription } from './wechat-subscription-runtime';
const props = defineProps<{ config: WeChatSubscriptionConfig }>();
const { t } = useI18n();
const subscription = getWeChatSubscription(props.config);
const { visible, ready, busy, isBound, canReport, notice, needsRetry, load, bind, authorize } = subscription;
let detach: (() => void) | undefined;
onMounted(() => { detach = subscription.attach(); });
onUnmounted(() => detach?.());
</script>

<template>
  <view v-if="visible" class="subscription-panel" data-testid="inbox-wechat-subscription">
    <view class="subscription-copy">
      <text class="subscription-title">{{ t('notifications.subscription.title') }}</text>
      <text v-if="notice" class="subscription-status" role="status">{{ t('notifications.subscription.' + notice) }}</text>
      <text v-else class="subscription-status">{{ t('notifications.subscription.hint') }}</text>
    </view>
    <button v-if="ready && !isBound" class="subscription-button" :disabled="busy" @tap="bind">
      {{ t('notifications.subscription.bind') }}
    </button>
    <button v-else-if="ready && canReport" class="subscription-button" :disabled="busy" @tap="authorize">
      {{ t(needsRetry ? 'notifications.subscription.resubmit' : 'notifications.subscription.prompt') }}
    </button>
    <button v-else-if="!ready && notice === 'failed'" class="subscription-button" :disabled="busy" @tap="load">
      {{ t('notifications.inbox.refresh') }}
    </button>
  </view>
</template>

<style scoped>
.subscription-panel { display: flex; flex-wrap: wrap; align-items: center; gap: 18rpx 28rpx; margin-top: 28rpx; padding: 24rpx; background: #0c1f30; border: 1px solid rgba(139,179,184,.22); border-radius: 20rpx; }
.subscription-copy { flex: 1 1 300rpx; }
.subscription-title, .subscription-status { display: block; }
.subscription-title { color: #e7f3f2; font-weight: 600; font-size: 28rpx; }
.subscription-status { color: #aec3cc; margin-top: 8rpx; font-size: 24rpx; line-height: 1.5; }
.subscription-button { margin: 0; color: #7cc4ff; border: 1px solid rgba(124,196,255,.45); background: transparent; font-size: 26rpx; }
</style>
