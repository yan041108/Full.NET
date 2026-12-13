import { expect, test } from '@playwright/test';

const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
const createdAtUtc = '2026-12-12T00:00:00Z';
const base = '/api/v1/notifications/my-recipient-endpoints';
const json = (route, body) => route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) });

for (const width of [1440, 390]) {
  test('收件端点切换渠道与验证码校验 ' + width, async ({ page }) => {
    const tenantId = width === 390 ? id(2) : null;
    const writes = [];
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.setViewportSize({ width, height: 844 });
    await page.addInitScript(() => {
      localStorage.setItem('fullnet.admin.locale', 'zh-CN');
      document.cookie = 'fullnet-csrf=local-endpoint; Path=/; SameSite=Lax';
    });
    await page.route('**/api/v1/auth/refresh', route => json(route, {
      accessToken: 'local-endpoint', tokenType: 'Bearer', expiresAtUtc: new Date(Date.now() + 3600000).toISOString()
    }));
    await page.route('**/api/v1/me', route => json(route, {
      id: id(1), username: 'local', displayName: '端点验收', tenantId, actorScope: 'host',
      scope: tenantId ? 'tenant:' + tenantId.replaceAll('-', '') : 'host', isSuperAdministrator: false,
      passwordChangeRequired: false, sessionId: id(3), preferredLocale: 'zh-CN', profileVersion: 1,
      permissions: ['identity.navigation.read', 'notifications.preferences.read', 'notifications.preferences.update',
        'notifications.provider_profiles.read']
    }));
    await page.route('**/api/v1/navigation', route => json(route, [{
      id: 'recipient-endpoints', parentId: null, routeName: 'notification-recipient-endpoints', path: '/notifications/recipient-endpoints',
      componentKey: 'notification-recipient-endpoints', title: '收件端点', caption: '收件端点', icon: 'bell',
      order: 1, requiredPermission: 'notifications.preferences.read', children: []
    }]));
    await page.route('**/api/v1/tenancy/available', route => json(route, []));
    await page.route('**/api/v1/notifications/my-inbox-messages/unread-count', route => json(route, { unreadCount: 0 }));
    const smtp = { id: id(4), profileKey: 'mail', providerTypeKey: 'email.smtp', isEnabled: true,
      latestPublishedVersionId: id(5), latestPublishedVersionNumber: 1, latestAdapterVersion: '1.0.0',
      nonSecretConfigJson: '{}', secretStatus: 'configured', draftRevision: 1, version: 2, createdAtUtc, updatedAtUtc: null };
    const sms = { ...smtp, id: id(6), profileKey: 'mobile', providerTypeKey: 'sms.aliyun', latestPublishedVersionId: id(7) };
    const inactive = Array.from({ length: 99 }, (_, i) => ({ ...smtp, isEnabled: false,
      id: '01912345-6789-7abc-8def-' + String(i).padStart(12, '0'), profileKey: 'disabled-' + i }));
    const ding = { ...smtp, id: id('a'), profileKey: 'ding', providerTypeKey: 'im.dingtalk', latestPublishedVersionId: id('b') };
    const wecom = { ...smtp, id: id('c'), profileKey: 'wechat', providerTypeKey: 'im.wecom', latestPublishedVersionId: id('d') };
    await page.route('**/api/v1/notifications/provider-profiles**', route => {
      const number = Number(new URL(route.request().url()).searchParams.get('page'));
      return json(route, { items: number === 1 ? [smtp, ...inactive] : [sms, ding, wecom],
        page: number, pageSize: 100, total: 103 });
    });
    const row = { id: id(8), userId: id(1), createdAtUtc, endpointKindKey: 'sms',
      providerProfileVersionId: id(7), maskedValue: '****1234', verificationStatusKey: 'pending' };
    let registered = false;
    // 浏览器请求全部在本地响应，不访问短信或邮件网关。
    await page.route('**' + base + '**', route => {
      const req = route.request();
      const path = new URL(req.url()).pathname;
      if (req.method() === 'GET') return json(route, registered ? [row] : []);
      writes.push({ path, body: req.postDataJSON() });
      if (path === base) {
        registered = true;
        return route.fulfill({ status: 201, json: row });
      }
      if (path.endsWith('/verification/send')) return json(route, {
        expiresAtUtc: new Date(Date.now() + 900000).toISOString(),
        resendAvailableAtUtc: new Date(Date.now() + 60000).toISOString()
      });
      if (path.endsWith('/verification/verify')) {
        row.verificationStatusKey = 'verified';
        return json(route, row);
      }
      return route.abort();
    });
    await page.goto('/#/notifications/recipient-endpoints');
    const field = name => page.getByTestId('notification-preferences-' + name);
    await field('email').fill('invalid');
    await field('save').click();
    const message = page.getByText('请检查当前渠道的收件地址格式。');
    await expect(message).toBeVisible();
    await field('email').fill('local@example.test');
    await field('more-profiles').click();
    await expect(field('more-profiles')).toHaveCount(0);
    await expect(field('email')).toHaveValue('local@example.test');
    for (const [profile, name] of [['ding', 'dingtalk-user-id'], ['wechat', 'wecom-user-id']]) {
      await field('profile').click();
      await page.getByRole('option', { name: profile, exact: true }).click();
      await expect(field(name)).toHaveValue('');
      await expect(field(name)).toHaveAttribute('type', 'text');
      await expect(message).toHaveCount(0);
      await field(name).fill('@invalid');
      await field('save').click();
      await expect(message).toBeVisible();
    }
    await field('profile').click();
    await page.getByRole('option', { name: 'mobile' }).click();
    await expect(field('phone')).toHaveValue('');
    await expect(message).toHaveCount(0);
    await field('phone').fill('1234');
    await field('save').click();
    await expect(page.getByText('请检查当前渠道的收件地址格式。')).toBeVisible();
    expect(writes).toHaveLength(0);
    await field('phone').fill('13800001234');
    await field('save').click();
    await expect(field('endpoint-list')).toContainText(row.maskedValue);
    await field('send-code').click();
    await expect(field('send-code')).toBeDisabled();
    await field('code').fill('12345x');
    await expect(field('verify')).toBeDisabled();
    await field('delete').click();
    await expect(field('delete')).toContainText('再次点击确认删除');
    await field('load').click();
    await expect(field('delete')).toHaveText('删除');
    await expect(field('send-code')).toBeDisabled();
    await expect(field('code')).toHaveValue('');
    await field('code').fill('012345');
    await field('verify').click();
    await expect(field('endpoint-list')).toContainText('已验证');
    await expect(field('code')).toHaveCount(0);
    expect(writes).toEqual([
      { path: base, body: { providerProfileVersionId: id(7), endpointKindKey: 'sms', rawValue: '13800001234' } },
      { path: base + '/' + row.id + '/verification/send', body: null },
      { path: base + '/' + row.id + '/verification/verify', body: { code: '012345' } }
    ]);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
    expect(errors).toEqual([]);
  });
}
