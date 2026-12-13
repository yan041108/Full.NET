import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { createMemoryHistory, createRouter } from 'vue-router';
import TenantContextView from './TenantContextView.vue';
import { useSessionStore } from '../auth/session';
import { acceptMyTenantInvitation, acceptTenantInvitationByToken, listMyTenantInvitations } from '../api/my-tenant-invitations';
import { forgetRegistrationInvitation, readRegistrationInvitation, rememberRegistrationInvitation } from '../auth/registration-invitation';
import { showProblem, showSuccess } from '../feedback/fullNetMessage';

vi.mock('../api/my-tenant-invitations', () => ({
  acceptMyTenantInvitation: vi.fn(), acceptTenantInvitationByToken: vi.fn(), listMyTenantInvitations: vi.fn()
}));
vi.mock('../feedback/fullNetMessage', () => ({ showSuccess: vi.fn(), showWarning: vi.fn(), showProblem: vi.fn() }));

const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf294';
const invitation = { id: tenantId, tenantId, tenantName: '测试企业', targetEmail: 'member@example.test',
  memberRole: 'Member', status: 'Pending' as const, expiresAtUtc: '2030-01-01T00:00:00Z', createdAtUtc: '2026-12-01T00:00:00Z' };
const token = 'invitation-for-member-fixture';
const success = { memberId: tenantId, userId: 'user-id', tenantId, memberRole: 'Member', status: 'Active' };
const page = { items: [invitation], total: 1, pageSize: 20, page: 1 };
const empty = { ...page, items: [], total: 0 };
const list = vi.mocked(listMyTenantInvitations);

beforeEach(() => {
  vi.resetAllMocks();
  list.mockResolvedValue(empty);
});
afterEach(() => { forgetRegistrationInvitation(); });

function mountMember() {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.$patch({ state: 'authenticated', currentUser: {
    id: 'user-id', username: 'member', displayName: '普通成员', tenantId: null, scope: 'host', actorScope: 'host',
    isSuperAdministrator: false, sessionId: 'session-id', permissions: ['tenancy.tenants.read'], preferredLocale: 'zh-CN',
    passwordChangeRequired: false, profileVersion: 1
  } });
  const reload = vi.spyOn(session, 'reloadContext').mockResolvedValue(undefined);
  const wrapper = mount(TenantContextView, { global: { plugins: [pinia] } });
  return { session, reload, wrapper };
}

