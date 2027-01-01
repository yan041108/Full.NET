<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { isMyPromoterApplication, isPromoterApplication, type MyPromoterApplication } from '@fullnet/client-contracts';
import { httpClient, identitySession } from '../../features/identity/application-session';

const { t } = useI18n();
const path = '/api/v1/growth/me/promoter-applications';
const state = ref<MyPromoterApplication>();
const busy = ref(false);
const agreed = ref(false);
const failed = ref(false);
let active = true;

function clear() {
  active = false;
  state.value = undefined;
  agreed.value = false;
}
const unsubscribe = identitySession.subscribe(clear);
onBeforeUnmount(() => { clear(); unsubscribe(); });

async function run(action: () => Promise<void>) {
  if (!active || busy.value || !identitySession.can('growth.promoters.read_self')) return;
  busy.value = true;
  failed.value = false;
  try { await action(); }
  catch { if (active) failed.value = true; }
  finally { busy.value = false; }
}

function refresh() {
  void run(async () => {
    const value = await httpClient.request<unknown>({ path });
    if (!isMyPromoterApplication(value)) throw new TypeError('growth.promoter.invalid');
    if (active) {
      agreed.value = false;
      state.value = value;
    }
  });
}
onMounted(refresh);

function apply() {
  const current = state.value;
  if (!current?.terms || !current.requestId || !agreed.value || !identitySession.can('growth.promoters.apply')) return;
  const termsVersion = current.terms.version;
  const requestId = current.requestId;
  void run(async () => {
    // 暂时没有回执时保留同一申请键与条款版本，用户可原样重试或刷新核查。
    const value = await httpClient.request<unknown>({ path, method: 'POST', data: { requestId, termsVersion } });
    if (!isPromoterApplication(value) || value.termsVersion !== termsVersion) throw new TypeError('growth.promoter.invalid');
    if (active) {
      agreed.value = false;
      state.value = { ...current, application: value, requestId: null, history: [] };
    }
  });
}
</script>

<template>
  <view class="promoter-panel">
    <view class="promoter-heading">
      <text>{{ t('promoters.title') }}</text>
      <button size="mini" :disabled="busy" @click="refresh">{{ t('points.retry') }}</button>
    </view>
    <text v-if="state?.application">{{ t('promoters.' + state.application.status) }}</text>
    <text v-if="state && !state.terms && !state.application">{{ t('promoters.unavailable') }}</text>
    <view v-for="entry in state?.history" :key="entry.version" class="promoter-history">
      <text>{{ t('promoters.' + entry.status) }} · {{ entry.createdAtUtc.slice(0, 10) }}</text>
      <text>{{ entry.note }}</text>
    </view>
    <view v-if="state?.terms && state.requestId && identitySession.can('growth.promoters.apply')">
      <text class="terms">{{ t('promoters.terms') }} {{ state.terms.version }}</text>
      <text class="terms">{{ state.terms.text }}</text>
      <checkbox-group @change="agreed = !agreed">
        <label><checkbox value="accepted" :checked="agreed" :disabled="busy" />{{ t('promoters.agree') }}</label>
      </checkbox-group>
      <button size="mini" :loading="busy" :disabled="busy || !agreed" @click="apply">{{ t('promoters.apply') }}</button>
    </view>
    <text v-if="failed">{{ t('promoters.failed') }}</text>
  </view>
</template>

<style scoped>
.promoter-panel { margin-top: 28rpx; padding: 28rpx; background: #f4f7fc; border-radius: 24rpx; color: #24374f; overflow-wrap: anywhere; }
.promoter-heading { display: flex; align-items: center; justify-content: space-between; font-weight: 600; }
.promoter-heading button { margin: 0; }
.terms, .promoter-history text { display: block; margin: 12rpx 0; white-space: pre-wrap; }
checkbox-group { margin: 18rpx 0; }
</style>
