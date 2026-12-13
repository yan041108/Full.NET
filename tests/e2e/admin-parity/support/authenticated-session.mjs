import { test } from '@playwright/test';

/** 已登录的测试浏览器和刷新响应属于同一个会话。匿名或失效会话由各用例显式设置。 */
export async function setMockSessionCookie(context) {
  await context.addCookies([{
    name: 'fullnet-csrf',
    value: 'admin-parity-mock-session',
    url: test.info().project.use.baseURL,
    sameSite: 'Lax'
  }]);
}

export async function mockAuthenticatedRefresh(page, respond) {
  await setMockSessionCookie(page.context());
  await page.route('**/api/v1/auth/refresh', respond);
}