describe('Vue 租户上下文页面', () => {
  it('列表加载失败显示重试提示，刷新后恢复邀请，不误报为空', async () => {
    list.mockRejectedValueOnce(new Error('offline')).mockResolvedValueOnce(page);
    const { wrapper } = mountMember();
    await flushPromises();
    const card = wrapper.get('[data-testid="my-tenant-invitations"]');
    expect(card.get('[role="alert"]').text()).toContain('加载失败');
    expect(card.text()).not.toContain('当前没有待接受');
    await card.get('[data-testid="refresh-my-invitations"]').trigger('click');
    await flushPromises();
    expect(card.text()).toContain(invitation.targetEmail);
    wrapper.unmount();
  });

  it('接受绑定邀请和令牌提交互斥，回执成功后的刷新失败只提示刷新', async () => {
    list.mockResolvedValueOnce(page).mockRejectedValueOnce(new Error('offline'));
    const pending = Promise.withResolvers<typeof success>();
    vi.mocked(acceptMyTenantInvitation).mockReturnValueOnce(pending.promise);
    rememberRegistrationInvitation({ invitationId: invitation.id, invitationToken: token });
    const { wrapper } = mountMember();
    await flushPromises();
    await wrapper.get('[data-testid="accept-tenant-invitation"]').trigger('click');
    const byToken = wrapper.get('[data-testid="accept-tenant-invitation-token"]');
    expect(byToken.attributes('disabled')).toBeDefined();
    await byToken.trigger('click');
    expect(acceptTenantInvitationByToken).not.toHaveBeenCalled();
    pending.resolve(success);
    await flushPromises();
    expect(acceptMyTenantInvitation).toHaveBeenCalledWith(invitation.id);
    expect(showSuccess).toHaveBeenCalledOnce();
    expect(showProblem).not.toHaveBeenCalled();
    expect(readRegistrationInvitation()).toBeUndefined();
    expect(wrapper.get('[role="alert"]').text()).toContain('加载失败');
    wrapper.unmount();
  });

  it('换账号后旧邀请列表及一次性凭据不再显示', async () => {
    const previous = Promise.withResolvers<typeof page>();
    list.mockReturnValueOnce(previous.promise);
    rememberRegistrationInvitation({ invitationId: invitation.id, invitationToken: token });
    const { session, wrapper } = mountMember();
    session.currentUser = { ...session.currentUser!, id: 'other', sessionId: 'other-session' };
    previous.resolve(page);
    await flushPromises();
    expect(wrapper.text()).not.toContain(invitation.targetEmail);
    expect(readRegistrationInvitation()).toBeUndefined();
    expect(wrapper.get<HTMLInputElement>('[data-testid="my-tenant-invitations"] input').element.value).toBe('');
    wrapper.unmount();
  });

  it('旧账号的接受回执不能清除新账号的邀请或刷新其企业列表', async () => {
    const pending = Promise.withResolvers<typeof success>();
    vi.mocked(acceptTenantInvitationByToken).mockReturnValueOnce(pending.promise);
    rememberRegistrationInvitation({ invitationId: invitation.id, invitationToken: token });
    const { session, wrapper, reload } = mountMember();
    await flushPromises();
    await wrapper.get('[data-testid="accept-tenant-invitation-token"]').trigger('click');
    expect(acceptTenantInvitationByToken).toHaveBeenCalledWith(token);
    session.currentUser = { ...session.currentUser!, id: 'other', sessionId: 'other-session' };
    rememberRegistrationInvitation({ invitationId: 'other', invitationToken: 'different-token-for-other' });
    pending.resolve(success);
    await flushPromises();
    expect(readRegistrationInvitation()?.invitationId).toBe('other');
    expect(reload).not.toHaveBeenCalled();
    expect(showSuccess).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('展示可信上下文并通过 Store 发起租户切换', async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    const session = useSessionStore();
    session.$patch({
      state: 'authenticated',
      currentUser: {
        id: 'user-id', username: 'admin', displayName: '系统管理员',
        tenantId: null, actorScope: 'host', scope: 'host',
        isSuperAdministrator: true,
        permissions: ['tenancy.tenants.read', 'tenancy.tenants.switch'],
        sessionId: 'session-id', preferredLocale: 'zh-CN', profileVersion: 1
      },
      availableTenants: [{
        id: tenantId, identifier: 'acme', name: 'Acme Corporation',
        domain: 'acme.localhost'
      }]
    });
    const switchTenant = vi.spyOn(session, 'switchTenant')
      .mockResolvedValue(undefined);
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{ path: '/', component: { template: '<div />' } }]
    });
    await router.push('/tenant-context');

    const wrapper = mount(TenantContextView, {
      global: { plugins: [pinia, router] },
      attachTo: document.body
    });
    await flushPromises();

    const button = document.querySelector(`[data-tenant-id="${tenantId}"]`) as HTMLElement;
    expect(button).not.toBeNull();
    await button.click();
    await flushPromises();

    expect(wrapper.text()).toContain('Full.NET Host');
    expect(wrapper.text()).toContain('Acme Corporation');
    expect(switchTenant).toHaveBeenCalledWith(tenantId);
    expect(router.currentRoute.value.path).toBe('/');
    wrapper.unmount();
  });

  it('没有切换权限时不呈现操作按钮', async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    const session = useSessionStore();
    session.$patch({
      state: 'authenticated',
      currentUser: {
        id: 'user-id', username: 'viewer', displayName: '只读管理员',
        tenantId: null, actorScope: 'host', scope: 'host',
        isSuperAdministrator: false,
        permissions: ['tenancy.tenants.read'], sessionId: 'session-id',
        preferredLocale: 'zh-CN', profileVersion: 1
      },
      availableTenants: [{
        id: tenantId, identifier: 'acme', name: 'Acme Corporation',
        domain: 'acme.localhost'
      }]
    });

    const wrapper = mount(TenantContextView, {
      global: { plugins: [pinia] },
      attachTo: document.body
    });
    await flushPromises();

    expect(document.querySelector('[data-tenant-id]')).toBeNull();
    wrapper.unmount();
  });
});
