<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { ElAlert, ElButton, ElInput } from 'element-plus';
import { isGuid } from '@fullnet/client-contracts';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';
import { registerAccount, requestEmailChallenge, verifyInvitation } from '../api/public-auth';
import ArtLoginLeftPanel from '../framework/art-design/auth/ArtLoginLeftPanel.vue';
import LocaleSelector from '../i18n/LocaleSelector.vue';
import { isIdentityPasswordValid } from '../auth/identity-password-policy';
import { useAdminI18n } from '../i18n/adminI18n';
import { accountSelfServiceText } from '../i18n/account-self-service';
import { invitationOnboardingText } from '../i18n/invitation-onboarding';
import { rememberRegistrationInvitation, readRegistrationInvitation, forgetRegistrationInvitation } from '../auth/registration-invitation';

const RegistrationEmailVerification = 1;
const InvitationEmailVerification = 3;

const route = useRoute();
const router = useRouter();
const email = ref('');
const password = ref('');
const displayName = ref('');
const challengeId = ref('');
const challengeCode = ref('');
const invitationId = ref('');
const invitationToken = ref('');
const registrationWayId = ref('');
const invitationChecking = ref(false);
const invitationVerified = ref(false);
const invitationInvalid = ref(false);
const entryReady = computed(() => !invitationInvalid.value && (invitationId.value ? invitationVerified.value : !!registrationWayId.value));
const submitting = ref(false);
const sending = ref(false);
const { locale, t } = useAdminI18n();
const text = (key: Parameters<typeof accountSelfServiceText>[1]) => accountSelfServiceText(locale.value, key);

let disposed = false, emailRevision = 0, entryRevision = 0;
onBeforeUnmount(() => { disposed = true; });
watch(email, () => { emailRevision++; challengeId.value = ''; challengeCode.value = ''; }, { flush: 'sync' });

onMounted(loadEntry);
// Vue Router 会复用同一路径的组件。剥离邀请参数时保留当前校验，打开另一入口时作废旧表单。
watch(() => route.query, (query, previous) => {
  if (route.path !== '/register') return;
  if (!Object.keys(query).length && (previous.invitationId !== undefined || previous.invitationToken !== undefined)) return;
  void loadEntry();
});

async function loadEntry(): Promise<void> {
  const entry = ++entryRevision;
  emailRevision++;
  email.value = password.value = displayName.value = challengeId.value = challengeCode.value = '';
  invitationId.value = invitationToken.value = registrationWayId.value = '';
  invitationChecking.value = invitationVerified.value = invitationInvalid.value = false;
  sending.value = submitting.value = false;
  // 链接只选择注册路径；方式启用、目标租户及分配规则仍由服务端权威校验。
  const queryWay = route.query.registrationWayId;
  if (isGuid(queryWay) && queryWay !== '00000000-0000-0000-0000-000000000000') registrationWayId.value = queryWay;
  const queryToken = typeof route.query.invitationToken === 'string' ? route.query.invitationToken : '';
  const queryId = typeof route.query.invitationId === 'string' ? route.query.invitationId : '';
  if ((route.query.invitationToken !== undefined || route.query.invitationId !== undefined)
      && (!queryToken.trim() || !isGuid(queryId) || queryId === '00000000-0000-0000-0000-000000000000')) {
    forgetRegistrationInvitation();
    invitationInvalid.value = true;
    await router.replace({ path: route.path });
    return;
  }
  if (queryToken && queryId) {
    invitationChecking.value = true;
    rememberRegistrationInvitation({ invitationId: queryId, invitationToken: queryToken });
    await router.replace({ path: route.path });
    if (disposed || entry !== entryRevision) return;
  }

  // 明确的方式链接不得复用先前放弃的邀请；无参数页面仍可恢复已剥离 URL 凭据的邀请。
  if (!queryToken && !queryId && route.query.registrationWayId !== undefined) {
    forgetRegistrationInvitation();
    return;
  }
  const parsed = queryId && queryToken ? { invitationId: queryId, invitationToken: queryToken } : readRegistrationInvitation();

  if (!parsed?.invitationId || !parsed.invitationToken) {
    return;
  }

  invitationToken.value = parsed.invitationToken;
  invitationId.value = parsed.invitationId;
  invitationChecking.value = true;
  try {
    const info = await verifyInvitation(parsed.invitationId, parsed.invitationToken);
    if (disposed || entry !== entryRevision) return;
    email.value = info.email;
    registrationWayId.value = info.registrationWayId;
    invitationVerified.value = true;
  } catch (error: unknown) {
    if (disposed || entry !== entryRevision) return;
    forgetRegistrationInvitation();
    invitationInvalid.value = true;
    showProblem(error, text('invalidInvitation'));
  } finally {
    if (entry === entryRevision) invitationChecking.value = false;
  }
}

