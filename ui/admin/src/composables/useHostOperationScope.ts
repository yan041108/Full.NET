import { computed, onActivated, onBeforeUnmount, onDeactivated, ref, watch } from 'vue';
import type { useSessionStore } from '../auth/session';
import { useAuthorizedViewScope } from './useAuthorizedViewScope';

/** Host 运营页的读取与操作权限须同时成立。切换和强制改密可能先于用户快照更新。 */
export function useHostOperationScope(
  session: ReturnType<typeof useSessionStore>,
  readPermission: string,
  reset: () => void,
  resume: () => void | Promise<void>
) {
  const active = ref(true);
  onActivated(() => { active.value = true; });
  onDeactivated(() => { active.value = false; });
  onBeforeUnmount(() => { active.value = false; });
  const blocked = computed(() => session.switching || !!session.currentUser?.passwordChangeRequired);
  const inHostContext = computed(() => active.value && !blocked.value && session.state === 'authenticated'
    && session.currentUser?.scope === 'host' && session.currentUser.tenantId === null);
  const canRead = computed(() => inHostContext.value && session.can(readPermission));
  const scope = useAuthorizedViewScope(session, reset, () => {
    if (canRead.value) return resume();
  });

  watch(blocked, unavailable => {
    scope.invalidate();
    if (!unavailable && canRead.value) void resume();
  }, { flush: 'sync' });

  function begin(permission = readPermission) {
    return canRead.value ? scope.begin(permission) : undefined;
  }

  return { canRead, inHostContext, begin, invalidate: scope.invalidate };
}
