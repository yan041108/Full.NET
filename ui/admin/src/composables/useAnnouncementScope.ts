import { computed, watch } from 'vue';
import { useSessionStore } from '../auth/session';
import { useAuthorizedViewScope } from './useAuthorizedViewScope';

type ReadPermission = 'notifications.announcements.read' | 'notifications.announcements.received.read';
type RequestKind = 'list' | 'detail' | 'stats' | 'users' | 'tenants' | 'units' | 'write';

/** 公告管理和个人收件只在宿主上下文生效。列表、详情和目录独立取消，不能相互覆盖。 */
export function useAnnouncementScope(permission: ReadPermission, reset: () => void, resume: () => Promise<void>) {
  const session = useSessionStore();
  const canRead = computed(() => !session.switching && session.currentUser?.tenantId === null
    && session.currentUser.scope === 'host' && session.can(permission));
  const scope = useAuthorizedViewScope(session, () => {
    active.clear();
    reset();
  }, resume);
  const active = new Map<RequestKind, NonNullable<ReturnType<typeof scope.begin>>>();

  watch(() => session.switching, switching => {
    scope.invalidate();
    if (!switching) void resume();
  }, { flush: 'sync' });

  function cancel(kind: RequestKind): void {
    active.get(kind)?.cancel();
    active.delete(kind);
  }

  function begin(kind: RequestKind, required: string = permission) {
    if (!canRead.value) return;
    const request = scope.begin(required);
    if (!request) return;
    cancel(kind);
    active.set(kind, request);
    return {
      signal: request.signal,
      current: () => active.get(kind) === request && request.current() && canRead.value,
      finish() {
        if (active.get(kind) === request) active.delete(kind);
        request.finish();
      }
    };
  }
  return { canRead, begin, cancel };
}
