<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { ElButton, ElForm, ElFormItem, ElInput, ElSwitch } from 'element-plus';
import { isFullNetProblemDetails, type HostTenant, type InitializeTenantIdentityRequest,
  type TenantInitialAccount, type TenantInitialMember } from '@fullnet/client-contracts';
import ArtFormDialog from '../framework/art-design/components/ArtFormDialog.vue';
import { initializeTenantIdentity } from '../api/tenants';
import { useSessionStore } from '../auth/session';
import { showError, showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';
import { useAdminI18n } from '../i18n/adminI18n';

const props = defineProps<{ tenant: HostTenant | null }>();
const open = defineModel<boolean>('open', { required: true });
const emit = defineEmits<{ changed: [] }>();
const session = useSessionStore();
const { t, locale } = useAdminI18n();
const text = (zh: string, en: string) => locale.value.startsWith('zh') ? zh : en;

const definitions = [
  { key: 'owner', label: () => t('tenantMembers.roleOwner') },
  { key: 'admin', label: () => t('tenantMembers.roleAdmin') },
  { key: 'member', label: () => t('tenantMembers.roleMember') }
] as const;
const form = ref({ owner: { selected: true, username: '', email: '' },
  admin: { selected: false, username: '', email: '' }, member: { selected: false, username: '', email: '' } });
const password = ref('');
const totp = ref('');
const saving = ref(false);
const rows = ref<TenantInitialMember[]>();
let currentRequest: AbortController | undefined;

const permitted = computed(() => session.currentUser?.isSuperAdministrator === true
  && !session.currentUser.tenantId && session.can('tenancy.tenants.initialize_identity'));
const identity = computed(() => session.currentUser
  ? [session.currentUser.id, session.currentUser.sessionId, session.currentUser.tenantId].join(':') : '');

watch(() => [open.value, props.tenant?.id, identity.value, permitted.value], () => {
  currentRequest?.abort();
  currentRequest = undefined;
  saving.value = false;
  password.value = '';
  totp.value = '';
  rows.value = undefined;
  const tenantCode = props.tenant?.identifier ?? '';
  for (const definition of definitions) {
    const field = form.value[definition.key];
    field.selected = definition.key === 'owner';
    field.username = tenantCode.slice(0, 63 - definition.key.length) + '_' + definition.key;
    field.email = '';
  }
}, { immediate: true, flush: 'sync' });

async function submit(rolesOnly = false): Promise<void> {
  const tenant = props.tenant;
  if (!open.value || !permitted.value || !tenant || saving.value) return;
  if (!password.value) {
    showWarning(text('请输入当前平台账号的密码。', 'Enter your current platform account password.'));
    return;
  }
  const body: InitializeTenantIdentityRequest = { currentPassword: password.value, totpCode: totp.value.trim() || undefined };
  if (!rolesOnly) {
    for (const { key } of definitions) {
      const field = form.value[key];
      if (!field.selected) continue;
      const account: TenantInitialAccount = { username: field.username.trim() };
      if (field.email.trim()) account.email = field.email.trim();
      if (!account.username) {
        showWarning(text('请填写所选成员的用户名。', 'Enter a username for each selected member.'));
        return;
      }
      body[key] = account;
    }
  }

  const controller = new AbortController();
  currentRequest = controller;
  saving.value = true;
  try {
    const result = await initializeTenantIdentity(tenant.id, body, controller.signal);
    if (controller.signal.aborted) return;
    rows.value = result;
    emit('changed');
    showSuccess(rolesOnly
      ? text('已初始化默认角色。', 'Default roles are ready.')
      : text('已保存首批成员配置。', 'Initial members were saved.'));
  } catch (error: unknown) {
    if (controller.signal.aborted) return;
    if (isFullNetProblemDetails(error)) showProblem(error, text('初始化租户身份失败。', 'Tenant identity setup failed.'));
    else showError(text('未能确认结果，请核对租户成员或用相同配置重试。', 'Unable to confirm the result. Check tenant members or retry with the same details.'));
  } finally {
    if (currentRequest === controller) {
      password.value = '';
      totp.value = '';
      saving.value = false;
      currentRequest = undefined;
    }
  }
}
</script>

<template>
  <ArtFormDialog
    v-model:open="open"
    :title="text('初始化租户身份', 'Set up tenant identities')"
    :saving="saving"
    :show-confirm="permitted && !rows"
    :confirm-label="text('验证并设置成员', 'Verify and set up members')"
    :cancel-label="t('users.cancel')"
    confirm-test-id="tenant-identity-setup-submit"
    @confirm="submit()"
  >
    <template v-if="permitted && tenant">
      <p><strong>{{ tenant.name }}</strong> · {{ tenant.identifier }}</p>
      <template v-if="rows">
        <p v-if="!rows.length">{{ text('所有者、管理员、成员三类默认角色已就绪。', 'The Owner, Admin and Member roles are ready.') }}</p>
        <ul v-else>
          <li v-for="row in rows" :key="row.userId">
            {{ row.username }} · {{ t(`tenantMembers.role${row.memberRole}`) }} ·
            {{ row.status === 'Active' ? text('成员已激活', 'Membership active') : text('席位激活处理中', 'Seat activation pending') }}
            <span v-if="row.setPasswordByEmail">
              · {{ text('请通过登录页「忘记密码」验证邮箱并设置密码', 'Use Forgot password to verify the email address and set a password') }}
            </span>
          </li>
        </ul>
      </template>
      <template v-else>
        <p>{{ text('填写已有用户名可复用账号。填写邮箱将创建新账号，由接收人自行验证邮箱并设置密码。', 'An existing username reuses that account. Enter an email address to create a new account whose recipient verifies the address and sets a password.') }}</p>
        <ElForm :disabled="saving" label-position="top">
          <fieldset v-for="definition in definitions" :key="definition.key" class="identity-setup-role">
            <legend>{{ definition.label() }}</legend>
            <ElSwitch v-if="definition.key !== 'owner'" v-model="form[definition.key].selected" :aria-label="definition.label()" />
            <template v-if="form[definition.key].selected">
              <ElFormItem :label="text('用户名', 'Username')" required>
                <ElInput v-model="form[definition.key].username" maxlength="64" :aria-label="definition.label() + ' ' + text('用户名', 'Username')" />
              </ElFormItem>
              <ElFormItem :label="text('新账号邮箱（可选）', 'New account email (optional)')">
                <ElInput v-model="form[definition.key].email" type="email" maxlength="256"
                  :aria-label="definition.label() + ' ' + text('新账号邮箱', 'New account email')" />
              </ElFormItem>
            </template>
          </fieldset>
          <ElFormItem :label="text('当前平台账号密码', 'Current platform account password')" required>
            <ElInput v-model="password" type="password" autocomplete="current-password" />
          </ElFormItem>
          <ElFormItem :label="text('TOTP 验证码（生产环境需要）', 'TOTP code (required in production)')">
            <ElInput v-model="totp" inputmode="numeric" autocomplete="one-time-code" maxlength="6" />
          </ElFormItem>
        </ElForm>
        <ElButton :disabled="saving" @click="submit(true)">{{ text('仅初始化默认角色', 'Initialize roles only') }}</ElButton>
      </template>
    </template>
  </ArtFormDialog>
</template>

<style scoped>
.identity-setup-role {
  margin: 0 0 1rem;
  border: 1px solid var(--el-border-color);
  border-radius: var(--el-border-radius-base);
  padding: 0.5rem 1rem 0;
}
</style>
