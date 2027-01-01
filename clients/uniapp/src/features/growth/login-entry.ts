import { isLoginEntryResult } from '@fullnet/client-contracts';
import type { HttpClient } from '../../api/http';
import { HttpProblem } from '../../api/problem-details';
import type { IdentitySessionController } from '../identity/identity-session-types';

/** 仅在当前进程内关联密码登录和首次成功打开产品。页面恢复、后台重连不创建意向。 */
export function createLoginEntryReporter(session: Pick<IdentitySessionController, 'snapshot' | 'can'>, http: HttpClient) {
  type Intent = { user: string; session: string; tenant: string | null; until: number; sending: boolean };
  let pending: Intent | undefined;
  const listeners = new Set<() => void>();

  function passwordAccepted() {
    const snapshot = session.snapshot();
    const user = snapshot.currentUser;
    pending = snapshot.state === 'authenticated' && user && !user.passwordChangeRequired
      ? { user: user.id, session: user.sessionId, tenant: user.tenantId, until: Date.now() + 600000, sending: false }
      : undefined;
  }

  function authorized(intent: Intent) {
    const snapshot = session.snapshot();
    const user = snapshot.currentUser;
    return pending === intent && snapshot.state === 'authenticated' && user?.id === intent.user
      && user.sessionId === intent.session && !user.passwordChangeRequired && !!user.tenantId
      && user.tenantId === intent.tenant && Date.now() < intent.until && session.can('growth.tasks.enter_product');
  }

  async function send(intent: Intent) {
    try {
      for (const delay of [0, 1000, 3000]) {
        if (delay) await new Promise(resolve => setTimeout(resolve, delay));
        if (!authorized(intent)) return;
        try {
          // 不自动刷新身份，不把奖励故障传播给登录和业务页面。
          const result = await http.request<unknown>({
            method: 'POST', path: '/api/v1/growth/me/tasks/login-entry', retryUnauthorized: false
          });
          if (authorized(intent) && isLoginEntryResult(result) && result.recorded)
            listeners.forEach(listener => listener());
          return;
        } catch (error) {
          if (error instanceof HttpProblem && error.status > 0 && error.status < 500) return;
        }
      }
    } finally {
      if (pending === intent) pending = undefined;
    }
  }

  function productOpened() {
    const intent = pending;
    if (!intent || intent.sending) return;
    const user = session.snapshot().currentUser;
    if (!intent.tenant && user?.tenantId) intent.tenant = user.tenantId;
    if (!authorized(intent)) {
      if (user?.tenantId || user?.sessionId !== intent.session) pending = undefined;
      return;
    }
    intent.sending = true;
    void send(intent);
  }

  function onRecorded(listener: () => void) {
    listeners.add(listener);
    return () => listeners.delete(listener);
  }

  return { passwordAccepted, productOpened, onRecorded };
}
