import { expect, test } from '@playwright/test';
import { loginAsHostUser } from './support/real-stack-auth.mjs';

test('提交已生效但回包丢失时，浏览器以原身份重试并刷新账本状态', async ({ page }) => {
  test.setTimeout(90_000);
  const runId = process.env.FULLNET_E2E_RECONCILIATION_RUN_ID;
  const username = process.env.FULLNET_E2E_RECONCILIATION_USERNAME;
  const password = process.env.FULLNET_E2E_PASSWORD;
  if (!runId || !username || !password) throw new Error('缺少本地对账浏览器夹具。');

  const path = `/api/v1/ai/agent/runs/${runId}/reconciliation`;
  const writes = [];
  await page.route(`**${path}`, async route => {
    if (route.request().method() !== 'POST') return route.continue();
    writes.push(route.request().postDataJSON());
    if (writes.length !== 1) return route.continue();

    // 先让正式 API 完成写入，再丢弃成功响应，浏览器不得收到合成的业务结果。
    const upstream = await route.fetch();
    expect(upstream.status()).toBe(200);
    expect(await upstream.json()).toBe(true);
    await route.abort('connectionreset');
  });

  await loginAsHostUser(page, username, password);
  await page.goto('/#/ai/agent-runs');
  await page.getByTestId('ai-agent-runs-id').fill(runId);
  await page.getByTestId('ai-agent-runs-load').click();
  const panel = page.getByTestId('ai-reconciliation-panel');
  await panel.getByRole('button', { name: '读取账本', exact: true }).click();
  await expect(panel).toContainText('2000-01');

  const digest = 'A'.repeat(64);
  const evidence = panel.getByRole('textbox', { name: '核证材料 SHA-256 摘要', exact: true });
  const submit = panel.getByRole('button', { name: '关闭并记录对账', exact: true });
  const reviewLabel = '我已核对外部执行结果及证据，确认关闭此运行';
  await evidence.fill(digest);
  await panel.getByRole('switch').click();
  await panel.getByRole('textbox', { name: '输入 Token', exact: true }).fill('10');
  await panel.getByRole('textbox', { name: '输出 Token', exact: true }).fill('2');
  await panel.getByRole('textbox', { name: '缓存输入 Token（可选）', exact: true }).fill('3');
  await panel.getByText(reviewLabel, { exact: true }).click();
  await expect(panel.getByRole('checkbox', { name: reviewLabel })).toBeChecked();

  await submit.click();
  await expect(panel).toContainText('对账处理失败');
  await expect(evidence).toHaveValue(digest);
  await expect(submit).toBeEnabled();
  const replay = page.waitForResponse(response => response.request().method() === 'POST'
    && new URL(response.url()).pathname === path);
  await submit.click();
  expect((await replay).status()).toBe(200);
  await expect(panel).toHaveCount(0);
  await expect(page.getByText('failed', { exact: true }).first()).toBeVisible();
  expect(writes).toHaveLength(2);
  expect(writes[0]).toEqual({ clientRequestId: expect.any(String), expectedVersion: expect.any(Number),
    evidenceDigest: digest, inputTokens: 10, outputTokens: 2, cachedInputTokens: 3 });
  expect(writes[1]).toEqual(writes[0]);
});
