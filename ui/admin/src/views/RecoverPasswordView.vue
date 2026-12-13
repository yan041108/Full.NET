<script setup lang="ts">
import { onBeforeUnmount, ref, watch } from 'vue';
import { RouterLink, useRouter } from 'vue-router';
import { ElButton, ElInput } from 'element-plus';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';
import { confirmRecoverPassword, recoverPassword } from '../api/public-auth';
import { useAdminI18n } from '../i18n/adminI18n';
import { isIdentityPasswordValid } from '../auth/identity-password-policy';
import LocaleSelector from '../i18n/LocaleSelector.vue';
import ArtLoginLeftPanel from '../framework/art-design/auth/ArtLoginLeftPanel.vue';

const router = useRouter();
const { t } = useAdminI18n();
const email = ref('');
const challengeId = ref('');
const challengeCode = ref('');
const newPassword = ref('');
const submitting = ref(false);
const requesting = ref(false);
let disposed = false;
let emailRevision = 0;
onBeforeUnmount(() => { disposed = true; });
// 目标变化后旧挑战不再代表当前输入；迟到响应也不能把旧目标重新带回页面。
watch(email, () => { emailRevision++; challengeId.value = ''; challengeCode.value = ''; }, { flush: 'sync' });

async function requestCode(): Promise<void> {
  if (disposed || requesting.value || submitting.value) return;
  const target = email.value.trim();
  if (!target) { showWarning(t('accountChallenges.emailRequired')); return; }
  const revision = emailRevision;
  requesting.value = true;
  challengeId.value = ''; challengeCode.value = '';
  try {
    const result = await recoverPassword(target);
    if (disposed || emailRevision !== revision || email.value.trim() !== target) return;
    challengeId.value = result.challengeId;
    showSuccess(t('accountChallenges.recoveryAccepted'));
  } catch (error: unknown) {
    if (!disposed && emailRevision === revision && email.value.trim() === target) showProblem(error, t('accountChallenges.requestFailed'));
  } finally { requesting.value = false; }
}

async function submit(): Promise<void> {
  if (disposed || requesting.value || submitting.value) return;
  if (!challengeId.value || !challengeCode.value.trim() || !newPassword.value) {
    showWarning(t('accountChallenges.verificationRequired')); return;
  }
  if (!isIdentityPasswordValid(newPassword.value)) { showWarning(t('securitySettings.passwordInvalid')); return; }
  submitting.value = true;
  try {
    await confirmRecoverPassword({
      challengeId: challengeId.value,
      challengeCode: challengeCode.value,
      newPassword: newPassword.value
    });
    if (disposed) return;
    challengeCode.value = ''; newPassword.value = ''; challengeId.value = '';
    showSuccess(t('accountChallenges.passwordUpdated'));
    await router.replace('/login');
  } catch (error: unknown) {
    if (!disposed) showProblem(error, t('accountChallenges.recoveryFailed'));
  } finally {
    submitting.value = false;
  }
}
</script>

<template>
  <div class="art-login-page">
    <ArtLoginLeftPanel />
    <main class="art-login-page__main">
      <header class="art-login-page__topbar">
        <LocaleSelector id="recover-locale" compact />
      </header>
      <div class="art-login-page__form-wrap">
        <form class="art-login-form recover-form" aria-labelledby="recover-title" @submit.prevent="submit">
          <h1 id="recover-title" class="art-login-form__title">{{ t('accountChallenges.recoveryTitle') }}</h1>
          <p class="art-login-form__subtitle">{{ t('accountChallenges.recoveryDescription') }}</p>
          <div class="art-login-form__field">
            <label for="recover-email">{{ t('accountChallenges.email') }}</label>
            <ElInput id="recover-email" v-model="email" name="email" type="email" autocomplete="email" :disabled="submitting" :placeholder="t('accountChallenges.email')" />
          </div>
          <div class="art-login-form__field">
            <label for="recover-code">{{ t('accountChallenges.recoveryCode') }}</label>
            <div class="recover-form__code">
              <ElInput id="recover-code" v-model="challengeCode" name="challengeCode" autocomplete="one-time-code" inputmode="numeric" :disabled="requesting || submitting" :placeholder="t('accountChallenges.recoveryCode')" />
              <ElButton :loading="requesting" :disabled="submitting || !email.trim()" @click="requestCode">{{ t('accountChallenges.sendCode') }}</ElButton>
            </div>
          </div>
          <div class="art-login-form__field">
            <label for="recover-password">{{ t('accountChallenges.newPassword') }}</label>
            <ElInput id="recover-password" v-model="newPassword" name="newPassword" type="password" autocomplete="new-password" :disabled="submitting" :placeholder="t('accountChallenges.newPassword')" aria-describedby="recover-password-hint" show-password />
            <small id="recover-password-hint" class="recover-form__hint">{{ t('users.passwordInvalid') }}</small>
          </div>
          <ElButton class="art-login-form__submit" type="primary" size="large" :loading="submitting" :disabled="requesting || !challengeId" native-type="submit">{{ t('accountChallenges.updatePassword') }}</ElButton>
          <div class="recover-form__back">
            <RouterLink to="/login">{{ t('accountChallenges.backToSignIn') }}</RouterLink>
          </div>
        </form>
      </div>
    </main>
  </div>
</template>

<style scoped>
.recover-form__code {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto;
  gap: 12px;
}
.recover-form__code .el-button { height: 40px; }
.recover-form__hint { color: var(--art-gray-800); line-height: 1.6; }
.recover-form__back { margin-top: 22px; text-align: center; }
.recover-form__back a { color: var(--el-color-primary-dark-2); text-decoration: none; }
.recover-form__back a:hover { text-decoration: underline; }
@media (max-width: 380px) {
  .recover-form__code { grid-template-columns: minmax(0, 1fr); }
}
</style>
