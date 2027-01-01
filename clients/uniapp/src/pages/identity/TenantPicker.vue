<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import type { TenantContextSummary } from '@fullnet/client-contracts';
import { identitySession } from '../../features/identity/application-session';

const emit = defineEmits<{ entered: []; signedOut: []; invalidated: [] }>();
const { t } = useI18n();
const tenants = ref<TenantContextSummary[]>([]);
const term = ref('');
const loading = ref(false);
const failed = ref(false);
const entering = ref('');
const busy = computed(() => loading.value || !!entering.value);
const filtered = computed(() => {
  const q = term.value.trim().toLowerCase();
  return tenants.value.filter(item => [item.name, item.identifier, item.domain].some(value => value.toLowerCase().includes(q)));
});
const canStay = identitySession.can('workflow.todos.read') || identitySession.can('workflow.claim_pools.read');
let active = true;

onMounted(() => void load());
onBeforeUnmount(() => { active = false; });

async function load() {
  if (busy.value) return;
  loading.value = true;
  term.value = '';
  tenants.value = [];
  failed.value = false;
  try {
    const available = await identitySession.listAvailableTenants();
    if (active) tenants.value = available;
  } catch {
    if (active) failed.value = true;
  } finally {
    loading.value = false;
  }
}

async function enter(tenantId: string) {
  if (busy.value) return;
  entering.value = tenantId;
  try {
    await identitySession.enterTenant(tenantId);
    if (active) emit('entered');
  } catch {
    if (active) emit('invalidated');
  } finally {
    entering.value = '';
  }
}

async function signOut() {
  if (busy.value) return;
  loading.value = true;
  try {
    await identitySession.logout();
  } catch {
    // 本地凭证已清空，远端注销失败时不复用旧租户列表。
  } finally {
    if (active) emit('signedOut');
  }
}
</script>

<template>
  <view class="picker">
    <uni-easyinput v-if="tenants.length > 5" v-model="term" :disabled="busy" :placeholder="t('identity.tenant.search')" />
    <text v-if="loading" class="notice">{{ t('identity.tenant.loading') }}</text>
    <text v-else-if="failed" class="error" role="alert">{{ t('identity.tenant.loadFailed') }}</text>
    <text v-else-if="!filtered.length" class="notice">{{ t(term ? 'identity.tenant.noMatch' : 'identity.tenant.empty') }}</text>
    <scroll-view v-else scroll-y class="choices">
      <button v-for="tenant in filtered" :key="tenant.id" class="choice"
        :disabled="busy" :data-testid="'enter-' + tenant.identifier" @click="enter(tenant.id)">
        <view class="description">
          <text class="name">{{ tenant.name }}</text>
          <text class="domain">{{ tenant.domain }}</text>
        </view>
        <text class="enter">{{ t(entering === tenant.id ? 'identity.tenant.entering' : 'identity.tenant.enter') }}</text>
      </button>
    </scroll-view>
    <view class="actions">
      <button v-if="!tenants.length" class="link" :disabled="busy" @click="load">{{ t('identity.tenant.retry') }}</button>
      <button v-if="canStay" class="link" :disabled="busy" @click="emit('entered')">{{ t('identity.tenant.host') }}</button>
      <button class="link" :disabled="busy" @click="signOut">{{ t('identity.tenant.signOut') }}</button>
    </view>
  </view>
</template>

<style scoped>
.picker { margin-top: 32rpx; display: grid; gap: 20rpx; }
.choices { max-height: 48vh; }
.choice { margin: 0 0 16rpx; padding: 22rpx 24rpx; display: flex; align-items: center; gap: 20rpx; text-align: left; line-height: 1.5; background: #123349; border: 1px solid #29546a; border-radius: 16rpx; }
.choice:active { border-color: #38d4b2; }
.description { flex: 1; min-width: 0; overflow-wrap: anywhere; }
.name, .domain { display: block; }
.name { color: #f3fbfa; font-size: 30rpx; font-weight: 600; }
.domain, .notice { color: #abc3cf; font-size: 24rpx; }
.actions { display: flex; justify-content: space-between; gap: 20rpx; }
.enter, .link { color: #55dfc0; font-size: 26rpx; }
.link { background: transparent; margin: 0; padding: 0; }
.link::after, .choice::after { border: 0; }
.error { color: #ffabab; font-size: 26rpx; }
</style>
