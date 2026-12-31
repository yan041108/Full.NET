import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { nextTick } from 'vue';
import { createMemoryHistory } from 'vue-router';
import { createPinia, setActivePinia } from 'pinia';
import { ElConfigProvider, ElOption } from 'element-plus';
import App from './App.vue';
// 本例验证路由授权边界；提前加载真实页面，避免将 Vite 冷编译计入行为测试时限。
import './views/SecuritySettingsView.vue';
import { createAppRouter } from './router';
import { useSessionStore } from './auth/session';
import { useAdminI18n } from './i18n/adminI18n';

const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf294';

function createAuthenticatedPinia() {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.$patch({
    state: 'authenticated',
    currentUser: {
      id: 'user-id', username: 'admin', displayName: '系统管理员',
      tenantId: null, actorScope: 'host', scope: 'host',
      isSuperAdministrator: true,
      permissions: ['platform.dashboard.read', 'tenancy.tenants.read'],
      sessionId: 'session-id', preferredLocale: 'zh-CN', profileVersion: 1
    },
    navigation: [{
      id: 'overview', parentId: null, routeName: 'overview', path: '/',
      componentKey: 'overview', title: 'SERVER CONTROLLED TITLE',
      caption: 'SERVER CONTROLLED CAPTION',
      icon: 'dashboard', order: 10,
      requiredPermission: 'platform.dashboard.read', children: []
    }, {
      id: 'tenant-context', parentId: null, routeName: 'tenant-context',
      path: '/tenant-context', componentKey: 'tenant-context',
      title: '租户上下文', caption: '进入租户或返回 Host',
      icon: 'building', order: 20,
      requiredPermission: 'tenancy.tenants.read', children: []
    }],
    availableTenants: [{
      id: tenantId,
      identifier: 'acme',
      name: 'Acme Corporation',
      domain: 'acme.localhost'
    }]
  });
  return pinia;
}

/** 等待真实异步布局完成，避免把空占位节点当成可验收的页面。 */
async function waitForShell(wrapper: VueWrapper) {
  await vi.dynamicImportSettled();
  await flushPromises();
  expect(wrapper.find('.art-admin-shell').exists()).toBe(true);
}

