import { computed, ref, shallowRef, toRaw, watch } from 'vue';
import { isFullNetProblemDetails, isGuid } from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import { useAuthorizedViewScope } from './useAuthorizedViewScope';

type Page<T> = { items: T[]; page: number; pageSize: number; total: number };

/** 可选通知服务只从本次授权读取的当前页取详情。停用、撤权或离开页面时同时清空选择和草稿。 */
export function useNotificationProviderPage<T extends { id: string }>(
  permission: 'notifications.dingtalk_approval_sync.read' | 'notifications.wechat_miniprogram_bindings.read',
  list: (page: number, pageSize: number, signal: AbortSignal) => Promise<Page<T>>,
  resetEditor?: () => void
) {
  const session = useSessionStore();
  const canRead = computed(() => {
    const user = session.currentUser;
    if (!user || session.switching || !session.can(permission)) return false;
    if (user.tenantId === null) return user.scope === 'host';
    return isGuid(user.tenantId) && user.scope === 'tenant:' + user.tenantId.replaceAll('-', '').toLowerCase();
  });
  const items = shallowRef<T[]>([]);
  const selectedId = ref<string>();
  const selected = computed(() => items.value.find(row => row.id === selectedId.value));
  const page = ref(1);
  const pageSize = 20;
  const total = ref(0);
  const loading = ref(false);
  const unavailable = ref(false);
  const failed = ref(false);
  const ready = ref(false);
  const scope = useAuthorizedViewScope(session, reset, load);
  let pending: ReturnType<typeof scope.begin>;

  function reset(): void {
    pending = undefined;
    items.value = [];
    selectedId.value = undefined;
    page.value = 1;
    total.value = 0;
    loading.value = unavailable.value = failed.value = ready.value = false;
    resetEditor?.();
  }

  watch(() => session.switching, switching => {
    scope.invalidate();
    if (!switching) void load();
  }, { flush: 'sync' });

  async function load(target = page.value, selection = selectedId.value): Promise<void> {
    if (!canRead.value) return;
    const request = scope.begin(permission);
    if (!request) return;
    pending?.cancel();
    pending = request;
    loading.value = true;
    ready.value = failed.value = false;
    selectedId.value = undefined;
    try {
      const result = await list(target, pageSize, request.signal);
      if (!request.current()) return;
      if (result.page !== target || result.pageSize !== pageSize || result.total < result.items.length
        || result.items.length > pageSize || new Set(result.items.map(row => row.id)).size !== result.items.length) {
        throw new Error('client.invalid_notification_provider_page');
      }
      items.value = result.items;
      page.value = target;
      total.value = result.total;
      selectedId.value = result.items.find(row => row.id === selection)?.id;
      unavailable.value = false;
      ready.value = true;
    } catch (error) {
      if (!request.current()) return;
      items.value = [];
      total.value = 0;
      page.value = 1;
      unavailable.value = isFullNetProblemDetails(error) && error.status === 404;
      failed.value = !unavailable.value;
      if (unavailable.value) resetEditor?.();
    } finally {
      if (request.current()) {
        loading.value = false;
        pending = undefined;
      }
      request.finish();
    }
  }

  function selectItem(row: T): void {
    // 表格可能包装行对象，核对原对象身份，避免旧页同编号的事件选中当前页。
    if (ready.value && canRead.value && items.value.some(item => toRaw(item) === toRaw(row))) {
      selectedId.value = row.id;
    }
  }

  return { canRead, items, selectedId, selected, page, pageSize, total, loading, unavailable, failed, ready,
    load, selectItem, begin: scope.begin };
}
