import { expect, test } from '@playwright/test';

for (const workflow of [true, false]) {
  test(workflow ? '从工作流进入钱包并切换历史计划' : '仅有积分权限时直接进入钱包并保留大整数', async ({ page }) => {
    await verifyWallet(page, workflow);
  });
}

for (const workflow of [true, false]) {
  test(workflow ? '工作流打开后登记登录，瞬时故障重试不阻塞页面' : '直接进入钱包后自动登记且历史查询不重复投递', async ({ page }) => {
    await verifyWallet(page, workflow, true);
  });
}

test('确认推广条款，丢失响应后按原请求键重试', async ({ page }) => {
  await verifyWallet(page, false, false, { promoter: true });
});

test('本人生成、更换并撤销推广二维码，按期间读取历史渠道统计', async ({ page }) => {
  await verifyWallet(page, false, false, { referrals: true });
});

test('本人确认来源后再绑定，不在确认时自动归属', async ({ page }) => {
  await verifyWallet(page, false, false, { attribution: true });
});

async function verifyWallet(page, workflow, automatic = false, { promoter = false, referrals = false, attribution = false } = {}) {
  const id = '019bc2b1-2a40-7cc3-8992-a80de51bf296';
  const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf297';
  const sessionId = '019bc2b1-2a40-7cc3-8992-a80de51bf298';
  const programId = '019bc2b1-2a40-7cc3-8992-a80de51bf299';
  const past = '019bc2b1-2a40-7cc3-8992-a80de51bf288';
  const amount = '9007199254740993';
  const days = [];
  const submitted = [];
  let reports = 0;
  let applied = 0;
  let referral;
  let linkAttempts = 0;
  const statsPeriods = [];
  let sourceConfirmed = 0;
  let sourceBound = 0;
  let observationReads = 0;
  let appealSubmissions = 0;
  const reference = 'a'.repeat(40);
  const linkPath = '/api/v1/growth/me/referral-links';
  const responses = {
    '/growth/me/activation': { status: 'ReviewRequired', amount: '50', activityDate: null },
    '/growth/me/tasks': { programId, ruleVersion: 3, timeZoneId: 'Asia/Shanghai', today: 20261230,
      loginEnabled: true, loginQueued: false, canConfirm: true, workflowEnabled: true, loginAmount: '4', workflowAmount: '1', learningAmount: '3', stackingMode: 'WorkflowLearning', groupClaimed: false, days: [] },
    '/growth/me/checkins': { programId, requestId: id, timeZoneId: 'Asia/Shanghai', today: 20261230,
      streakDay: 0, todayAmount: '3', canCheckin: true, days },
    '/points/me/history': [{ programId: past, createdAtUtc: '2025-12-30T00:00:00Z' }],
    '/auth/login': { accessToken: 'wallet-test', tokenType: 'Bearer', expiresAtUtc: '2099-01-01T00:00:00Z' },
    '/me': { id, username: 'wallet', displayName: '会员', tenantId, actorScope: 'host',
      scope: 'tenant:' + tenantId.replaceAll('-', ''), isSuperAdministrator: false, passwordChangeRequired: false,
      permissions: workflow ? ['workflow.todos.read', 'points.wallets.read', 'growth.checkins.read', 'growth.checkins.create', 'growth.tasks.read', 'growth.tasks.confirm_login', 'growth.activation.read'] : ['points.wallets.read'],
      sessionId, preferredLocale: 'zh-CN', profileVersion: 1 },
    '/workflow/todos/mine': { items: [], page: 1, pageSize: 20, total: 0 },
    '/points/me/accounts': { programId, productCode: 'education', available: amount, frozen: '600', debt: '500', pending: '0', blocked: false, version: 1 },
    '/points/me/entries': [{ sequenceNo: '1', entryKind: 'Grant', availableDelta: amount, pendingDelta: '0',
      debtDelta: '0', frozenDelta: '0', expiredAmount: '0', createdAtUtc: '2026-12-30T00:00:00Z' },
      { sequenceNo: '2', entryKind: 'Released', availableDelta: '100', pendingDelta: '0',
        debtDelta: '0', frozenDelta: '-600', expiredAmount: '500', createdAtUtc: '2026-12-30T01:00:00Z' },
      { sequenceNo: '3', entryKind: 'Debt', availableDelta: '0', pendingDelta: '0',
        debtDelta: '800', frozenDelta: '0', expiredAmount: '0', createdAtUtc: '2026-12-30T02:00:00Z' },
      { sequenceNo: '4', entryKind: 'DebtOffset', availableDelta: '-300', pendingDelta: '0',
        debtDelta: '-300', frozenDelta: '0', expiredAmount: '0', createdAtUtc: '2026-12-30T03:00:00Z' }],
    '/points/me/batches': [{ id, remaining: amount, expiresAtUtc: '2027-12-30T00:00:00Z' }]
  };
  if (automatic) responses['/me'].permissions.push('growth.tasks.enter_product', 'growth.tasks.read');
  if (promoter) responses['/me'].permissions.push('growth.promoters.read_self', 'growth.promoters.apply');
  if (referrals) responses['/me'].permissions.push('growth.referral_links.read', 'growth.referral_links.write');
  if (attribution) responses['/me'].permissions.push('growth.referrals.read_self', 'growth.referrals.confirm', 'growth.referral_appeals.create');
  await page.route('**/api/v1/**', route => {
    const url = new URL(route.request().url());
    const bound = { status: 'Attributed', confirmedSources: 0, channelNo: 2, boundAtUtc: '2026-12-30T00:02:00Z',
      bindingId: '019bc2b1-2a40-7cc3-8992-a80de51bf296', budgetStatus: 'Pending' };
    if (url.pathname === '/api/v1/growth/me/referral-observations/' + bound.bindingId) {
      expect(sourceBound).toBe(1);
      observationReads++;
      const verified = observationReads > 1;
      return route.fulfill({ json: { bindingId: bound.bindingId, status: verified ? 'Qualified' : 'Observing',
        fromUtc: '2026-12-30T00:00:00Z', observeUntilUtc: '2027-01-06T00:00:00Z', graceUntilUtc: '2027-01-09T00:00:00Z',
        verifiedAtUtc: verified ? '2027-01-09T00:00:05Z' : null, activeDays: 3,
        milestones: ['ContactVerified', 'CoreTask', 'ActiveDay'], inviterCandidatePoints: '70', recipientCandidatePoints: '30', reviewStatus: null,
        installments: { inviterIssued: '70', recipientIssued: '30' },
        settlement: verified ? { inviterIssued: '70', recipientIssued: '30', inviterReleased: '30', recipientReleased: '0',
          settledAtUtc: '2027-01-09T00:01:00Z' } : null } });
    }
    if (url.pathname === '/api/v1/growth/me/referrals/' + bound.bindingId + '/appeal') {
      if (route.request().method() === 'GET' && !appealSubmissions)
        return route.fulfill({ status: 404, json: { status: 404, code: 'growth.referral_case.missing' } });
      if (route.request().method() === 'POST') {
        expect(route.request().postDataJSON()).toEqual({ reason: '请复核补入的进阶任务凭证' });
        appealSubmissions++;
      }
      const pending = route.request().method() === 'POST';
      return route.fulfill({ json: { id: '019bc2b1-2a40-7cc3-8992-a80de51bf247', bindingId: bound.bindingId,
        status: pending ? 'Pending' : 'PendingBudget', appealUntilUtc: '2027-01-23T00:00:00Z',
        reason: '请复核补入的进阶任务凭证', createdAtUtc: '2027-01-10T00:01:00Z',
        note: pending ? null : '已核对任务凭证', reviewedAtUtc: pending ? null : '2027-01-11T00:01:00Z',
        inviterSupplement: 0, recipientSupplement: 0, paidAtUtc: null } });
    }
    if (url.pathname === '/api/v1/growth/me/referrals') return route.fulfill({ json: sourceBound ? bound : {
      status: 'Open', confirmedSources: sourceConfirmed, channelNo: null, boundAtUtc: null, bindingId: null, budgetStatus: 'NotOffered'
    } });
    if (url.pathname === '/api/v1/growth/me/referral-sources/confirmations') {
      expect(route.request().method()).toBe('POST');
      expect(route.request().postDataJSON()).toEqual({ reference });
      sourceConfirmed++;
      return route.fulfill({ json: { receivedAtUtc: '2026-12-30T00:00:00Z' } });
    }
    if (url.pathname === '/api/v1/growth/me/referral-bindings') {
      expect(route.request().method()).toBe('POST');
      expect(sourceConfirmed).toBe(1);
      sourceBound++;
      return route.fulfill({ json: bound });
    }
    if (url.pathname === '/api/v1/growth/me/referral-channels') {
      expect(route.request().method()).toBe('GET');
      const period = url.searchParams.get('days');
      statsPeriods.push(period);
      return route.fulfill({ json: {
        fromUtc: period === '30' ? '2026-12-01T00:00:00Z' : '2026-12-24T00:00:00Z', untilUtc: '2026-12-30T01:00:00Z',
        items: Array.from({ length: 10 }, (_, i) => ({ channelNo: i + 1,
          captured: i !== 0 ? '0' : period === '30' ? '9007199254740993' : '3',
          attributed: i === 0 ? '1' : '0', requested: i === 0 ? '1' : '0' }))
      } });
    }
    if (url.pathname === linkPath) {
      if (route.request().method() === 'GET')
        return route.fulfill({ json: { items: referral ? [referral] : [], requestId: referral ? sessionId : id } });
      expect(route.request().postDataJSON()).toEqual({
        requestId: referral ? sessionId : id, channelNo: 1, previousId: referral?.id ?? null
      });
      linkAttempts++;
      const version = referral ? 2 : 1;
      referral = { id: version === 1 ? past : programId, channelNo: 1, version, status: 'Active',
        shareUrl: 'https://education.test/join#referralCode=' + (version === 1 ? 'a' : 'b').repeat(32) + '&product=education',
        expiresAtUtc: version === 1 ? '2099-01-01T00:00:00Z' : '2099-01-02T00:00:00Z' };
      return route.fulfill({ json: referral });
    }
    if (url.pathname === linkPath + '/' + programId + '/revocations') {
      expect(route.request().method()).toBe('POST');
      referral = { ...referral, status: 'Revoked', shareUrl: null };
      return route.fulfill({ json: referral });
    }
    if (url.pathname === '/api/v1/growth/me/promoter-applications') {
      if (route.request().method() === 'GET') return route.fulfill({ json: {
        terms: { version: 2, text: '仅在当前产品内参与。' }, application: null, history: [], requestId: id
      } });
      expect(route.request().postDataJSON()).toEqual({ termsVersion: 2, requestId: id });
      applied++;
      if (applied === 1) return route.fulfill({ status: 503, json: { status: 503 } });
      return route.fulfill({ json: { id: past, userId: id, status: 'Pending', version: 1, termsVersion: 2,
        createdAtUtc: '2026-12-30T00:00:00Z' } });
    }
    if (url.searchParams.get('program') === past) {
      return route.fulfill({ json: url.pathname.endsWith('/accounts')
        ? { programId: past, productCode: 'education', available: '0', frozen: '0', debt: '0', pending: '0', blocked: false, version: 2 }
        : [] });
    }
    if (url.pathname.endsWith('/growth/me/tasks/login-entry')) {
      reports++;
      expect(automatic).toBe(true);
      expect(route.request().method()).toBe('POST');
      expect(route.request().postData() ?? '').toBe('');
      if (reports === 1 && workflow) return route.fulfill({ status: 503, json: { status: 503 } });
      responses['/growth/me/tasks'].loginQueued = true;
      responses['/growth/me/tasks'].canConfirm = false;
      return route.fulfill({ json: { recorded: true } });
    }
    if (url.pathname.endsWith('/growth/me/tasks/login')) {
      expect(route.request().method()).toBe('POST');
      expect(route.request().postDataJSON()).toEqual({ programId, ruleVersion: 3, activityDate: 20261230 });
      return route.fulfill({ json: { id, kind: 'Login', status: 'Submitted', amount: '4', activityDate: 20261230 } });
    }
    if (url.pathname.endsWith('/growth/me/checkins') && route.request().method() === 'POST') {
      submitted.push(route.request().postDataJSON());
      if (submitted.length === 1) return route.fulfill({ status: 503, json: { status: 503 } });
      days.push({ id, activityDate: 20261230, streakDay: 1, amount: '3', status: 'Submitted' });
      responses['/growth/me/checkins'].canCheckin = false;
      return route.fulfill({ json: days[0] });
    }
    const value = responses[url.pathname.slice('/api/v1'.length)];
    return route.fulfill({ status: value ? 200 : 404, json: value ?? { status: 404 } });
  });
  await page.goto('/#/pages/identity/login');
  await page.getByRole('textbox').nth(0).fill('wallet');
  await page.getByRole('textbox').nth(1).fill('test');
  await page.getByTestId('login-submit').click();
  if (workflow) await page.getByText('我的积分', { exact: true }).first().click();
  await expect(page.getByText(amount, { exact: true })).toHaveCount(3);
  await expect(page.getByText('已冻结 · 600', { exact: true })).toBeVisible();
  await expect(page.getByText('待追偿 · 500', { exact: true })).toBeVisible();
  await expect(page.getByText('后续奖励抵扣', { exact: true })).toBeVisible();
  await expect(page.getByText('待追偿 · -300', { exact: true })).toBeVisible();
  await expect(page.getByText('已冻结 · -600', { exact: true })).toBeVisible();
  await expect(page.getByText('到期未返还 · 500', { exact: true })).toBeVisible();
  await expect(page.getByText('奖励到账')).toBeVisible();
  await expect(page.getByText('2027-12-30 00:00 UTC')).toBeVisible();
  if (workflow) {
    await expect(page.getByText('身份关联待核查，奖励已暂停')).toBeVisible();
    await page.getByText('立即签到').click();
    await expect(page.getByText('请刷新确认最新签到结果')).toBeVisible();
    await page.getByText('立即签到').click();
    await expect(page.getByText('签到成功，奖励处理中', { exact: true })).toBeVisible();
    await expect(page.getByText('本人发起的指定工作流完成', { exact: false })).toBeVisible();
    await expect(page.getByText('工作流与学习每天只计最先登记的一项。')).toBeVisible();
    await expect(page.getByText('完成指定课程 · +3', { exact: true })).toBeVisible();
    if (!automatic) {
      await expect(page.getByText('交互登录 · +4', { exact: true })).toBeVisible();
      await page.getByText('确认登录', { exact: true }).click();
      await expect(page.getByText('已提交，奖励处理中', { exact: false })).toBeVisible();
    } else await expect(page.getByText('登录已登记，等待处理奖励。')).toBeVisible();
    await expect(page.getByText('确认登录', { exact: true })).toHaveCount(0);
    expect(submitted).toHaveLength(2);
    expect(submitted[0]).toEqual({ programId, requestId: id, activityDate: 20261230 });
    expect(submitted[1]).toEqual(submitted[0]);
  } else await expect(page.getByText('每日签到')).toHaveCount(0);
  if (automatic) await expect(page.getByText('登录已登记，等待处理奖励。')).toBeVisible();
  await page.getByText('历史钱包', { exact: true }).click();
  await page.getByText('2025-12-30 · e51bf288').click();
  await expect(page.getByText('历史钱包 · e51bf288')).toBeVisible();
  await expect(page.getByText('已冻结 · 0', { exact: true })).toBeVisible();
  await expect(page.getByText('每日签到')).toHaveCount(0);
  await expect(page.getByText('每日任务')).toHaveCount(0);
  await expect(page.getByText('身份关联待核查，奖励已暂停')).toHaveCount(0);
  await expect(page.getByText(amount, { exact: true })).toHaveCount(0);
  await page.getByText('当前钱包', { exact: true }).click();
  await expect(page.getByText(amount, { exact: true })).toHaveCount(3);
  expect(reports).toBe(automatic ? (workflow ? 2 : 1) : 0);
  if (attribution) {
    const panel = page.locator('.referral-attribution');
    const confirm = panel.getByText('确认此来源', { exact: true });
    await expect(confirm).toHaveAttribute('disabled', 'true');
    await panel.locator('uni-input input').fill(reference);
    await confirm.click();
    await expect(panel).toContainText('已确认 1 个来源');
    expect(sourceBound).toBe(0);
    await panel.getByText('绑定最早有效来源', { exact: true }).click();
    await expect(panel).toContainText('邀请归属已登记');
    await expect(panel).toContainText('渠道 2');
    await expect(panel).toContainText('等待核查推广预算');
    const observation = panel.locator('.referral-observation');
    await expect(observation).toContainText('观察期进行中');
    await expect(observation).toContainText('新人活动候选 30 分');
    await expect(observation).toContainText('新人活动分次已发放 30 分');
    await observation.getByText('刷新观察结果', { exact: true }).click();
    await expect(observation).toContainText('观察期条件已核实');
    await expect(observation).toContainText('新人活动已发放 30 分');
    await expect(observation).toContainText('新人活动已释放预占 0 分');
    await observation.getByText('查推广申诉', { exact: true }).click();
    await observation.locator('.referral-appeal').getByRole('textbox').fill('请复核补入的进阶任务凭证');
    await observation.getByText('提交推广申诉', { exact: true }).click();
    await expect(observation).toContainText('申诉待复核');
    await observation.getByText('查推广申诉', { exact: true }).click();
    await expect(observation).toContainText('等待补足专户预算');
    expect(appealSubmissions).toBe(1);
    await expect(confirm).toHaveCount(0);
    expect(sourceBound).toBe(1);
  } else {
    await expect(page.locator('.referral-attribution')).toHaveCount(0);
  }
  if (referrals) {
    const panel = page.locator('.referral-links');
    await panel.getByText('生成渠道链接', { exact: true }).click();
    await expect(panel).toContainText('渠道 1 · 有效');
    await expect(panel.getByText('复制链接', { exact: true })).toBeVisible();
    const qr = panel.getByText('显示二维码', { exact: true });
    const canvas = panel.locator('.referral-qr-canvas canvas');
    const painted = () => canvas.evaluate(element => {
      const data = element.getContext('2d').getImageData(0, 0, element.width, element.height).data;
      return data.some((channel, i) => i % 4 === 3 && channel === 255 && data[i - 3] === 0);
    });
    await qr.click();
    await expect(canvas).toBeVisible();
    await expect.poll(painted).toBe(true);
    const first = await canvas.evaluate(element => element.toDataURL());
    await panel.getByText('更换渠道链接', { exact: true }).click();
    await expect(panel).toContainText('2099-01-02T00:00:00Z');
    await expect(canvas).toHaveCount(0);
    await qr.click();
    await expect.poll(painted).toBe(true);
    expect(await canvas.evaluate((element, original) => element.toDataURL() !== original, first)).toBe(true);
    await panel.getByText('撤销此链接', { exact: true }).click();
    await expect(panel).toContainText('渠道 1 · 已撤销');
    await expect(panel.getByText('复制链接', { exact: true })).toHaveCount(0);
    await expect(canvas).toHaveCount(0);
    expect(linkAttempts).toBe(2);
    await panel.getByText('查看我的渠道统计', { exact: true }).click();
    await expect(panel).toContainText('来源 9007199254740993 · 归属 1 · 预算申请 1');
    await panel.getByText('最近 7 天', { exact: true }).click();
    await expect(panel).toContainText('来源 3 · 归属 1 · 预算申请 1');
    expect(statsPeriods).toEqual(['30', '7']);
  } else {
    await expect(page.locator('.referral-links')).toHaveCount(0);
  }
  if (promoter) {
    const panel = page.locator('.promoter-panel');
    await expect(panel).toContainText('仅在当前产品内参与。');
    const apply = panel.getByText('提交推广申请', { exact: true });
    await expect(apply).toHaveAttribute('disabled', 'true');
    await panel.locator('uni-checkbox').click();
    await expect(apply).not.toHaveAttribute('disabled', 'true');
    await apply.click();
    await expect(panel).toContainText('操作未完成');
    await apply.click();
    await expect(panel).toContainText('待审核');
    expect(applied).toBe(2);
  }
}