describe('Vue 管理端壳层', () => {
  it.each([true, false])('登录落点跳过第一项分组目录，按当前权限选择页面：工作台=%s', async hasOverview => {
    const pinia = createAuthenticatedPinia();
    const session = useSessionStore();
    const children = hasOverview ? [...session.navigation] : session.navigation.filter(node => node.path !== '/');
    const directory = { ...session.navigation[0]!, id: 'platform-directory',
      routeName: 'platform-directory', path: '/platform', menuType: 'directory', children };
    session.navigation = [directory];
    session.state = 'anonymous';
    const router = createAppRouter(createMemoryHistory(), pinia);
    await router.push('/login');
    await router.isReady();
    const wrapper = mount(App, { global: { plugins: [pinia, router], stubs: { RouterView: true } } });
    try {
      session.state = 'authenticated';
      await vi.waitFor(() => expect(router.currentRoute.value.path).toBe(hasOverview ? '/' : '/tenant-context'));
    } finally { wrapper.unmount(); }
  });

  it.each([
    ['/tenant-context', true, '/tenant-context'],
    ['//evil.test', true, '/'],
    ['/tenant-context', false, '/']
  ])('密码登录后仅接续已授权的固定目标 %s', async (destination, authorized, expected) => {
    const pinia = createAuthenticatedPinia(), session = useSessionStore(); session.state = 'anonymous';
    if (!authorized) session.currentUser!.permissions = ['platform.dashboard.read'];
    const router = createAppRouter(createMemoryHistory(), pinia);
    await router.push({ path: '/login', query: { redirect: destination } }); await router.isReady();
    const wrapper = mount(App, { global: { plugins: [pinia, router], stubs: { RouterView: true } } });
    session.state = 'authenticated';
    try { await vi.dynamicImportSettled(); await flushPromises(); await vi.waitFor(() => expect(router.currentRoute.value.path).toBe(expected), { timeout: 5000 }); }
    finally { wrapper.unmount(); }
  }, 10_000);
  beforeEach(() => {
    localStorage.clear();
    useAdminI18n().setLocale('zh-CN');
  });

  it('保留已授权大屏详情，撤销编辑权限后离开详情', async () => {
    const pinia = createAuthenticatedPinia();
    const session = useSessionStore();
    session.currentUser!.isSuperAdministrator = false;
    session.currentUser!.permissions = ['platform.dashboard.read', 'goview.projects.read', 'goview.projects.update'];
    session.navigation.push({ id: 'goview-projects', parentId: null, routeName: 'goview-projects', path: '/goview/projects',
      componentKey: 'goview-projects', title: '大屏', caption: '大屏', icon: 'dashboard', order: 30,
      requiredPermission: 'goview.projects.read', children: [] });
    const router = createAppRouter(createMemoryHistory(), pinia);
    const target = '/goview/projects/01936c8a-7b3e-7c5d-9f2a-1b2c3d4e5f60/edit';
    await router.push(target); await router.isReady();
    const wrapper = mount(App, { global: { plugins: [pinia, router], stubs: { RouterView: true } } });
    try {
      await nextTick(); await nextTick();
      expect(router.currentRoute.value.path).toBe(target);
      session.currentUser!.permissions = ['platform.dashboard.read', 'goview.projects.read'];
      await vi.waitFor(() => expect(router.currentRoute.value.path).toBe('/'));
    } finally { wrapper.unmount(); }
  });

  it('展示服务端导航、Host 上下文和可用租户', async () => {
    const pinia = createAuthenticatedPinia();
    const router = createAppRouter(createMemoryHistory(), pinia);
    await router.push('/');
    await router.isReady();

    const wrapper = mount(App, {
      global: { plugins: [pinia, router] }
    });
    await waitForShell(wrapper);

    expect(wrapper.findComponent(ElConfigProvider).exists()).toBe(true);
    expect(wrapper.text()).toContain('Full.NET');
    expect(wrapper.findAllComponents(ElOption).some(option =>
      option.props('label') === 'Full.NET Host'
    )).toBe(true);
    expect(wrapper.findAllComponents(ElOption).some(option =>
      option.props('label') === 'Acme Corporation'
    )).toBe(true);
    expect(wrapper.text()).toContain('工作台');
    expect(wrapper.text()).toContain('租户上下文');
    expect(wrapper.get('.art-user-menu__trigger').attributes('aria-label')).toBe('系统管理员');
    expect(wrapper.text()).not.toContain('身份权限');
  });

  it('强制改密时空导航不会把账户安全页重定向到 403', async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    const session = useSessionStore();
    session.$patch({
      state: 'authenticated',
      currentUser: {
        id: 'user-id',
        username: 'e2e_user',
        displayName: 'E2E',
        tenantId: null,
        actorScope: 'host',
        scope: 'host',
        isSuperAdministrator: false,
        passwordChangeRequired: true,
        permissions: [],
        sessionId: 'session-id',
        preferredLocale: 'zh-CN',
        profileVersion: 1
      },
      navigation: []
    });
    const router = createAppRouter(createMemoryHistory(), pinia);
    await router.push('/account/security?forced=1');
    await router.isReady();

    const reloadContext = vi.fn().mockResolvedValue(undefined);
    session.reloadContext = reloadContext;

    const wrapper = mount(App, {
      global: { plugins: [pinia, router] }
    });
    await waitForShell(wrapper);
    await nextTick();
    await nextTick();

    expect(router.currentRoute.value.path).toBe('/account/security');
    expect(wrapper.text()).not.toContain('没有访问权限');
    expect(reloadContext).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('首次登录成功后直接进入改密页', async () => {
    const pinia = createAuthenticatedPinia();
    const session = useSessionStore(pinia);
    session.state = 'anonymous';
    const router = createAppRouter(createMemoryHistory(), pinia);
    await router.push('/login');
    const wrapper = mount(App, { global: { plugins: [pinia, router] } });
    session.$patch({ state: 'authenticated', currentUser: { passwordChangeRequired: true }, navigation: [] });
    await vi.waitFor(() => expect(router.currentRoute.value.fullPath).toBe('/account/security?forced=1'));
    wrapper.unmount();
  });

  it('403 路由呈现权限错误页', async () => {
    const pinia = createAuthenticatedPinia();
    const router = createAppRouter(createMemoryHistory(), pinia);
    await router.push('/403');
    await router.isReady();

    const wrapper = mount(App, {
      global: { plugins: [pinia, router] }
    });
    await waitForShell(wrapper);

    expect(wrapper.text()).toContain('没有访问权限');
    expect(wrapper.text()).toContain('403');
  }, 10_000);

  it('切换语言后更新可信导航、文档语义和页面标题', async () => {
    const pinia = createAuthenticatedPinia();
    const session = useSessionStore();
    session.changeLocale = async locale => {
      useAdminI18n().setLocale(locale);
    };
    const router = createAppRouter(createMemoryHistory(), pinia);
    await router.push('/');
    await router.isReady();
    const wrapper = mount(App, {
      attachTo: document.body,
      global: { plugins: [pinia, router] }
    });
    await waitForShell(wrapper);

    expect(wrapper.get('.skip-link').attributes('href')).toBe('#main-content');
    await wrapper.get('.skip-link').trigger('click');
    expect(document.activeElement).toBe(wrapper.get('#main-content').element);
    expect(wrapper.get('.el-menu-item.is-active .art-sidebar__text').text()).toContain('工作台');
    expect(wrapper.get('[data-route-heading]').attributes('tabindex')).toBe('-1');

    await wrapper.get('[data-testid="shell-locale-trigger"]').trigger('click');
    await nextTick();
    const englishItem = [...document.querySelectorAll('.el-dropdown-menu__item')]
      .find(item => item.textContent?.includes('English'));
    expect(englishItem).toBeTruthy();
    await (englishItem as HTMLElement).click();
    await vi.waitFor(() => expect(useAdminI18n().locale.value).toBe('en-US'));

    expect(wrapper.text()).toContain('Overview');
    expect(wrapper.text()).toContain('Tenant context');
    expect(wrapper.text()).not.toContain('SERVER CONTROLLED TITLE');
    expect(document.documentElement.lang).toBe('en-US');
    expect(document.title).toBe('Overview · Full.NET');
    session.currentUser!.permissions.push('goview.projects.read');
    session.navigation.push({
      id: 'goview-projects', parentId: null, routeName: 'goview-projects', path: '/goview/projects',
      componentKey: 'goview-projects', title: 'Project screens', caption: 'GoView',
      icon: 'dashboard', order: 30, requiredPermission: 'goview.projects.read', children: []
    });
    await router.push('/goview/projects');
    await vi.waitFor(() => expect(document.title).toBe('Project screens · Full.NET'));
    session.navigation.at(-1)!.title = 'Updated project screens';
    await vi.waitFor(() => expect(document.title).toBe('Updated project screens · Full.NET'));
    wrapper.unmount();
  });
});