async function sendChallenge(): Promise<void> {
  if (disposed || sending.value || submitting.value || invitationChecking.value || !email.value.trim() || !entryReady.value) return;
  const requestedEmail = email.value, revision = emailRevision, entry = entryRevision;
  sending.value = true;
  // 重发可能已经在服务端替换旧码，响应未知时也不能继续提交旧挑战。
  challengeId.value = '';
  challengeCode.value = '';
  const purpose = invitationId.value ? InvitationEmailVerification : RegistrationEmailVerification;
  try {
    const result = await requestEmailChallenge(requestedEmail, purpose, invitationId.value || undefined, invitationToken.value || undefined);
    if (disposed || emailRevision !== revision || email.value !== requestedEmail) return;
    challengeId.value = result.challengeId;
    showSuccess(text('sent'));
  } catch (error: unknown) {
    if (!disposed && emailRevision === revision && email.value === requestedEmail) showProblem(error, t('accountChallenges.requestFailed'));
  } finally {
    if (entry === entryRevision) sending.value = false;
  }
}

async function submit(): Promise<void> {
  if (disposed || submitting.value || sending.value || invitationChecking.value) return;
  if (!entryReady.value) { showWarning(text('entryRequired')); return; }
  if (!challengeId.value || !challengeCode.value.trim()) {
    showWarning(text('required'));
    return;
  }

  if (!isIdentityPasswordValid(password.value)) {
    showWarning(t('users.passwordInvalid'));
    return;
  }
  const entry = entryRevision;
  submitting.value = true;
  try {
    await registerAccount({
      email: email.value,
      password: password.value,
      displayName: displayName.value,
      challengeId: challengeId.value,
      challengeCode: challengeCode.value,
      registrationWayId: registrationWayId.value || undefined,
      invitationId: invitationId.value || undefined,
      invitationToken: invitationToken.value || undefined
    });
    if (disposed || entry !== entryRevision) return;
    forgetRegistrationInvitation();
    showSuccess(text('registered'));
    await router.replace('/login?redirect=/tenant-context');
  } catch (error: unknown) {
    if (!disposed && entry === entryRevision) showProblem(error, text('registerFailed'));
  } finally {
    if (entry === entryRevision) submitting.value = false;
  }
}
</script>

<template>
  <div class="art-login-page">
    <ArtLoginLeftPanel />
    <main class="art-login-page__main">
      <header class="art-login-page__topbar">
        <LocaleSelector id="register-locale" compact />
      </header>
      <div class="art-login-page__form-wrap">
        <form class="art-login-form register-form" aria-labelledby="register-title" @submit.prevent="submit">
          <h1 id="register-title" class="art-login-form__title">{{ text('registerTitle') }}</h1>
          <ElAlert v-if="!entryReady" :title="text(invitationChecking ? 'checkingInvitation' : invitationInvalid ? 'invalidInvitation' : 'entryRequired')"
            :type="invitationInvalid ? 'error' : 'info'" :closable="false" show-icon />
          <div class="art-login-form__field">
            <label for="register-name">{{ text('displayName') }}</label>
            <ElInput id="register-name" v-model="displayName" name="displayName" autocomplete="name" :placeholder="text('displayName')" :disabled="submitting" />
          </div>
          <div class="art-login-form__field">
            <label for="register-email">{{ text('email') }}</label>
            <ElInput id="register-email" v-model="email" name="email" autocomplete="email" type="email" :placeholder="text('email')"
              :readonly="invitationVerified" :disabled="submitting || invitationChecking" />
          </div>
          <div class="art-login-form__field">
            <label for="register-code">{{ text('code') }}</label>
            <div class="register-form__code">
              <ElInput id="register-code" v-model="challengeCode" name="challengeCode" autocomplete="one-time-code" inputmode="numeric"
                :placeholder="text('code')" :disabled="sending || submitting" />
              <ElButton :loading="sending" :disabled="submitting || invitationChecking || !email.trim() || !entryReady" @click="sendChallenge">{{ text('send') }}</ElButton>
            </div>
          </div>
          <div class="art-login-form__field">
            <label for="register-password">{{ text('password') }}</label>
            <ElInput id="register-password" v-model="password" name="password" autocomplete="new-password" type="password"
              :placeholder="text('password')" aria-describedby="register-password-hint" :disabled="submitting" show-password />
            <small id="register-password-hint">{{ t('users.passwordInvalid') }}</small>
          </div>
          <ElButton class="art-login-form__submit" type="primary" size="large" native-type="submit" :loading="submitting"
            :disabled="sending || invitationChecking || !entryReady || !challengeId || !challengeCode.trim()">{{ text('register') }}</ElButton>
          <div class="art-login-form__links">
            <ElButton link @click="router.replace('/login')">{{ text('back') }}</ElButton>
            <ElButton v-if="invitationVerified" link data-testid="invitation-existing-account" @click="router.replace('/login?redirect=/tenant-context')">{{ invitationOnboardingText(locale, 'existing') }}</ElButton>
          </div>
        </form>
      </div>
    </main>
  </div>
</template>

<style scoped>
.register-form .art-login-form__title, .register-form .el-alert { margin-bottom: 18px; }
.register-form__code { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 12px; }
.register-form__code .el-button { height: 40px; }
#register-password-hint { color: var(--art-gray-800); line-height: 1.6; }
.register-form .art-login-form__links { flex-wrap: wrap; justify-content: center; }
.register-form .art-login-form__links .el-button { margin: 0; min-height: 32px; white-space: normal; }
@media (max-width: 380px) {
  .register-form__code { grid-template-columns: minmax(0, 1fr); }
}
</style>
