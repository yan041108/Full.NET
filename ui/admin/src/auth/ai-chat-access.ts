import { isGuid } from '@fullnet/client-contracts';
import type { useSessionStore } from './session';

/** 顶栏与会话页共用读取门槛。租户只开放本人历史，写操作另行校验宿主身份和精确权限。 */
export function canReadAiChat(session: ReturnType<typeof useSessionStore>): boolean {
  const user = session.currentUser;
  if (session.switching || session.state !== 'authenticated' || !user?.id || !user.sessionId
    || user.passwordChangeRequired || !session.can('ai.chat.sessions.read')) return false;
  return user.tenantId === null ? user.scope === 'host'
    : isGuid(user.tenantId) && user.scope === 'tenant:' + user.tenantId.replaceAll('-', '').toLowerCase();
}
