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
    width="min(880px, calc(100vw - 32px))"
    @confirm="submit()"
  >
    <template v-if="permitted && tenant">
      <div class="identity-setup">
        <div class="identity-setup__tenant">
          <strong>{{ tenant.name }}</strong>
          <span>{{ tenant.identifier }}</span>
        </div>

        <template v-if="rows">
          <div v-if="!rows.length" class="identity-setup__hint">
            {{ text('所有者、管理员、成员三类默认角色已就绪。', 'The Owner, Admin and Member roles are ready.') }}
          </div>
          <ul v-else class="identity-setup__result">
            <li v-for="row in rows" :key="row.userId" class="identity-setup__result-item">
              <div class="identity-setup__result-head">
                <strong>{{ row.username }}</strong>
                <span class="identity-setup__badge">{{ t(`tenantMembers.role${row.memberRole}`) }}</span>
                <span class="identity-setup__result-status">
                  {{ row.status === 'Active' ? text('成员已激活', 'Membership active') : text('席位激活处理中', 'Seat activation pending') }}
                </span>
              </div>
              <p v-if="row.setPasswordByEmail" class="identity-setup__result-note">
                {{ text('请通过登录页「忘记密码」验证邮箱并设置密码', 'Use Forgot password to verify the email address and set a password') }}
              </p>
            </li>
          </ul>
        </template>

        <template v-else>
          <p class="identity-setup__hint">
            {{ text('填写已有用户名可复用账号。填写邮箱将创建新账号，由接收人自行验证邮箱并设置密码。', 'An existing username reuses that account. Enter an email address to create a new account whose recipient verifies the address and sets a password.') }}
          </p>

          <ElForm :disabled="saving" label-position="top" class="identity-setup__form">
            <div class="identity-setup__grid">
              <section
                v-for="definition in definitions"
                :key="definition.key"
                class="identity-setup-role"
                :class="{ 'identity-setup-role--owner': definition.key === 'owner' }"
              >
                <header class="identity-setup-role__header">
                  <div class="identity-setup-role__title">
                    <span>{{ definition.label() }}</span>
                    <span v-if="definition.key === 'owner'" class="identity-setup__badge">
                      {{ text('必选', 'Required') }}
                    </span>
                  </div>
                  <ElSwitch
                    v-if="definition.key !== 'owner'"
                    v-model="form[definition.key].selected"
                    :aria-label="definition.label()"
                  />
                </header>

                <div v-if="form[definition.key].selected" class="identity-setup-role__fields">
                  <ElFormItem :label="text('用户名', 'Username')" required>
                    <ElInput v-model="form[definition.key].username" maxlength="64"
                      :aria-label="definition.label() + ' ' + text('用户名', 'Username')" />
                  </ElFormItem>
                  <ElFormItem :label="text('新账号邮箱（可选）', 'New account email (optional)')">
                    <ElInput v-model="form[definition.key].email" type="email" maxlength="256"
                      :aria-label="definition.label() + ' ' + text('新账号邮箱', 'New account email')" />
                  </ElFormItem>
                </div>
                <p v-else class="identity-setup-role__disabled">
                  {{ text('未启用', 'Not enabled') }}
                </p>
              </section>
            </div>

            <div class="identity-setup__credentials">
              <ElFormItem :label="text('当前平台账号密码', 'Current platform account password')" required>
                <ElInput v-model="password" type="password" autocomplete="current-password" />
              </ElFormItem>
              <ElFormItem :label="text('TOTP 验证码（生产环境需要）', 'TOTP code (required in production)')">
                <ElInput v-model="totp" inputmode="numeric" autocomplete="one-time-code" maxlength="6" />
              </ElFormItem>
            </div>
          </ElForm>

          <div class="identity-setup__actions">
            <ElButton text type="primary" :disabled="saving" @click="submit(true)">
              {{ text('仅初始化默认角色', 'Initialize roles only') }}
            </ElButton>
          </div>
        </template>
      </div>
    </template>
  </ArtFormDialog>
</template>

<style scoped>
.identity-setup {
  max-height: calc(100vh - 280px);
  max-height: calc(100dvh - 280px);
  overflow-y: auto;
  padding-right: 4px;
}

.identity-setup__tenant {
  display: flex;
  align-items: baseline;
  gap: 8px;
  margin-bottom: 12px;
}

.identity-setup__tenant strong {
  font-size: 15px;
}

.identity-setup__tenant span {
  color: var(--el-text-color-secondary);
  font-family: var(--el-font-family-mono, monospace);
  font-size: 12px;
}

.identity-setup__hint {
  margin: 0 0 14px;
  padding: 10px 12px;
  border-radius: 6px;
  background: var(--el-fill-color-light);
  color: var(--el-text-color-regular);
  font-size: 13px;
  line-height: 1.6;
}

.identity-setup__grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 12px;
}

.identity-setup-role {
  border: 1px solid var(--el-border-color-light);
  border-radius: 8px;
  padding: 12px;
  background: var(--el-bg-color);
}

.identity-setup-role--owner {
  grid-column: 1 / -1;
  border-color: var(--el-color-primary-light-5);
  background: var(--el-color-primary-light-9);
}

.identity-setup-role__header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  margin-bottom: 8px;
}

.identity-setup-role__title {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 13px;
  font-weight: 600;
}

.identity-setup-role__fields {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 0 12px;
}

.identity-setup-role__disabled {
  margin: 4px 0 6px;
  color: var(--el-text-color-placeholder);
  font-size: 12px;
}

.identity-setup__badge {
  padding: 0 6px;
  border-radius: 999px;
  background: var(--el-color-primary-light-8);
  color: var(--el-color-primary-dark-2);
  font-size: 11px;
  font-weight: 500;
  line-height: 18px;
}

.identity-setup__form :deep(.el-form-item) {
  margin-bottom: 12px;
}

.identity-setup__credentials {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 0 12px;
  margin-top: 14px;
}

.identity-setup__actions {
  display: flex;
  justify-content: flex-end;
}

.identity-setup__result {
  display: grid;
  gap: 8px;
  margin: 0;
  padding: 0;
  list-style: none;
}

.identity-setup__result-item {
  padding: 10px 12px;
  border: 1px solid var(--el-border-color-light);
  border-radius: 8px;
}

.identity-setup__result-head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}

.identity-setup__result-status {
  color: var(--el-text-color-secondary);
  font-size: 12px;
}

.identity-setup__result-note {
  margin: 6px 0 0;
  color: var(--el-text-color-secondary);
  font-size: 12px;
  line-height: 1.5;
}

@media (max-width: 720px) {
  .identity-setup__grid,
  .identity-setup__credentials,
  .identity-setup-role__fields {
    grid-template-columns: 1fr;
  }

  .identity-setup-role--owner {
    grid-column: auto;
  }
}
</style>
