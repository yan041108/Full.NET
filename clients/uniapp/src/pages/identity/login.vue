<script setup lang="ts">
import { onLoad, onShow } from '@dcloudio/uni-app';
import { ref } from 'vue';
import TenantPicker from './TenantPicker.vue';
import { canChooseTenant } from '../../features/identity/tenant-entry';
import { useI18n } from 'vue-i18n';
import {
  identitySession,
  loginEntryReporter,
  isBusinessRuntimeAvailable,
  restoreIdentitySession
} from '../../features/identity/application-session';
import { readWorkflowResourceTarget, workflowResourceUrl, type WorkflowResourceTarget } from '../../features/workflow/workflow-resource-links';

const { t } = useI18n();
const username = ref('');
const password = ref('');
const submitting = ref(false);
const failed = ref(false);
const choosing = ref(false);
const invalidated = ref(false);
const loginAvailable = isBusinessRuntimeAvailable;
let returnTarget: WorkflowResourceTarget | undefined;
onLoad(query => { returnTarget = readWorkflowResourceTarget(query); });
function authenticatedUrl(): string {
  if (returnTarget) return workflowResourceUrl(returnTarget);
  if (identitySession.can('points.wallets.read') && !identitySession.can('workflow.todos.read')
    && !identitySession.can('workflow.claim_pools.read')) return '/pages/points/wallet';
  return '/pages/workflow/todos';
}

onShow(() => {
  if (!loginAvailable || choosing.value || submitting.value || invalidated.value) {
    return;
  }
  void routeAuthenticatedSession();
});

async function routeAuthenticatedSession(): Promise<void> {
  const authenticated = identitySession.snapshot().state === 'authenticated'
    || await restoreIdentitySession();
  if (authenticated && !submitting.value) await continueSession();
}

async function continueSession() {
  if (canChooseTenant(identitySession.snapshot())) {
    choosing.value = true;
    return;
  }
  await openProduct();
}

async function openProduct() {
  if (identitySession.snapshot().state === 'authenticated')
    await uni.reLaunch({ url: authenticatedUrl() });
}

function resetPicker(rejected: boolean) {
  choosing.value = false;
  failed.value = false;
  invalidated.value = rejected;
  password.value = '';
}

async function submit(): Promise<void> {
  if (!loginAvailable || submitting.value || !username.value.trim() || !password.value) {
    return;
  }
  submitting.value = true;
  invalidated.value = false;
  failed.value = false;
  try {
    await identitySession.login(username.value.trim(), password.value);
    loginEntryReporter.passwordAccepted();
    password.value = '';
    await continueSession();
  } catch {
    password.value = '';
    failed.value = true;
  } finally {
    submitting.value = false;
  }
}
</script>

<template>
  <view class="page-shell">
    <view class="panel">
      <text class="eyebrow">FULL.NET</text>
      <text class="title">{{ t(choosing ? 'identity.tenant.title' : 'identity.login.title') }}</text>
      <text class="description">{{ t(choosing ? 'identity.tenant.hint' : 'identity.login.description') }}</text>

      <TenantPicker v-if="choosing" @entered="openProduct" @signed-out="resetPicker(false)" @invalidated="resetPicker(true)" />
      <view v-else-if="loginAvailable" class="form">
        <text v-if="invalidated" class="error" role="alert">{{ t('identity.tenant.changed') }}</text>
        <uni-easyinput v-model="username" :placeholder="t('identity.login.username')" :disabled="submitting" />
        <uni-easyinput v-model="password" type="password" :placeholder="t('identity.login.password')" :disabled="submitting" />
        <button
          class="primary"
          data-testid="login-submit"
          :disabled="submitting || !username.trim() || !password"
          @click="submit"
        >
          {{ submitting ? t('identity.login.submitting') : t('identity.login.submit') }}
        </button>
        <text v-if="failed" class="error" role="alert">{{ t('identity.login.failed') }}</text>
      </view>
      <text v-else class="notice">{{ t('identity.login.platformUnavailable') }}</text>
    </view>
  </view>
</template>

<style scoped>
.page-shell { min-height: 100vh; display: flex; align-items: center; box-sizing: border-box; padding: 48rpx 30rpx; background: radial-gradient(circle at top right, #12394a, #071421 58%); }
.panel { width: 100%; max-width: 680px; margin: 0 auto; padding: 54rpx 42rpx; box-sizing: border-box; border: 1px solid rgba(56, 212, 178, .22); border-radius: 28rpx; background: rgba(10, 29, 45, .94); box-shadow: 0 30rpx 90rpx rgba(0, 0, 0, .3); }
.eyebrow, .title, .description, .notice, .error { display: block; }
.eyebrow { color: #38d4b2; font-size: 22rpx; letter-spacing: 5rpx; }
.title { margin-top: 18rpx; color: #f3fbfa; font-size: 48rpx; font-weight: 700; }
.description { margin-top: 14rpx; color: #91a7ad; line-height: 1.7; }
.form { display: grid; gap: 24rpx; margin-top: 42rpx; }
.primary { margin: 8rpx 0 0; color: #041713; background: #38d4b2; border: 0; border-radius: 14rpx; font-weight: 700; }
.notice, .error { margin-top: 28rpx; color: #f4b866; line-height: 1.6; }
</style>
