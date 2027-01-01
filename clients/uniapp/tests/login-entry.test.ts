import { afterEach, describe, expect, it, vi } from 'vitest';
import { createLoginEntryReporter } from '../src/features/growth/login-entry';
import { HttpProblem } from '../src/api/problem-details';

function setup() {
  const user = { id: 'user', tenantId: 'tenant', sessionId: 'session', actorScope: 'host' as const,
    username: 'alice', displayName: 'Alice', scope: 'tenant', passwordChangeRequired: false, permissions: [],
    preferredLocale: 'zh-CN' as const, profileVersion: 1, isSuperAdministrator: false };
  const can = vi.fn(() => true);
  const request = vi.fn().mockResolvedValue({ recorded: true });
  const reporter = createLoginEntryReporter({ can, snapshot: () => ({ state: 'authenticated', currentUser: user }) }, { request });
  return { user, request, can, reporter };
}

describe('密码登录后进入产品', () => {
  afterEach(() => vi.useRealTimers());

  it('仅恢复页面不登记，密码登录后多次打开只投递一次', async () => {
    const { request, reporter } = setup();
    reporter.productOpened();
    reporter.passwordAccepted();
    expect(request).not.toHaveBeenCalled();
    reporter.productOpened();
    reporter.productOpened();
    await Promise.resolve();
    reporter.productOpened();
    expect(request).toHaveBeenCalledTimes(1);
    expect(request).toHaveBeenCalledWith({ method: 'POST', path: '/api/v1/growth/me/tasks/login-entry', retryUnauthorized: false });
  });

  it('跨会话、跨租户、撤权、超时均停止', async () => {
    vi.useFakeTimers();
    for (const reason of ['session', 'tenant', 'permission', 'timeout']) {
      const { user, request, can, reporter } = setup();
      reporter.passwordAccepted();
      if (reason === 'session') user.sessionId = 'replacement';
      if (reason === 'tenant') user.tenantId = 'other';
      if (reason === 'permission') can.mockReturnValue(false);
      if (reason === 'timeout') await vi.advanceTimersByTimeAsync(600000);
      reporter.productOpened();
      expect(request).not.toHaveBeenCalled();
    }
  });

  it('授权失败不重试，网络重试期间切租户立即停止', async () => {
    vi.useFakeTimers();
    for (const status of [401, 403, 503]) {
      const { user, request, reporter } = setup();
      request.mockRejectedValue(new HttpProblem({ status }));
      reporter.passwordAccepted();
      reporter.productOpened();
      await vi.advanceTimersByTimeAsync(1);
      if (status === 503) user.tenantId = 'other';
      await vi.runAllTimersAsync();
      expect(request).toHaveBeenCalledTimes(1);
    }
  });
});
