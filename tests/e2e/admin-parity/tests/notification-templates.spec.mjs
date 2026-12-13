import { expect, test } from '@playwright/test';

const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
const createdAtUtc = '2026-12-12T00:00:00Z';
const base = '/api/v1/notifications/templates';
const json = (route, body) => route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) });

for (const width of [1440, 390]) {
  test('模板无目录权限、参数校验与并发刷新 ' + width, async ({ page }) => {
    const tenantId = width === 390 ? id(2) : null;
    const writes = [];
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.setViewportSize({ width, height: 844 });
    await page.addInitScript(() => {
      localStorage.setItem('fullnet.admin.locale', 'zh-CN');
      document.cookie = 'fullnet-csrf=local-templates; Path=/; SameSite=Lax';
    });
    await page.route('**/api/v1/auth/refresh', route => json(route, {
      accessToken: 'local-templates', tokenType: 'Bearer', expiresAtUtc: new Date(Date.now() + 3600000).toISOString()
    }));
    await page.route('**/api/v1/me', route => json(route, {
      id: id(1), username: 'local', displayName: '模板验收', tenantId, actorScope: 'host',
      scope: tenantId ? 'tenant:' + tenantId.replaceAll('-', '') : 'host', isSuperAdministrator: false,
      passwordChangeRequired: false, sessionId: id(3), preferredLocale: 'zh-CN', profileVersion: 1,
      permissions: ['identity.navigation.read', 'notifications.templates.read', 'notifications.templates.update',
        'notifications.templates.publish', 'notifications.templates.create']
    }));
    await page.route('**/api/v1/navigation', route => json(route, [{
      id: 'templates', parentId: null, routeName: 'notification-templates', path: '/notifications/templates',
      componentKey: 'notification-templates', title: '通知模板', caption: '通知模板', icon: 'bell',
      order: 1, requiredPermission: 'notifications.templates.read', children: []
    }]));
    await page.route('**/api/v1/tenancy/available', route => json(route, []));
    await page.route('**/api/v1/notifications/my-inbox-messages/unread-count', route => json(route, { unreadCount: 0 }));
    let catalogReads = 0;
    await page.route('**/api/v1/notifications/provider-types', route => {
      catalogReads++;
      return route.abort();
    });
    const row = { id: id(4), templateKey: 'local.template', localeTag: 'zh-CN', defaultLocaleTag: 'zh-CN',
      channelKey: 'inbox', contentCategoryKey: 'transactional', draftSubject: '原主题', draftBodyJson: '{"text":"原正文"}',
      draftParameterSchemaJson: '{"schemaVersion":1,"parameters":[]}', draftRevision: 1, version: 1,
      latestPublishedVersionId: null, latestPublishedVersionNumber: null, latestContentHash: null,
      latestContentClassificationKey: null, publishedLocaleTags: [], missingLocaleTags: ['en-US'],
      createdAtUtc, updatedAtUtc: null };
    await page.route('**' + base + '**', route => {
      const req = route.request();
      if (req.method() === 'GET') return json(route, { items: [row], page: 1, pageSize: 20, total: 1 });
      writes.push([req.method(), new URL(req.url()).pathname, req.postDataJSON()]);
      row.version++;
      row.draftRevision++;
      row.draftSubject = '新主题';
      if (row.version === 2) {
        return route.fulfill({ status: 409, contentType: 'application/problem+json',
          body: JSON.stringify({ status: 409, code: 'notifications.template_concurrency_conflict', title: '模板已变更' }) });
      }
      row.draftBodyJson = JSON.stringify(req.postDataJSON().draftBody);
      return json(route, row);
    });
    await page.goto('/#/notifications/templates');
    const field = name => page.getByTestId('notification-templates-' + name);
    await expect(field('channel')).toContainText('inbox');
    await field('load').click();
    await field('parameter-name').fill('9bad');
    await field('parameter-add').click();
    await expect(page.getByText(/最多 32 个参数/)).toBeVisible();
    await expect(field('publish')).toBeDisabled();
    await field('parameter-name').fill('');
    await expect(field('publish')).toBeEnabled();
    await field('body').fill('编辑正文');
    await expect(field('publish')).toBeDisabled();
    await field('save').click();
    await expect(page.getByText(/模板版本已失效/)).toBeVisible();
    await expect(field('body')).toHaveValue('编辑正文');
    await expect(field('save')).toBeDisabled();
    await field('refresh').click();
    await field('load').click();
    await expect(field('subject')).toHaveValue('新主题');
    await field('body').fill('确认正文');
    await field('save').click();
    await expect(field('publish')).toBeEnabled();
    expect(catalogReads).toBe(0);
    const parameterSchema = { schemaVersion: 1, parameters: [] };
    expect(writes).toEqual([
      ['PUT', base + '/' + row.id, { draftSubject: '原主题', draftBody: { text: '编辑正文' }, parameterSchema, version: 1 }],
      ['PUT', base + '/' + row.id, { draftSubject: '新主题', draftBody: { text: '确认正文' }, parameterSchema, version: 2 }]
    ]);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
    expect(errors).toEqual([]);
  });
}
