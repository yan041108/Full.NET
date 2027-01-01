import { expect, it, vi } from 'vitest';
import { historyKinds, loadMyRewards } from '../src/features/growth/reward-history';

function setup() {
  const user = { id: 'user', tenantId: 'tenant', sessionId: 'session', actorScope: 'host' as const,
    username: 'alice', displayName: 'Alice', scope: 'tenant', passwordChangeRequired: false,
    permissions: ['points.wallets.read', 'growth.tasks.read'], preferredLocale: 'zh-CN' as const,
    profileVersion: 1, isSuperAdministrator: false };
  const session = { can: (key: string) => user.permissions.includes(key),
    snapshot: () => ({ state: 'authenticated' as const, currentUser: user }) };
  const request = vi.fn().mockResolvedValue({ productCode: 'school', kind: 'Login', items: [] });
  return { user, session, http: { request } };
}

it('按类型选择已授权的只读路径，不发送用户和租户标识', async () => {
  const { user, session, http } = setup();
  expect(historyKinds(session)).toEqual(['Login', 'Workflow', 'Learning']);
  await expect(loadMyRewards(http, session, 'Activation')).rejects.toThrow();
  expect(http.request).not.toHaveBeenCalled();
  await loadMyRewards(http, session, 'Login');
  expect(http.request).toHaveBeenCalledWith({ path: '/api/v1/growth/me/history/logins', retryUnauthorized: false });
  user.permissions = ['points.wallets.read', 'growth.rewards.read'];
  expect(historyKinds(session)).toEqual([]);
});

it('请求中发生会话替换或撤权，拒绝旧响应', async () => {
  const { user, session, http } = setup();
  const pending = loadMyRewards(http, session, 'Login');
  user.permissions = [];
  await expect(pending).rejects.toThrow();
  user.permissions = ['points.wallets.read', 'growth.tasks.read'];
  const again = loadMyRewards(http, session, 'Login');
  session.snapshot = () => ({ state: 'authenticated', currentUser: { ...user, tenantId: 'another' } });
  await expect(again).rejects.toThrow();
});

it('不混入不同产品、错误类型和重复分页边界的记录', async () => {
  const { session, http } = setup();
  const programId = '019bc2b1-2a40-7cc3-8992-a80de51bf299';
  const before = '20261230.' + programId.replaceAll('-', '');
  await expect(loadMyRewards(http, session, 'Login', before, 'other')).rejects.toThrow();
  await expect(loadMyRewards(http, session, 'Workflow')).rejects.toThrow();
  http.request.mockResolvedValueOnce({ productCode: 'school', kind: 'Login', items: [
    { activityDate: 20261230, programId, status: 'Queued', ruleVersion: 1 }
  ] });
  await expect(loadMyRewards(http, session, 'Login', before, 'school')).rejects.toThrow();
});
