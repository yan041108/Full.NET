import { expect, test } from '@playwright/test';
import {
  adminOrigin,
  clickMainNavLink,
  loginAsHostAdmin,
  trackUiAccessToken,
  loginHostAdminAccessToken,
  uploadHostFileViaApi
} from './support/real-stack-auth.mjs';

const apiBaseUrl = process.env.FULLNET_E2E_API_URL ?? 'http://localhost:5149';

function authHeaders(token, origin) {
  return {
    Authorization: `Bearer ${token}`,
    Origin: origin,
    'Content-Type': 'application/json'
  };
}

async function getCurrentUserId(request, token, origin) {
  const response = await request.get(`${apiBaseUrl}/api/v1/me`, {
    headers: { Authorization: `Bearer ${token}`, Origin: origin }
  });
  expect(response.ok()).toBeTruthy();
  const user = await response.json();
  return user.id;
}

async function requireRegisteredEmailChannel(request, token, origin) {
  const response = await request.get(`${apiBaseUrl}/api/v1/notifications/provider-types`, {
    headers: { Authorization: `Bearer ${token}`, Origin: origin }
  });
  expect(response.ok()).toBeTruthy();
  const providerTypes = await response.json();
  test.skip(
    !providerTypes.some(provider => provider.supportedChannelKeys?.includes('email')),
    'Email attachment intent requires a registered email provider; Inbox coverage remains active.'
  );
}

// 受控 Producer/Scene 目录是分类与合法渠道的唯一权威，缺失声明时受理失败关闭；
// 因此用例必须先按当前环境实际注册的渠道声明目录项，重复运行保持幂等。
async function ensureAttachmentsProducerScene(request, token, origin) {
  const headers = authHeaders(token, origin);
  const listResponse = await request.get(
    `${apiBaseUrl}/api/v1/notifications/producer-scenes?page=1&pageSize=100`,
    { headers }
  );
  expect(listResponse.ok()).toBeTruthy();
  const page = await listResponse.json();
  if (page.items?.some(
    item => item.producerKey === 'e2e.notifications' && item.sceneKey === 'e2e.attachments'
  )) {
    return;
  }

  const providerTypesResponse = await request.get(`${apiBaseUrl}/api/v1/notifications/provider-types`, {
    headers
  });
  expect(providerTypesResponse.ok()).toBeTruthy();
  const providerTypes = await providerTypesResponse.json();
  const allowedChannelKeys = [
    'inbox',
    ...(providerTypes.some(provider => provider.supportedChannelKeys?.includes('email'))
      ? ['email']
      : [])
  ];
  const response = await request.post(`${apiBaseUrl}/api/v1/notifications/producer-scenes`, {
    headers,
    data: {
      producerKey: 'e2e.notifications',
      sceneKey: 'e2e.attachments',
      policyCategoryKey: 'transactional',
      allowedChannelKeys,
      emergencyOverrideAllowed: false
    }
  });
  expect(response.status()).toBe(201);
}

async function createTemplate(request, headers, templateKey, channelKey) {
  const response = await request.post(`${apiBaseUrl}/api/v1/notifications/templates`, {
    headers,
    data: {
      templateKey,
      channelKey,
      contentCategoryKey: 'transactional',
      draftSubject: 'E2E 附件',
      draftBody: { text: '正文 {{name}}' },
      parameterSchema: {
        schemaVersion: 1,
        parameters: [{ name: 'name', typeKey: 'string', required: true, maxLength: 64 }]
      }
    }
  });
  expect(response.status()).toBe(201);
  return response.json();
}

async function publishTemplate(request, headers, template) {
  const response = await request.post(
    `${apiBaseUrl}/api/v1/notifications/templates/${template.id}/publish`,
    { headers, data: { version: template.version, contentClassificationKey: 'c0' } }
  );
  expect(response.ok()).toBeTruthy();
  return response.json();
}

