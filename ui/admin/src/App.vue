<script setup lang="ts">
import {
  computed,
  defineAsyncComponent,
  nextTick,
  onBeforeMount,
  onMounted,
  onUnmounted,
  provide,
  ref,
  watch
} from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { ElConfigProvider } from 'element-plus';
import {
  isFullNetProblemDetails,
  resolveFullNetApiUrl,
  type FullNetProblemDetails
} from '@fullnet/client-contracts';
import type { MessageKey } from '@fullnet/admin-i18n';
import StartupAssetError from './components/StartupAssetError.vue';
import { apiBaseUrl } from './api/http';
import { useSessionStore } from './auth/session';
import { adminIdentityAuthMode } from './config/identity-auth';
import { resolveLoginDestination } from './auth/login-destination';
import { createElementLocaleController } from './i18n/elementLocale';
import { useAdminI18n } from './i18n/adminI18n';
import ReleaseNoteUnreadPrompt from './components/ReleaseNoteUnreadPrompt.vue';
import { buildShellNavigation } from './framework/art-design/adapters/fullNetShellAdapter';
import { createObjectSearchSources } from './search/objectSearchSources';
import {
  canAccessGoViewDetailRoute,
  isDocumentPublicShareHash,
  isDocumentPublicShareRoute,
  selfServicePaths
} from './router';
import {
  createVueNotificationsRealtime,
  notificationsRealtimeKey
} from './notifications/realtime';
import './framework/art-design/theme/art-theme.css';
import './framework/art-design/theme/art-layout.css';
import './framework/art-design/theme/art-sidebar-menu.css';
import './framework/art-design/theme/art-menu-layouts.css';
import './framework/art-design/theme/art-settings-panel.css';
import './framework/art-design/auth/art-login.css';
import { scheduleComboboxLabeling } from './framework/art-design/accessibility/labelComboboxes';

// 会话恢复后仅加载所需入口。首屏资源失败时由本地组件提供刷新入口。
const LoginView = defineAsyncComponent({
  loader: () => import('./views/LoginView.vue'),
  errorComponent: StartupAssetError
});
const ArtAdminShell = defineAsyncComponent({
  loader: () => import('./framework/art-design/layout/ArtAdminShell.vue'),
  errorComponent: StartupAssetError
});
const route = useRoute();
const router = useRouter();
const session = useSessionStore();
const notificationsRealtime = createVueNotificationsRealtime({
  session,
  enabled:
    import.meta.env.VITE_REALTIME_ENABLED !== 'false'
    && !isDocumentPublicShareRoute(route)
    && !isDocumentPublicShareHash(),
  hubPath: resolveFullNetApiUrl(apiBaseUrl, '/hubs/notifications'),
  onSessionRevoked(sessionId) {
    if (!session.handleRemoteSessionRevoke(sessionId)) {
      return;
    }

    void router.replace('/login');
  }
});
provide(notificationsRealtimeKey, notificationsRealtime);
const pageCacheVersions = ref<Record<string, number>>({});

const pageComponentKey = computed(() => {
  const version = pageCacheVersions.value[route.path] ?? 0;
  return `${route.path}#${version}`;
});
const { locale, setLocale, setPageTitle, t } = useAdminI18n();
const objectSearchContext = computed(() => [session.currentUser?.id, session.currentUser?.tenantId,
  session.currentUser?.sessionId, session.currentUser?.permissions.join('|'), session.switching].join('|'));
const objectSearchSources = computed(() => {
  const user = session.currentUser;
  if (!user || session.switching) return [];
  const routes = new Set(buildShellNavigation({ navigation: session.navigation, translate: t }).map(item => item.routeName));
  return createObjectSearchSources({ tenantId: user.tenantId, permissions: user.permissions, routes,
    documentLabel: t('objectSearch.documents'), requestLabel: t('objectSearch.requests') });
});
const elementLocaleController = createElementLocaleController({
  onFallback: setLocale
});
const elementLocale = elementLocaleController.locale;
const showComponentLocaleFixture = import.meta.env.DEV && new URLSearchParams(
  globalThis.location.search
).has('component-locale-fixture');
const ComponentLocaleFixture = import.meta.env.DEV
  ? defineAsyncComponent(() => import('./i18n/ComponentLocaleFixture.vue'))
  : undefined;
