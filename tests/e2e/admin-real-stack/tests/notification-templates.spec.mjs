import { expect, test } from '@playwright/test';
import { clickMainNavLink, loginAsHostAdmin } from './support/real-stack-auth.mjs';

test('模板在隔离栈保留必填整数参数并只发布保存后的正文', async ({ page }, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue' || process.env.FULLNET_E2E_SKIP_BOOTSTRAP === '1',
    '仅在自行启动的隔离栈创建站内信模板');
  await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
  const base = '/api/v1/notifications/templates';
  const key = 'local.template.' + Date.now().toString(36);
  const field = name => page.getByTestId('notification-templates-' + name);
  const errors = [];
  const writes = [];
  page.on('pageerror', error => errors.push(error.message));
  page.on('request', request => {
    const path = new URL(request.url()).pathname;
    if (['POST', 'PUT'].includes(request.method()) && path.startsWith(base)) {
      writes.push([path, request.postDataJSON()]);
    }
  });
  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /通知模板/, '通知');
  await field('key').fill(key);
  await field('subject').fill('本地测试');
  await field('body').fill('数量 {count}');
  await field('parameter-name').fill('count');
  await field('parameter-type').click();
  await page.getByRole('option', { name: 'integer' }).click();
  await field('parameter-required').click();
  await field('parameter-add').click();

  async function change(action, version) {
    const read = page.waitForResponse(response => response.request().method() === 'GET'
      && new URL(response.url()).pathname === base);
    await field(action).click();
    const row = (await (await read).json()).items.find(item => item.templateKey === key);
    expect(row.version).toBe(version);
    await expect(field('publish')).toBeEnabled();
    await expect(page.locator('.notification-templates-param-list')).toContainText('必填参数');
    return row;
  }

  const created = await change('create', 1);
  const path = base + '/' + created.id;
  const param = { name: 'count', typeKey: 'integer', required: true };
  expect(JSON.parse(created.draftParameterSchemaJson).parameters).toEqual([param]);
  await field('body').fill('更新数量 {count}');
  await expect(field('publish')).toBeDisabled();
  const saved = await change('save', 2);
  expect(JSON.parse(saved.draftBodyJson)).toEqual({ text: '更新数量 {count}' });
  const published = await change('publish', 3);
  expect(published.latestPublishedVersionNumber).toBe(1);
  await expect(page.getByRole('row').filter({ hasText: key })).toContainText('已发布 v1');
  const draft = { draftSubject: '本地测试',
    parameterSchema: { schemaVersion: 1, parameters: [{ ...param, maxLength: null }] } };
  expect(writes).toEqual([
    [base, { ...draft, draftBody: { text: '数量 {count}' }, templateKey: key,
      localeTag: 'zh-CN', defaultLocaleTag: 'zh-CN', contentCategoryKey: 'transactional', channelKey: 'inbox' }],
    [path, { ...draft, draftBody: { text: '更新数量 {count}' }, version: 1 }],
    [path + '/publish', { version: 2, contentClassificationKey: 'c1' }]
  ]);
  expect(errors).toEqual([]);
});
