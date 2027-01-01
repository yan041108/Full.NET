import { isMyRewardPage, rewardKinds, type RewardKind } from '@fullnet/client-contracts';
import type { HttpClient } from '../../api/http';
import type { IdentitySessionController } from '../identity/identity-session-types';

const sources = {
  Checkin: ['growth.checkins.read', '/api/v1/growth/me/history/checkins'],
  Login: ['growth.tasks.read', '/api/v1/growth/me/history/logins'],
  Workflow: ['growth.tasks.read', '/api/v1/growth/me/history/workflows'],
  Learning: ['growth.tasks.read', '/api/v1/growth/me/history/learning'],
  Activation: ['growth.activation.read', '/api/v1/growth/me/history/activation']
} as const;

type Session = Pick<IdentitySessionController, 'can' | 'snapshot'>;

export function historyKinds(session: Session) {
  return session.can('points.wallets.read') ? rewardKinds.filter(kind => session.can(sources[kind][0])) : [];
}

/** 即使没有当前钱包，也可以按会话查询历史。翻页不能把同一游标带入另一产品或会话。 */
export async function loadMyRewards(http: HttpClient, session: Session, kind: RewardKind, before?: string, product?: string) {
  const user = session.snapshot().currentUser;
  if (!user?.tenantId || !historyKinds(session).includes(kind)) throw new Error('growth.history.denied');
  const path = sources[kind][1] + (before ? '?before=' + encodeURIComponent(before) : '');
  const result = await http.request<unknown>({ path, retryUnauthorized: false });
  if (session.snapshot().currentUser !== user || !historyKinds(session).includes(kind)
    || !isMyRewardPage(result, kind) || (product && result.productCode !== product)
    || (before && (result.nextBefore === before || result.items.some(item =>
      item.activityDate > Number(before.slice(0, 8)) || item.activityDate + '.' + item.programId.replaceAll('-', '') === before))))
    throw new Error('growth.history.invalid');
  return result;
}