const contextProblem = ref<FullNetProblemDetails>();
const hostContextValue = '__fullnet_host__';
const statusPaths = new Set(['/403', '/404', '/500']);
const authCallbackPaths = new Set(['/oauth/callback', '/identity/oidc/callback']);
const publicAuthPaths = new Set(['/login', '/register', '/recover-password']);
/** OIDC 回跳可能在 router 就绪前仅体现在 hash 或根路径 query 上。 */
function isOidcCenterCallbackLocation(): boolean {
  const { hash, search } = window.location;
  if (hash.startsWith('#/identity/oidc/callback') || hash.startsWith('#/oauth/callback')) {
    return true;
  }

  const params = new URLSearchParams(search);
  return params.has('code') || params.has('error');
}

const isAuthCallbackRoute = computed(() =>
  authCallbackPaths.has(route.path)
  || authCallbackPaths.has(window.location.hash.replace(/^#/, '').split('?')[0] ?? '')
  || (adminIdentityAuthMode === 'oidc-center' && isOidcCenterCallbackLocation()));
const isPublicAuthRoute = computed(() => publicAuthPaths.has(route.path));
const isPublicShareRoute = computed(
  () => isDocumentPublicShareRoute(route) || isDocumentPublicShareHash()
);
function isPasswordChangeGateActive(): boolean {
  return session.currentUser?.passwordChangeRequired === true;
}

/** 导航为空时仅对正常会话补拉目录；强制改密会话故意保持空导航。 */
function shouldReloadNavigationContext(): boolean {
  return session.isAuthenticated
    && session.navigation.length === 0
    && !session.switching
    && !isPasswordChangeGateActive()
    && !isPublicShareRoute.value;
}

const statusTitleKeys = new Map<string, MessageKey>([
  ['/403', 'status.403.title'],
  ['/404', 'status.404.title'],
  ['/500', 'status.500.title']
]);

onBeforeMount(() => {
  // 分享页与 OIDC 回调均跳过会话恢复屏，首帧直接渲染目标页。
  if (isPublicShareRoute.value && session.state === 'initializing') {
    session.$patch({ state: 'anonymous' });
  }
  if (adminIdentityAuthMode === 'oidc-center' && isAuthCallbackRoute.value) {
    session.$patch({ state: 'anonymous' });
  }
});

onMounted(() => {
  if (isPublicShareRoute.value) {
    // 分享页独立访问：不恢复后台会话，避免与公开接口 401 刷新链互相影响其他标签页。
    if (session.state === 'initializing') {
      session.$patch({ state: 'anonymous' });
    }
    return;
  }

  if (isAuthCallbackRoute.value) {
    return;
  }

  if (session.state === 'initializing') {
    void session.restore();
    return;
  }

  if (shouldReloadNavigationContext()) {
    void session.reloadContext();
  }
});

watch(
  () => [
    session.isAuthenticated,
    session.navigation.length,
    session.switching,
    session.currentUser?.passwordChangeRequired
  ] as const,
  () => {
    if (shouldReloadNavigationContext()) {
      // 已认证时只补拉导航，避免 restore() 进入 initializing 导致壳层整页闪动。
      void session.reloadContext();
    }
  }
);

onUnmounted(() => {
  void notificationsRealtime.dispose();
});

watch(
  () => [route.path, session.isAuthenticated] as const,
  ([, authenticated]) => {
    if (!authenticated) {
      return;
    }

    void nextTick(() => {
      scheduleComboboxLabeling(document, {
        pageSize: t('table.pageSize'),
        tenantSelector: t('shell.tenantSelector')
      });
    });
  },
  { immediate: true }
);

const selectedContext = computed(() =>
  session.currentUser?.tenantId ?? hostContextValue
);
const roleLabel = computed(() => {
  if (session.currentUser?.isSuperAdministrator) {
    return t('shell.superAdministrator');
  }

  return session.currentUser?.scope === 'host'
    ? t('shell.hostAdmin')
    : session.currentUser?.username ?? '';
});
const shellLabels = computed(() => ({
  brandAria: t('shell.brandAria'),
  systemName: t('shell.systemName'),
  searchPlaceholder: t('shell.searchPlaceholder'),
  searchTitle: t('shell.searchTitle'),
  searchEmpty: t('shell.searchEmpty'),
  searchHint: t('shell.searchHint'),
  settingsTitle: t('shell.settingsTitle'),
  settingsThemeSection: t('shell.settingsThemeSection'),
  settingsClose: t('shell.settingsClose'),
  tenantSelectorLabel: t('shell.tenantSelector'),
  notificationsLabel: t('shell.notifications'),
  chatLabel: t(session.currentUser?.tenantId ? 'aiChat.history' : 'aiChat.title'),
  languageLabel: t('shell.language'),
  noticeTitle: t('shell.noticeTitle'),
  noticeMarkReadLabel: t('shell.noticeMarkRead'),
  noticeViewAllLabel: t('shell.noticeViewAll'),
  noticeEmptyLabel: t('shell.noticeEmpty'),
  noticeTabNoticeLabel: t('shell.unreadAnnouncements'),
  noticeTabMessageLabel: t('shell.unreadInbox'),
  noticeTabPendingLabel: t('shell.noticeTabPending'),
  logoutLabel: t('shell.logout'),
  securitySettingsLabel: t('shell.securitySettings'),
  profileSettingsLabel: t('shell.profileSettings'),
  controlPlaneLabel: t('shell.controlPlane'),
  themeLightLabel: t('shell.themeLight'),
  themeDarkLabel: t('shell.themeDark'),
  mobileMenuLabel: t('shell.mobileMenu'),
  mainNavigationLabel: t('shell.mainNavigation'),
  pageTabsLabel: t('shell.pageTabs'),
  refreshLabel: t('shell.refresh'),
  fullscreenEnterLabel: t('shell.fullscreenEnter'),
  fullscreenExitLabel: t('shell.fullscreenExit'),
  collapseMenuLabel: t('shell.collapseMenu'),
  expandMenuLabel: t('shell.expandMenu')
}));

function refreshShellPage(): void {
  pageCacheVersions.value = {
    ...pageCacheVersions.value,
    [route.path]: (pageCacheVersions.value[route.path] ?? 0) + 1
  };
}
const activePageTitle = computed(() => {
  const statusKey = statusTitleKeys.get(route.path);
  if (statusKey) {
    return t(statusKey);
  }

  const navigation = buildShellNavigation({
    navigation: session.navigation,
    translate: t
  });
  const active = navigation.find(item => item.path === route.path);
  // 复用已获授权的壳层标题，动态页缺少本地文案时仍保留服务端提供的名称。
  return active?.title ?? t(route.path === '/' ? 'navigation.overview.title' : 'navigation.status.title');
});

async function switchFromSelector(value: string): Promise<void> {
  contextProblem.value = undefined;
  try {
    await session.switchTenant(value === hostContextValue ? null : value);
  } catch (error: unknown) {
    contextProblem.value = isFullNetProblemDetails(error)
      ? error
      : {
          status: 500,
          code: 'client.context_switch_failed',
          title: t('shell.contextSwitchFailed')
        };
  }
}

watch(
  () => locale.value,
  value => {
    void elementLocaleController.setLocale(value);
  },
  { immediate: true }
);

watch(
  () => [session.state, session.navigation, session.currentUser?.permissions, session.currentUser?.passwordChangeRequired, route.path] as const,
  () => {
    if (!session.isAuthenticated) {
      return;
    }
    // 凭据提交时路由已在登录页，必须主动进入强制改密流程。
    if (isPasswordChangeGateActive()) {
      if (route.path !== '/account/security') void router.replace('/account/security?forced=1');
      return;
    }
    if (statusPaths.has(route.path) || selfServicePaths.has(route.path) || isPublicShareRoute.value
      || canAccessGoViewDetailRoute(route, session.navigation, permission => session.can(permission))) {
      return;
    }

    const allowed = buildShellNavigation({
      navigation: session.navigation,
      translate: t
    });
    const destination = route.path === '/login' ? resolveLoginDestination(route.query.redirect) : undefined;
    if (destination && session.can('tenancy.tenants.read') && allowed.some(item => item.path === destination)) {
      void router.replace(destination);
      return;
    }
    if (!allowed.some(item => item.path === route.path)) {
      // 分组目录没有页面路由；统一交给根路由守卫选择已授权的真实页面。
      void router.replace('/');
    }
  },
  { deep: true }
);

watch(
  [activePageTitle, locale],
  ([title]) => setPageTitle(title),
  { immediate: true }
);

watch(
  () => route.path,
  async () => {
    if (isPublicShareRoute.value) {
      return;
    }
    await nextTick();
    document.querySelector<HTMLElement>('[data-route-heading]')?.focus();
  }
);
</script>

<template>
  <el-config-provider
    :locale="elementLocale"
    :dialog="{ draggable: true }"
  >
    <!-- 回调跨 initializing/authenticated 保持实例，避免自身认证过程卸载并重复消费。 -->
    <router-view v-if="isPublicShareRoute || isAuthCallbackRoute" />
    <div
      v-else-if="session.state === 'initializing'"
      class="session-boot"
      aria-live="polite"
    >
      <span>F</span>
      <strong>{{ t('session.restoring') }}</strong>
      <i />
    </div>
    <main v-else-if="session.state === 'unavailable'" class="session-boot session-recovery">
      <span aria-hidden="true">F</span>
      <h1>{{ t('session.unavailable') }}</h1>
      <p role="alert">{{ t('session.recoveryHint') }}</p>
      <button type="button" @click="session.restore()">{{ t('session.reconnect') }}</button>
    </main>
    <router-view v-else-if="session.state === 'anonymous' && isPublicAuthRoute" />
    <LoginView v-else-if="session.state === 'anonymous'" />
    <ArtAdminShell
      v-else
      :navigation-tree="session.navigation"
      :object-sources="objectSearchSources"
      :object-context="objectSearchContext"
      :shortcut-scope="session.currentUser ? { userId: session.currentUser.id, tenantId: session.currentUser.tenantId } : undefined"
      :translate="t"
      :element-locale-name="elementLocale?.name"
      :selected-context="selectedContext"
      :host-context-value="hostContextValue"
      :can-read-tenants="session.can('tenancy.tenants.read')"
      :can-switch-tenant="session.can('tenancy.tenants.switch')"
      :switching="session.switching"
      :display-name="session.currentUser?.displayName ?? ''"
      :role-label="roleLabel"
      :current-context-name="session.currentContextName"
      :available-tenants="session.availableTenants"
      :notification-unread-count="notificationsRealtime.unreadCount.value"
      :context-problem="contextProblem"
      :labels="shellLabels"
      @switch-tenant="switchFromSelector"
      @logout="session.logout"
      @refresh="refreshShellPage"
    >
      <router-view v-slot="{ Component }">
        <keep-alive :max="20">
          <component :is="Component" v-if="Component" :key="pageComponentKey" />
        </keep-alive>
      </router-view>
    </ArtAdminShell>
    <component
      v-if="showComponentLocaleFixture && session.state === 'authenticated'"
      :is="ComponentLocaleFixture"
    />
    <ReleaseNoteUnreadPrompt v-if="session.state === 'authenticated'" />
  </el-config-provider>
</template>

<style scoped>
.session-boot {
  display: grid;
  min-height: 100vh;
  place-content: center;
  justify-items: center;
  gap: 13px;
  background: #172027;
  color: #fff;
  font-family: var(--fullnet-font-display);
}

.session-boot span {
  display: grid;
  width: 46px;
  height: 46px;
  place-items: center;
  background: var(--fullnet-color-accent-bright);
  color: #172027;
  font-size: 20px;
  font-weight: 800;
}

.session-boot strong {
  font-size: 12px;
  letter-spacing: .1em;
}

.session-recovery {
  box-sizing: border-box;
  padding: 24px;
  text-align: center;
}

.session-recovery h1 {
  margin: 8px 0 0;
  font-size: 22px;
}

.session-recovery p {
  max-width: 42ch;
  margin: 0 0 8px;
  color: #d6dfe5;
  line-height: 1.6;
}

.session-recovery button {
  min-height: 44px;
  padding: 0 24px;
  border: 0;
  border-radius: 6px;
  color: #172027;
  background: var(--fullnet-color-accent-bright);
  font-weight: 700;
  cursor: pointer;
}

.session-recovery button:focus-visible {
  outline: 2px solid white;
  outline-offset: 4px;
}

.session-boot i {
  width: 120px;
  height: 2px;
  overflow: hidden;
  background: rgb(255 255 255 / 10%);
}

.session-boot i::after {
  display: block;
  width: 40%;
  height: 100%;
  animation: boot 1s infinite ease-in-out;
  background: var(--fullnet-color-accent-bright);
  content: "";
}

@keyframes boot {
  from { transform: translateX(-100%); }
  to { transform: translateX(350%); }
}
</style>