function intentBody(templateKey, userId, idempotencyKey, attachmentFileIds) {
  return {
    producerKey: 'e2e.notifications',
    sceneKey: 'e2e.attachments',
    templateKey,
    recipients: [{ recipientTypeKey: 'user', recipientKey: userId.replace(/-/g, '') }],
    parameters: { name: 'E2E' },
    idempotencyKey,
    attachmentFileIds
  };
}

test('投递运维只撤回明确读取并确认的站内信意图', async ({ page, request }, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue' || process.env.FULLNET_E2E_SKIP_BOOTSTRAP === '1',
    '仅在自行启动的隔离栈内创建站内信');
  const origin = adminOrigin('vue');
  // 同一账号再次登录会使测试预登录的会话失效，准备数据与最终核对均使用当前页面会话。
  const accessToken = trackUiAccessToken(page);
  await loginAsHostAdmin(page);
  const token = accessToken();
  const headers = authHeaders(token, origin);
  const self = await getCurrentUserId(request, token, origin);
  const stamp = Date.now().toString(36);
  await ensureAttachmentsProducerScene(request, token, origin);
  const key = `e2e.withdraw.${stamp}`;
  const template = await createTemplate(request, headers, key, 'inbox');
  await publishTemplate(request, headers, template);
  const intents = apiBaseUrl + '/api/v1/notifications/intents';
  const create = async suffix => {
    const response = await request.post(intents, {
      headers, data: intentBody(key, self, `withdraw-${stamp}-${suffix}`, [])
    });
    expect(response.status()).toBe(201);
    return response.json();
  };
  const first = await create('a');
  const second = await create('b');
  expect(first.id).not.toBe(second.id);
  const writes = [];
  page.on('request', req => {
    if (req.method() === 'POST' && req.url().endsWith('/revoke')) {
      writes.push({ path: new URL(req.url()).pathname, body: req.postDataJSON() });
    }
  });
  await clickMainNavLink(page, /投递运维/, '通知');
  const input = page.getByTestId('notification-intent-id');
  const load = page.getByTestId('notification-intent-load');
  const target = page.getByTestId('notification-intent-target');
  const revoke = page.getByTestId('notification-intent-revoke');
  await input.fill(first.id);
  await load.click();
  await expect(target).toContainText(first.id);
  await expect(revoke).toBeEnabled();
  await input.fill(second.id);
  await expect(target).toHaveCount(0);
  await expect(revoke).toBeDisabled();
  await load.click();
  await expect(target).toContainText(second.id);
  await revoke.click();
  const dialog = page.getByRole('dialog').filter({ hasText: second.id });
  await dialog.getByRole('textbox').fill('撤回隔离验收通知');
  const result = page.waitForResponse(res => res.request().method() === 'POST' && res.url().endsWith('/revoke'));
  await dialog.locator('.el-message-box__btns .el-button--primary').click();
  const response = await result;
  expect(response.status()).toBe(200);
  expect(await response.json()).toMatchObject({ crossedSendBoundary: 0, revokedInboxMessages: 1 });
  await expect(page.getByTestId('notification-revocation-result')).toContainText(second.id);
  await expect(revoke).toBeDisabled();
  await load.click();
  await expect(target).toContainText('已撤回');
  await expect(revoke).toBeDisabled();
  expect(writes).toEqual([{ path: `/api/v1/notifications/intents/${second.id}/revoke`,
    body: { revision: second.revision, reason: '撤回隔离验收通知' } }]);
  for (const intent of [first, second]) {
    const read = await request.get(intents + '/' + intent.id, { headers: authHeaders(accessToken(), origin) });
    expect(read.status()).toBe(200);
    const revoked = intent.id === second.id;
    expect(await read.json()).toMatchObject({ id: intent.id, statusKey: revoked ? 'revoked' : first.statusKey,
      revision: intent.revision + (revoked ? 1 : 0) });
  }
});

test('Inbox Intent 拒绝附件引用（清单 43）', async ({ request }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);
  const token = await loginHostAdminAccessToken(request, clientKind);
  const headers = authHeaders(token, origin);
  const stamp = Date.now().toString(36);
  await ensureAttachmentsProducerScene(request, token, origin);
  const templateKey = `e2e.inbox.attach.${stamp}`.slice(0, 32);
  const template = await createTemplate(request, headers, templateKey, 'inbox');
  await publishTemplate(request, headers, template);
  const file = await uploadHostFileViaApi(request, clientKind, {
    fileName: `e2e-${stamp}.pdf`,
    content: '%PDF-1.4 e2e',
    contentType: 'application/pdf',
    accessToken: token
  });
  const userId = await getCurrentUserId(request, token, origin);

  const response = await request.post(`${apiBaseUrl}/api/v1/notifications/intents`, {
    headers,
    data: intentBody(templateKey, userId, `idem-inbox-${stamp}`, [file.id])
  });
  expect(response.status()).toBe(400);
  expect((await response.json()).code).toBe('notifications.intent_attachment_invalid');
});

test('Email Intent 可绑定 Files 引用附件（清单 43 API）', async ({ request }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);
  const token = await loginHostAdminAccessToken(request, clientKind);
  const headers = authHeaders(token, origin);
  const stamp = Date.now().toString(36);
  await requireRegisteredEmailChannel(request, token, origin);
  await ensureAttachmentsProducerScene(request, token, origin);
  const templateKey = `e2e.email.attach.${stamp}`.slice(0, 32);
  const template = await createTemplate(request, headers, templateKey, 'email');
  await publishTemplate(request, headers, template);
  const file = await uploadHostFileViaApi(request, clientKind, {
    fileName: `report-${stamp}.pdf`,
    content: '%PDF-1.4 e2e attachment',
    contentType: 'application/pdf',
    accessToken: token
  });
  const userId = await getCurrentUserId(request, token, origin);

  const response = await request.post(`${apiBaseUrl}/api/v1/notifications/intents`, {
    headers,
    data: intentBody(templateKey, userId, `idem-email-${stamp}`, [file.id])
  });
  expect(response.status()).toBe(201);
  const intent = await response.json();
  expect(intent.attachments).toHaveLength(1);
  expect(intent.attachments[0].fileId).toBe(file.id);

  const detailResponse = await request.get(
    `${apiBaseUrl}/api/v1/notifications/intents/${intent.id}`,
    { headers: { Authorization: `Bearer ${token}`, Origin: origin } }
  );
  expect(detailResponse.ok()).toBeTruthy();
  const detail = await detailResponse.json();
  expect(detail.attachments).toHaveLength(1);
});

test('Email Intent 拒绝不允许的附件扩展名（清单 43）', async ({ request }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);
  const token = await loginHostAdminAccessToken(request, clientKind);
  const headers = authHeaders(token, origin);
  const stamp = Date.now().toString(36);
  await requireRegisteredEmailChannel(request, token, origin);
  await ensureAttachmentsProducerScene(request, token, origin);
  const templateKey = `e2e.email.bad.${stamp}`.slice(0, 32);
  const template = await createTemplate(request, headers, templateKey, 'email');
  await publishTemplate(request, headers, template);
  const file = await uploadHostFileViaApi(request, clientKind, {
    fileName: `bad-${stamp}.exe`,
    content: 'MZ',
    contentType: 'application/octet-stream',
    accessToken: token
  });
  const userId = await getCurrentUserId(request, token, origin);

  const response = await request.post(`${apiBaseUrl}/api/v1/notifications/intents`, {
    headers,
    data: intentBody(templateKey, userId, `idem-bad-${stamp}`, [file.id])
  });
  expect(response.status()).toBe(400);
  expect((await response.json()).code).toBe('notifications.intent_attachment_invalid');
});
