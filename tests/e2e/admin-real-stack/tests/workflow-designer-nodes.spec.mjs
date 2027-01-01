import { expect, test } from '@playwright/test';
import { writeFile } from 'node:fs/promises';
import path from 'node:path';
import { enterDevelopmentTenant, loginAsHostUser, trackUiAccessToken } from './support/real-stack-auth.mjs';

// 同一定义的两个版本有不同的引用关系。旧版本回指父流程，新版本需要发起人手动选人。
test('子流程拒绝循环引用，换用合法版本后保存、重开并发布', { tag: '@subprocess-references' }, async ({ page, request }) => {
  test.setTimeout(120_000);
  page.setDefaultTimeout(12_000);
  const env = process.env;
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const token = trackUiAccessToken(page);
  await loginAsHostUser(page, env.FULLNET_E2E_DESIGNER_USERNAME, env.FULLNET_E2E_PASSWORD);
  async function api(method, resource, data) {
    const response = await request.fetch(env.FULLNET_E2E_API_URL + '/api/v1/workflow/' + resource, {
      method, data, headers: { Authorization: 'Bearer ' + token(), Origin: env.FULLNET_E2E_ADMIN_ORIGIN }
    });
    expect(response.ok(), method + ' ' + resource + ' ' + response.status()).toBeTruthy();
    return response.json();
  }
  const form = await api('POST', 'forms', { formKey: 'browser.reference', draft: {
    schemaVersion: 1, adapterVersion: 1, sections: [{ sectionKey: 'main', fields: [
      { fieldKey: 'title', fieldTypeKey: 'text', required: false, constraints: {} }
    ] }]
  } });
  const formVersion = await api('POST', 'forms/' + form.id + '/publish', { expectedRevision: 1 });
  const node = (nodeKey, nodeTypeKey, next, config = {}) => ({
    nodeKey, nodeTypeKey, nodeSchemaVersion: 1, config: { ...(next ? { nextNodeKeys: [next] } : {}), ...config }
  });
  const draft = (workflowKindKey, ...steps) => ({ schemaVersion: 1, workflowKindKey,
    nodes: [node('start', 'start', steps[0]?.nodeKey ?? 'end'), ...steps, node('end', 'end')] });
  const call = (version, next) => node('child', 'process.subprocess', next, {
    subprocessPolicy: { definitionVersionId: version.id, inputFields: {}, outputFields: {} }, fieldPolicies: {}
  });
  async function update(asset, content) {
    const resource = 'definitions/' + asset.id;
    const current = await api('GET', resource);
    return api('PUT', resource + '/draft', { expectedRevision: current.draftRevision, draft: content });
  }
  const publish = asset => api('POST', 'definitions/' + asset.id + '/publish',
    { expectedRevision: asset.draftRevision, formVersionId: formVersion.id });
  const parent = await api('POST', 'definitions', { definitionKey: 'browser.parent', draft: draft('automation') });
  const first = await publish(parent);
  const review = node('review', 'human.approval', 'end', { assigneePolicy: { sources: [{
    resolverKindKey: 'starter_selected_users', selectionPolicy: { selectionKey: 'reviewer', modeKey: 'single',
      maximumUsers: 1, range: { kindKey: 'specified_users', userIds: [env.FULLNET_E2E_DESIGNER_USERS.split(',')[0]] } }
  }] } });
  const child = await api('POST', 'definitions', {
    definitionKey: 'browser.child', draft: draft('approval', call(first, 'review'), review)
  });
  const circular = await publish(child);
  const legal = await publish(await update(child, draft('approval', review)));
  await update(parent, draft('automation', call(circular, 'end')));

  const button = action => page.getByTestId('workflow-definition-' + action);
  const editor = page.locator('.subprocess-editor');
  const save = editor.getByTestId('subprocess-save');
  const toggle = editor.getByTestId('workflow-subprocess-auto-start');
  const issue = editor.getByTestId('subprocess-reference-issue');
  async function open() {
    await page.locator('.el-table__row').filter({ has: page.getByText(parent.definitionKey, { exact: true }) })
      .getByTestId('workflow-definition-edit').click();
    await button('form-version').selectOption(formVersion.id);
    await expect(button('publish')).toBeEnabled();
    await page.locator('.node-wrap-box[data-node-key="child"] > .content').press('Enter');
    await expect(editor).toBeVisible();
  }
  async function options(label) {
    const input = editor.getByRole('combobox', { name: label, exact: true });
    await expect(input).toBeEnabled();
    // 非搜索下拉框的输入占位不可见，点击可见控件，再按控件关联的列表定位选项。
    await editor.locator('.el-select').filter({ has: page.getByRole('combobox', { name: label, exact: true }) }).click();
    const list = page.locator('#' + await input.getAttribute('aria-controls'));
    await expect(list).toBeVisible();
    return list;
  }
  async function submit(method, endpoint, action) {
    const pending = page.waitForResponse(response => response.request().method() === method &&
      response.url().endsWith('/definitions/' + parent.id + '/' + endpoint));
    await button(action).click();
    const response = await pending;
    expect(response.status()).toBe(200);
    return response.json();
  }
  await page.goto('/#/workflow/definitions');
  await open();
  await expect(issue).toContainText('循环引用');
  await expect(save).toBeDisabled();
  const definitions = await options('子流程定义');
  await expect(definitions.getByRole('option', { name: /browser\.parent/ })).toHaveAttribute('aria-disabled', 'true');
  await page.keyboard.press('Escape');
  await expect(definitions).toBeHidden();
  const versions = await options('固定发布版本');
  await versions.getByRole('option', { name: 'v' + legal.versionNumber, exact: true }).click();
  await expect(issue).toBeHidden();
  await expect(editor.getByTestId('subprocess-confirmation-required')).toBeVisible();
  await expect(save).toBeDisabled();
  await toggle.click();
  await expect(save).toBeEnabled();
  await save.click();
  await expect(editor).toBeHidden();
  const saved = await submit('PUT', 'draft', 'save');
  const policy = { definitionVersionId: legal.id, manualStart: true };
  expect(saved.draft.nodes.find(item => item.nodeKey === 'child').config.subprocessPolicy).toMatchObject(policy);
  await button('close-editor').click();
  await expect(button('save')).toBeHidden();
  await open();
  await expect(save).toBeEnabled();
  await expect(toggle.locator('input')).not.toBeChecked();
  await expect(editor).toContainText('v' + legal.versionNumber);
  await save.click();
  await expect(editor).toBeHidden();
  const published = await submit('POST', 'publish', 'publish');
  const bound = JSON.parse(published.canonicalJson).nodes.find(item => item.nodeKey === 'child');
  expect(bound.config.subprocessPolicy).toMatchObject(policy);
  expect(bound.config.boundSubprocess.definitionVersionId).toBe(legal.id);
  expect(errors).toEqual([]);
  await writeFile(path.join(env.FULLNET_E2E_DESIGNER_DIRECTORY, 'result.json'), JSON.stringify([bound.nodeTypeKey]));
});

// 仅预置父子表单、子版本与空白调用。集合、映射、归约、发起及两次审批必须由页面操作产生。
test('并行子流程按人员逐项发起、配对单项参数并汇总审批结果', { tag: '@subprocess-multi' }, async ({ page, request }) => {
  test.setTimeout(200_000);
  page.setDefaultTimeout(15_000);
  const env = process.env;
  const [owner, first, second] = env.FULLNET_E2E_DESIGNER_USERS.split(',');
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const token = trackUiAccessToken(page);
  await loginAsHostUser(page, env.FULLNET_E2E_DESIGNER_USERNAME, env.FULLNET_E2E_PASSWORD);
  async function api(method, resource, data) {
    const response = await request.fetch(env.FULLNET_E2E_API_URL + '/api/v1/workflow/' + resource, {
      method, data, headers: { Authorization: 'Bearer ' + token(), Origin: env.FULLNET_E2E_ADMIN_ORIGIN }
    });
    expect(response.ok(), resource + ' ' + response.status()).toBeTruthy();
    return response.json();
  }
  const field = (fieldKey, fieldTypeKey, constraints = {}) => ({ fieldKey, fieldTypeKey, constraints, required: false });
  const choices = (key, options) => field(key, 'checkbox', { options });
  async function form(formKey, fields) {
    const asset = await api('POST', 'forms', { formKey, draft: {
      schemaVersion: 1, adapterVersion: 1, sections: [{ sectionKey: 'main', fields }]
    } });
    return api('POST', 'forms/' + asset.id + '/publish', { expectedRevision: 1 });
  }
  const people = [first, second];
  const childForm = await form('browser.multi.child', [field('subject', 'text'), field('score', 'integer')]);
  const parentForm = await form('browser.multi.parent', [choices('people', people), choices('labels', ['green', 'blue']),
    choices('actors', people), field('total', 'integer'), field('accepted', 'switch')]);
  const node = (nodeKey, nodeTypeKey, config) => ({ nodeKey, nodeTypeKey, nodeSchemaVersion: 1, config });
  const draft = (workflowKindKey, step) => ({ schemaVersion: 1, workflowKindKey, nodes: [
    node('start', 'start', { nextNodeKeys: [step.nodeKey] }), step, node('end', 'end', {})
  ] });
  const child = await api('POST', 'definitions', { definitionKey: 'browser.multi.child', draft: draft('approval',
    node('review', 'human.approval', { nextNodeKeys: ['end'], fieldPolicies: { subject: 'readOnly', score: 'editable' },
      assigneePolicy: { sources: [{ resolverKindKey: 'specified_users', userIds: [owner] }] } })) });
  const version = await api('POST', 'definitions/' + child.id + '/publish',
    { expectedRevision: child.draftRevision, formVersionId: childForm.id });
  const parent = await api('POST', 'definitions', { definitionKey: 'browser.multi.parent', draft: draft('automation',
    node('children', 'process.subprocess', { nextNodeKeys: ['end'], fieldPolicies: {},
      subprocessPolicy: { definitionVersionId: version.id, inputFields: {}, outputFields: {} } })) });
  const editor = page.locator('.subprocess-editor');
  const save = editor.getByTestId('subprocess-save');
  const button = action => page.getByTestId('workflow-definition-' + action);
  const row = page.locator('.el-table__row').filter({ has: page.getByText(parent.definitionKey, { exact: true }) });
  async function open() {
    await row.getByTestId('workflow-definition-edit').click();
    await button('form-version').selectOption(parentForm.id);
    await expect(button('publish')).toBeEnabled();
    await page.locator('.node-wrap-box[data-node-key="children"] > .content').press('Enter');
    await expect(save).toBeEnabled();
  }
  async function choose(label, option) {
    const combo = editor.getByRole('combobox', { name: label, exact: true });
    await editor.locator('.el-select')
      .filter({ has: page.getByRole('combobox', { name: label, exact: true }) }).click();
    const list = page.locator('#' + await combo.getAttribute('aria-controls'));
    await list.getByRole('option', { name: option, exact: true }).click();
    await expect(list).toBeHidden();
  }
  async function submit(action, method, suffix, status) {
    const pending = page.waitForResponse(response => response.request().method() === method &&
      response.url().endsWith('/api/v1/workflow/' + suffix));
    await action.click();
    const response = await pending;
    expect(response.status(), suffix + ' ' + (await response.text()).slice(0, 350)).toBe(status);
    return response.json();
  }
  const expected = {
    subprocessPolicy: { definitionVersionId: version.id, inputFields: {}, outputFields: { total: 'score' } },
    multiInstancePolicy: { modeKey: 'parallel', source: { kindKey: 'collection_field', itemTypeKey: 'user', fieldKey: 'people',
      maximumCount: 2, itemSourceFieldKey: 'labels', itemFieldKey: 'subject' }, emptyModeKey: 'reject',
      requiredPercentage: 100, outputReducers: { total: 'sum' } },
    starterPolicy: { source: { kindKey: 'item_user' }, resultFieldKey: 'actors' }, resultCallbackFieldKey: 'accepted',
    fieldPolicies: { people: 'readOnly', labels: 'readOnly', actors: 'editable', total: 'editable', accepted: 'editable' }
  };
  await page.goto('/#/workflow/definitions');
  await open();
  await choose('执行方式', '并行多实例');
  await choose('项来源', '表单集合字段');
  await expect(save).toBeDisabled();
  await choose('集合类型', '人员（UUID 多选）');
  await choose('父流程来源字段', 'people');
  await editor.getByTestId('subprocess-map-item').click();
  await expect(save).toBeDisabled();
  await choose('单项来源', 'labels');
  await choose('子流程单项输入字段', 'subject');
  await choose('发起人来源', '当前项人员（角色成员或人员集合）');
  await choose('成功发起人回填字段', 'actors');
  await choose('子流程结果字段', 'accepted');
  await choose('回填父流程 total', 'score');
  await choose('total 结果归约', '求和');
  await save.click();
  await expect(editor).toBeHidden();
  const saved = await submit(button('save'), 'PUT', 'definitions/' + parent.id + '/draft', 200);
  expect(saved.draft.nodes.find(item => item.nodeKey === 'children').config).toMatchObject(expected);
  await button('close-editor').click();
  await expect(button('save')).toBeHidden();
  await open();
  await expect(editor.getByTestId('subprocess-map-item').locator('input')).toBeChecked();
  await expect(editor.getByTestId('subprocess-multi-reducer-total')).toContainText('求和');
  await save.click();
  await expect(editor).toBeHidden();
  const published = await submit(button('publish'), 'POST', 'definitions/' + parent.id + '/publish', 200);
  const bound = JSON.parse(published.canonicalJson).nodes.find(item => item.nodeKey === 'children');
  expect(bound.config).toMatchObject(expected);
  expect(bound.config.boundSubprocess.definitionVersionId).toBe(version.id);

  await button('close-editor').click();
  await expect(button('save')).toBeHidden();
  await row.getByTestId('workflow-definition-versions').click();
  await button('start').click();
  await page.getByTestId('workflow-business-type').fill('browser.multi');
  await page.getByTestId('workflow-business-id').fill('pair');
  // 选择顺序刻意与选项声明顺序相反，避免按用户 ID 或表单选项顺序重新配对。
  for (const [key, values] of [['people', [second, first]], ['labels', ['blue', 'green']]]) {
    for (const value of values) await page.locator('[data-field-key="' + key + '"] input[value="' + value + '"]').check();
  }
  const root = await submit(page.getByTestId('workflow-start-submit'), 'POST', 'instances', 201);
  await writeFile(path.join(env.FULLNET_E2E_DESIGNER_DIRECTORY, 'multi-instance.txt'), root.id);
  await page.goto('/#/workflow/todos');
  const todos = page.locator('.workflow-todos__table .el-table__row');
  await expect.poll(async () => {
    await page.getByTestId('workflow-todo-filter-apply').click();
    return todos.count();
  }, { timeout: 40_000, intervals: [750] }).toBe(2);
  const seen = [];
  for (let remaining = 2; remaining > 0; remaining--) {
    await todos.first().getByTestId('workflow-todo-open').click();
    const subject = page.locator('[data-field-key="subject"] input');
    await expect(subject).toHaveAttribute('readonly', '');
    const label = await subject.inputValue();
    seen.push(label);
    await page.locator('[data-field-key="score"] input').fill(label === 'blue' ? '5' : '7');
    await page.getByTestId('workflow-todo-approve').click();
    await expect(todos).toHaveCount(remaining - 1);
    if (remaining === 2) expect((await api('GET', 'instances/' + root.id)).statusKey).toBe('active');
  }
  expect(seen.sort()).toEqual(['blue', 'green']);
  await expect.poll(async () => (await api('GET', 'instances/' + root.id)).statusKey, { timeout: 30_000 }).toBe('completed');
  await page.goto('/#/workflow/instances?resourceId=' + root.id);
  await expect(page.getByTestId('workflow-instance-summary')).toContainText(root.id);
  await expect(page.locator('.workflow-instances__status')).toHaveText('completed');
  expect(errors).toEqual([]);
  await writeFile(path.join(env.FULLNET_E2E_DESIGNER_DIRECTORY, 'result.json'), JSON.stringify([bound.nodeTypeKey]));
});

// 由 WorkflowDesignerBrowserTests 提供一次性数据库和真实服务。只预置草稿，保存、回读与发布均走页面。
test('设计器逐类配置、保存、重新打开并发布主机节点', { tag: '@host-nodes' }, async ({ page, request }) => {
  test.setTimeout(280_000);
  page.setDefaultTimeout(9_000);
  const env = process.env;
  const users = env.FULLNET_E2E_DESIGNER_USERS.split(',');
  const token = trackUiAccessToken(page);
  const errors = [], covered = new Set(), failures = [];
  page.on('pageerror', error => errors.push(error.message));
  await loginAsHostUser(page, env.FULLNET_E2E_DESIGNER_USERNAME, env.FULLNET_E2E_PASSWORD);
  async function post(resource, data) {
    const response = await request.post(env.FULLNET_E2E_API_URL + '/api/v1/workflow/' + resource, {
      headers: { Authorization: 'Bearer ' + token(), Origin: env.FULLNET_E2E_ADMIN_ORIGIN }, data
    });
    expect(response.ok(), resource + ' ' + (await response.text()).slice(0, 400)).toBeTruthy();
    return response.json();
  }
  const field = (fieldKey, fieldTypeKey = 'text', required = false) => ({ fieldKey, fieldTypeKey, required, constraints: {} });
  async function form(key, fields) {
    const asset = await post('forms', { formKey: 'browser.' + key, draft: {
      schemaVersion: 1, adapterVersion: 1, sections: [{ sectionKey: 'main', fields }]
    } });
    return (await post('forms/' + asset.id + '/publish', { expectedRevision: 1 })).id;
  }
  const table = (fieldKey, columnKey) => ({ ...field(fieldKey, 'subtable'), constraints: {
    maxRows: 4, columns: [{ columnKey, fieldTypeKey: 'text', required: true, constraints: { maxLength: 32 } }]
  } });
  const main = await form('main', [field('title'), field('answer'), field('amount', 'integer'), field('accepted', 'switch'), table('rows', 'label')]);
  const ballot = await form('ballot', [field('opinion', 'text', true)]);
  const childForm = await form('child', [field('subject'), field('answer'), table('details', 'subject')]);
  const node = (nodeKey, nodeTypeKey, next, config = {}) => ({
    nodeKey, nodeTypeKey, nodeSchemaVersion: 1, config: {
      ...(next ? { nextNodeKeys: [next] } : {}), ...config
    }
  });
  const start = (next, extra) => node('start', 'start', next, extra);
  const end = node('end', 'end');
  const assign = (...userIds) => ({ sources: [{ resolverKindKey: 'specified_users', userIds }] });
  const approve = (key, next) => node(key, 'human.approval', next, { assigneePolicy: assign(users[0]) });
  const copy = (key, next) => node(key, 'notify.cc', next, {
    listeners: [{ listenerKey: 'copied', eventKey: 'completed', actionKey: 'notify.initiator', actionVersion: 1 }], recipientPolicy: { sources: [{ resolverKindKey: 'initiator' }] } });
  const empty = (key, next) => node(key, 'control.empty', next);
  const condition = { fieldKey: 'amount', operator: 'greaterThan', value: 0 };
  const definitions = [];
  let ccInstance;
  async function draft(key, nodes, kind = 'automation') {
    const asset = await post('definitions', { definitionKey: 'browser.' + key, draft: { schemaVersion: 1, workflowKindKey: kind, nodes } });
    definitions.push({ key: asset.definitionKey, id: asset.id, nodes });
    return asset.id;
  }
  const child = await draft('child', [start('review'), node('review', 'human.approval', 'end', {
    assigneePolicy: { sources: [{ resolverKindKey: 'starter_selected_users', selectionPolicy: {
      selectionKey: 'childReviewer', modeKey: 'single', maximumUsers: 1, range: { kindKey: 'specified_users', userIds: [users[0]] }
    } }] }
  }), end], 'approval');
  definitions.pop();
  const childVersion = await post('definitions/' + child + '/publish', { expectedRevision: 1, formVersionId: childForm });
  await draft('review', [start('review', { startAccess: assign(users[0]) }), approve('review', 'command'),
    node('command', 'business.command', 'end', { businessCommandPolicy: { actionKey: 'data_approval.apply_serial_rule_enable', actionVersion: 1 } }), end], 'approval');
  await draft('groups', [start('teams'), node('teams', 'human.group_approval', 'end', {
    groupApprovalPolicy: { modeKey: 'all' }, groups: ['one', 'two'].map((groupKey, index) => ({
      groupKey, groupName: groupKey, approvalPolicy: { modeKey: 'all', approverUserIds: users.slice(index * 2, index * 2 + 2) }
    }))
  }), end], 'approval');
  await draft('vote', [start('vote'), node('vote', 'human.vote', 'end', {
    votePolicy: { ballotFormVersionId: ballot, participationPercentage: 66, approvalPercentage: 100, allowAbstain: true, resultFieldKey: 'accepted' },
    assigneePolicy: assign(...users.slice(0, 3))
  }), end], 'approval');
  await draft('fixed-return', [start('review'), approve('review', 'final-check'),
    node('final-check', 'human.task', 'end', { returnTargetNodeKey: 'review', taskPolicy: { completionModeKey: 'all' }, assigneePolicy: assign(users[0]) }), end], 'approval');
  await draft('cc-view', [start('visible'), copy('visible', 'end'), end]);
  await draft('work', [start('claim'), node('claim', 'human.claim', 'work', {
    nodeName: '接单成员', claimPolicy: { allowRelease: true }, assigneePolicy: assign(...users.slice(0, 2))
  }), node('work', 'human.task', 'copy', { nodeName: '资料核对', taskPolicy: { completionModeKey: 'all' }, assigneePolicy: assign(users[0]) }), copy('copy', 'end'), end]);
  await draft('fields', [start('change'), node('change', 'data.modify', 'delay', {
    mutationPolicy: { assignments: [{ fieldKey: 'title', value: 'browser' }] }, fieldPolicies: { title: 'editable' }
  }), node('delay', 'timer.delay', 'clear', { delayPolicy: { modeKey: 'relative', timeZoneKey: 'UTC', duration: 2, unitKey: 'minute' } }),
  node('clear', 'data.clear', 'end', { mutationPolicy: { fieldKeys: ['title'] }, fieldPolicies: { title: 'editable' } }), end]);
  await draft('child-call', [start('child'), node('child', 'process.subprocess', 'end', {
    subprocessPolicy: { definitionVersionId: childVersion.id, inputFields: { subject: 'title', details: 'rows' }, outputFields: { answer: 'answer', rows: 'details' },
      inputColumns: { details: { subject: 'label' } }, outputColumns: { rows: { label: 'subject' } } },
    resultCallbackFieldKey: 'accepted', fieldPolicies: { title: 'readOnly', answer: 'editable', accepted: 'editable', rows: 'editable' }
  }), end]);
  for (const kind of ['trigger', 'async_trigger']) {
    await draft(kind, [start('call'), node('call', 'integration.' + kind, 'end', {
      connectorPolicy: { connectorKey: 'browser.check', connectorVersion: 1, inputFields: { subject: 'title' }, outputFields: { answer: 'result' } },
      fieldPolicies: { title: 'readOnly', answer: 'editable' }
    }), end]);
  }
  await draft('route', [start('route'), node('route', 'control.route', 'skip', {
    routePolicy: { modeKey: 'rules', targets: [{ targetKey: 'forward', nodeKey: 'target', regionKey: 'forward', maximumIterations: 1, condition }] }
  }), empty('skip', 'target'), empty('target', 'end'), end]);
  await draft('new-route', [start('skip'), empty('skip', 'target'), empty('target', 'end'), end]);
  await draft('exclusive', [start('gate'), node('gate', 'gateway.exclusive', null, {
    nextNodeKeys: ['left', 'right'], branches: [{ branchKey: 'yes', nextNodeKey: 'left', condition: { operator: 'and', conditions: [condition, { fieldKey: 'amount', operator: 'lessThanOrEqual', value: 500 }] } }], defaultNextNodeKey: 'right'
  }), empty('left', 'end'), empty('right', 'end'), end]);
  await draft('priority', [start('ranked'), node('ranked', 'gateway.exclusive', null, {
    nextNodeKeys: ['first-review', 'second-review', 'fallback'],
    branches: [
      { branchKey: 'first', branchName: '先前优先', nextNodeKey: 'first-review', condition },
      { branchKey: 'second', branchName: '调整后优先', nextNodeKey: 'second-review', condition }
    ],
    defaultNextNodeKey: 'fallback'
  }),
  ...['first-review', 'second-review'].map(key => node(key, 'human.approval', 'end', {
    approvalPolicy: { modeKey: 'all', approverUserIds: users.slice(0, 2) }
  })), empty('fallback', 'end'), end]);
  await draft('copy-references', [start('copy-gate', {
    withdrawalPolicy: { modeKey: 'at_active_nodes', nodeKeys: ['copy-first'] }
  }), node('copy-gate', 'gateway.exclusive', null, {
    nextNodeKeys: ['copy-route', 'copy-default'],
    branches: [{ branchKey: 'original', nextNodeKey: 'copy-route', condition }], defaultNextNodeKey: 'copy-default'
  }), node('copy-route', 'control.route', 'copy-skip', {
    routePolicy: { modeKey: 'rules', targets: [{ targetKey: 'direct', nodeKey: 'copy-call', regionKey: 'copy-original',
      maximumIterations: 1, condition }] }
  }), empty('copy-skip', 'copy-call'), node('copy-call', 'integration.async_trigger', 'copy-first', {
    connectorPolicy: { connectorKey: 'browser.check', connectorVersion: 1,
      inputFields: { subject: 'title' }, outputFields: { answer: 'result' } },
    fieldPolicies: { title: 'readOnly', answer: 'editable' }
  }), { ...approve('copy-first', 'copy-second'), awaitActivityNodeKeys: ['copy-call'] },
  node('copy-second', 'human.approval', 'end', {
    assigneePolicy: { sources: [{ resolverKindKey: 'previous_node_actors', nodeKey: 'copy-first' }] }
  }), empty('copy-default', 'end'), end]);

  for (const kind of ['parallel', 'inclusive']) {
    const type = 'gateway.' + kind;
    const routes = kind === 'parallel' ? { branches: [{ branchKey: 'a', nextNodeKey: 'left' }, { branchKey: 'b', nextNodeKey: 'right' }] }
      : { branches: [{ branchKey: 'a', nextNodeKey: 'left', condition: { operator: 'and', conditions: [condition, { operator: 'in', initiatorScope: assign(users[0]) }] } }], defaultNextNodeKey: 'right' };
    await draft(kind, [start('fork'), node('fork', type, null, { gatewayRoleKey: 'fork', joinNodeKey: 'join', ...routes }),
      copy('left', 'join'), copy('right', 'join'), node('join', type, 'end', { gatewayRoleKey: 'join', forkNodeKey: 'fork' }), end]);
  }

  const confirm = {
    'human.approval': 'workflow-timeout-save', 'human.group_approval': 'workflow-timeout-save',
    'human.task': 'workflow-timeout-save', 'human.vote': 'workflow-timeout-save', 'human.claim': 'workflow-timeout-save',
    'notify.cc': 'workflow-cc-policy-save', 'timer.delay': 'delay-save', 'business.command': 'business-command-save',
    'data.modify': 'field-activity-save', 'data.clear': 'field-activity-save', 'process.subprocess': 'subprocess-save',
    'integration.trigger': 'connector-save', 'integration.async_trigger': 'connector-save', 'control.route': 'workflow-save-route'
  };
  const gatewayTitles = {
    'browser.exclusive': ['超过部门授权金额提交财务复核', '一般金额审核'],
    'browser.parallel': ['财务同步审核', '合规同步审核'],
    'browser.inclusive': ['需额外复核', '常规复核']
  };
  const branchCards = () => page.locator('.branch-wrap > .branch-box-wrap > .branch-box > .col-box > .condition-node');
  const branchTitle = branch => branch.locator('.title-wrapper .editable-title');
  async function renameBranch(branch, name) {
    await branchTitle(branch).click();
    const field = branch.locator('.title-wrapper input');
    await field.fill(name);
    await field.press('Tab');
    await expect(branchTitle(branch)).toHaveText(name);
  }
  function assertCopiedReferences(nodes) {
    const at = key => nodes.find(item => item.nodeKey === key);
    const config = at('copy-gate').config;
    expect(config.branches).toHaveLength(2);
    const [original, cloned] = config.branches;
    expect(original).toMatchObject({ branchKey: 'original', nextNodeKey: 'copy-route' });
    expect(cloned.branchKey).not.toBe(original.branchKey);
    expect(config.defaultNextNodeKey).toBe('copy-default');
    const route = at(cloned.nextNodeKey);
    const skip = at(route.config.nextNodeKeys[0]);
    const call = at(skip.config.nextNodeKeys[0]);
    const first = at(call.config.nextNodeKeys[0]);
    const second = at(first.config.nextNodeKeys[0]);
    expect(route.config.routePolicy.targets[0]).toMatchObject({
      targetKey: 'direct', regionKey: expect.not.stringMatching(/^copy-original$/), nodeKey: call.nodeKey
    });
    expect(call.nodeKey).not.toBe('copy-call');
    expect(first.awaitActivityNodeKeys).toEqual([call.nodeKey]);
    expect(second.config.assigneePolicy.sources).toEqual([{ resolverKindKey: 'previous_node_actors', nodeKey: first.nodeKey }]);
  }
  const button = id => page.getByTestId('workflow-definition-' + id);
  const card = key => page.locator('.node-wrap-box[data-node-key="' + key + '"] > .content');
  async function edit(asset, formId = main) {
    const row = page.locator('.el-table__row').filter({ hasText: asset.key }).filter({ has: page.getByText(asset.key, { exact: true }) });
    await row.getByTestId('workflow-definition-edit').click();
    await button('form-version').selectOption(formId);
    await expect(button('publish')).toBeEnabled();
    await expect(card('start')).toBeVisible();
  }
  async function submit(asset, method, endpoint, action) {
    const waiting = page.waitForResponse(response => response.request().method() === method &&
      response.url().endsWith('/definitions/' + asset.id + '/' + endpoint), { timeout: 7_000 });
    const [response] = await Promise.all([waiting, button(action).click()]);
    expect(response.status(), (await response.text()).slice(0, 500)).toBe(200);
    return response.json();
  }
  // 下拉浮层退出动画期间仍在 DOM 中，只操作当前行关联的列表。
  async function chooseListenerPhase(phase, copyNode = false) {
    await chooseOption(page.getByTestId('workflow-listener-phase').last(), phase, copyNode);
  }
  async function chooseOption(select, value, copyNode = false) {
    await select.click();
    const id = await select.getByRole('combobox').getAttribute('aria-controls');
    expect(id).toBeTruthy();
    const options = page.locator('#' + id);
    await expect(options).toBeVisible();
    if (copyNode) await expect(options.getByRole('option', { name: '活动驳回', exact: true })).toHaveCount(0);
    await options.getByRole('option', { name: value, exact: true }).click();
    await expect(options).toBeHidden();
  }
  async function add(label, type) {
    const nodes = page.locator('[data-node-type="' + type + '"]');
    const count = await nodes.count();
    await page.getByRole('button', { name: '添加流程节点' }).first().click();
    const menu = page.locator('.add-node-popover-body:visible');
    await expect(menu.locator('button')).toHaveCount(19);
    await menu.getByText(label, { exact: true }).click();
    await expect(nodes, label).toHaveCount(count + 1);
    await expect(menu).toBeHidden();
  }
  await page.goto('/#/workflow/definitions');
  await page.getByTestId('workflow-connector-directory').click();
  const directory = page.getByRole('dialog', { name: '连接器目录' });
  await expect(directory).toContainText('browser.check');
  await expect(directory).toContainText('已停止新绑定');
  await page.keyboard.press('Escape');
  await expect(directory).toBeHidden();
  // 逐项验证加号真正插入对应类型。未配置的节点只在本次画布中存在，关闭后再验收有效草稿。
  await test.step('逐个点击加号菜单并核对画布', async () => {
    await edit(definitions[0]);
    for (const [label, type] of [
      ['审批人', 1], ['分组审批', 21], ['办理任务', 18], ['抢单', 17], ['投票', 19], ['抄送人', 2],
      ['条件分支', 10], ['并行分支', 12], ['包容分支', 13], ['延时', 7], ['空节点', 22],
      ['修改字段', 15], ['清空字段', 16], ['连接器', 6], ['动态路由', 14], ['子流程', 9],
      ['业务操作', 23], ['跨租户协作', 20], ['异步连接器', 11]
    ]) await add(label, type);
    await button('close-editor').click();
    await expect(button('save')).toBeHidden();
  });
  for (const asset of definitions) {
    await test.step(asset.key, async () => {
      try {
        await edit(asset);
        for (const item of asset.nodes) {
          if (['browser.priority', 'browser.copy-references'].includes(asset.key)) continue;
          const control = item.config.startAccess ? 'workflow-cc-policy-save' : confirm[item.nodeTypeKey];
          if (!control) continue;
          const content = card(item.nodeKey);
          await content.press('Enter');
          const apply = page.getByTestId(control).filter({ visible: true });
          if (item.nodeTypeKey === 'process.subprocess') {
            await expect(page.getByTestId('subprocess-confirmation-required')).toBeVisible();
            await expect(apply).toBeDisabled();
          } else await expect(apply).toBeEnabled();
          if (asset.key === 'browser.work' && ['work', 'copy'].includes(item.nodeKey)) {
            const isTask = item.nodeKey === 'work';
            const kind = isTask ? page.getByTestId('workflow-assignee-source-kind')
              : page.getByTestId('workflow-cc-policy-editor').locator('fieldset .el-select').first();
            await kind.click();
            await page.getByRole('option', { name: '前序节点参与人', exact: true }).click();
            const source = isTask ? page.getByTestId('workflow-assignee-previous-node')
              : page.getByTestId('workflow-cc-policy-editor').locator('fieldset .el-select').nth(1);
            await source.click();
            const nodeKey = isTask ? 'claim' : 'work';
            await page.getByRole('option', { name: isTask ? '接单成员' : '资料核对', exact: true }).click();
            item.config[isTask ? 'assigneePolicy' : 'recipientPolicy'] = {
              sources: [{ resolverKindKey: 'previous_node_participants', nodeKey }]
            };
          }
          if (item.nodeTypeKey === 'process.subprocess') {
            const toggle = page.getByTestId('workflow-subprocess-auto-start');
            await expect(toggle).toHaveClass(/is-checked/);
            await toggle.click();
            await expect(toggle).not.toHaveClass(/is-checked/);
            await expect(page.getByTestId('subprocess-confirmation-required')).toBeHidden();
            await expect(apply).toBeEnabled();
            item.config.subprocessPolicy.manualStart = true;
            await page.getByTestId('subprocess-timeout-enabled').click();
            const duration = page.getByTestId('subprocess-timeout-minutes').locator('input');
            await duration.fill('2');
            await duration.press('Tab');
            await page.getByTestId('subprocess-timeout-unit').click();
            await page.getByRole('option', { name: '小时', exact: true }).click();
            item.config.childTimeoutPolicy = { dueAfterMinutes: 120, pauseModeKey: 'freeze', actionKey: 'continue' };
          }
          if (item.nodeKey === 'visible') {
            await page.getByTestId('workflow-cc-fields').locator('summary').click();
            await expect(page.getByTestId('workflow-cc-field-title')).toContainText('隐藏');
            const ccFields = page.getByTestId('workflow-cc-fields');
            await ccFields.getByTestId('field-scope-global').click();
            await ccFields.getByTestId('field-batch-reset').click();
            await ccFields.getByTestId('field-scope-node').click();
            await expect(page.getByTestId('workflow-cc-field-title')).toContainText('只读');
            await chooseOption(page.getByTestId('workflow-cc-field-answer'), '隐藏');
          }
          if (item.nodeKey === 'final-check') await expect(page.getByTestId('workflow-return-target')).toContainText('review');
          if (item.nodeTypeKey === 'human.approval') {
            await page.getByTestId('workflow-listener-add').click();
            await page.locator('.workflow-listener-row label .el-select').click();
            await page.getByRole('option', { name: '邮件', exact: true }).click();
            const route = page.getByTestId('workflow-listener-route');
            await expect(route).toContainText('workflow.activity.completed.email');
            await route.getByTestId('workflow-listener-check').click();
            await expect(route.getByRole('status')).toContainText('默认仅发送站内信');
            if (asset.key === 'browser.review') {
              for (const phase of ['创建任务', '指派执行人']) {
                await page.getByTestId('workflow-listener-add').click();
                await chooseListenerPhase(phase);
              }
            }
            await page.getByTestId('workflow-field-access').locator('summary').click();
            if (asset.key === 'browser.review') {
              await page.getByTestId('workflow-timeout-enabled').click();
              const reminder = page.getByTestId('workflow-reminder-route');
              await expect(reminder).toContainText('workflow.todo.reminder');
              await reminder.getByTestId('workflow-reminder-check').click();
              await expect(reminder.getByRole('status')).toContainText('默认仅发送站内信');
              await chooseOption(page.getByTestId('workflow-timeout-mode'), '仅提醒一次');
              await expect(page.getByTestId('workflow-timeout-interval')).toHaveCount(0);
              await chooseOption(page.getByTestId('workflow-timeout-mode'), '循环提醒');
              await chooseOption(page.getByTestId('workflow-timeout-due-unit'), '小时');
              await page.getByTestId('workflow-timeout-due').locator('input').fill('6');
              await chooseOption(page.getByTestId('workflow-timeout-interval-unit'), '天');
              const permissions = page.getByTestId('workflow-field-access');
              await permissions.getByTestId('field-scope-global').click();
              await chooseOption(page.getByTestId('workflow-field-access-answer'), '隐藏');
              await permissions.getByTestId('field-scope-node').click();
              await expect(page.getByTestId('workflow-field-access-answer')).toContainText('隐藏');
            }
            await page.getByTestId('workflow-field-access-title').click();
            await page.getByRole('option', { name: '只读', exact: true }).click();
          }
          await expect(apply).toBeVisible();
          await apply.press('Enter');
          await expect(apply).toHaveCount(0);
        }
        if (asset.key === 'browser.fields') await add('空节点', 22);
        if (asset.key === 'browser.new-route') {
          await add('动态路由', 14);
          await page.locator('.node-wrap-box[data-node-type="14"] > .content').press('Space');
          await page.getByRole('button', { name: '添加目标', exact: true }).click();
          const target = page.locator('.route-target');
          await target.getByLabel('目标机器键').fill('forward');
          await target.getByLabel('区域机器键').fill('forward');
          await target.locator('.el-select').first().click();
          await page.getByRole('option', { name: /· target$/ }).click();
          await page.getByTestId('workflow-save-route').click();
        }
        if (asset.key === 'browser.exclusive' || asset.key === 'browser.inclusive') {
          if (asset.key === 'browser.inclusive') {
            const card = page.locator('.condition-node-box .content').first();
            await expect(card).toContainText('发起人身份');
            await expect(card).toContainText('指定用户');
            await expect(card).not.toContainText(users[0]);
          }
          await page.locator('.condition-node-box .content').first().click();
          if (asset.key === 'browser.exclusive') {
            await expect(page.getByTestId('range-lower')).toHaveValue('0');
            await expect(page.getByTestId('range-upper')).toHaveValue('500');
          } else {
            await expect(page.getByTestId('workflow-cc-policy-editor')).toContainText('发起后变更组织关系');
            await expect(page.locator('.condition-editor').first()).toContainText('属于任一范围');
          }
          await page.getByTestId('workflow-gateway-save').click();
        }
        const titles = gatewayTitles[asset.key];
        if (titles) {
          for (const [index, title] of titles.entries()) await renameBranch(branchCards().nth(index), title);
          if (asset.key === 'browser.exclusive') {
            await branchCards().nth(0).getByRole('button', { name: '复制', exact: true }).click();
            await expect(branchCards()).toHaveCount(3);
            await expect(branchTitle(branchCards().nth(2))).toHaveText(titles[1]);
            await branchCards().nth(1).getByRole('button', { name: '删除分支', exact: true }).click();
            await expect(branchCards()).toHaveCount(2);
            await expect(branchTitle(branchCards().nth(0))).toHaveText(titles[0]);
            await expect(branchTitle(branchCards().nth(1))).toHaveText(titles[1]);
          }
        }
        const reordered = asset.key === 'browser.parallel' || asset.key === 'browser.priority';
        let savedTitles = titles;
        if (asset.key === 'browser.parallel') {
          await branchCards().nth(0).getByRole('button', { name: '后移分支', exact: true }).click();
          savedTitles = [...titles].reverse();
          await expect(branchTitle(branchCards().nth(0))).toHaveText(savedTitles[0]);
          await expect(branchCards().nth(0).locator('.priority-title')).toHaveText('分支 1');
        }
        if (asset.key === 'browser.priority') {
          await expect(branchCards().nth(2).locator('.priority-title')).toHaveText('默认');
          await expect(branchCards().nth(1).getByRole('button', { name: '后移分支', exact: true })).toHaveCount(0);
          await branchCards().nth(0).getByRole('button', { name: '后移分支', exact: true }).press('Enter');
          await expect(branchTitle(branchCards().nth(0))).toHaveText('调整后优先');
          await expect(branchCards().nth(0).locator('.priority-title')).toHaveText('优先级 1');
          await expect(branchCards().nth(2).getByRole('button', { name: '前移分支', exact: true })).toHaveCount(0);
        }
        if (asset.key === 'browser.copy-references') {
          const blocked = page.getByTestId('workflow-removal-blocked');
          const producer = page.locator('.node-wrap-box[data-node-key="copy-call"]');
          await producer.getByRole('button', { name: '删除节点', exact: true }).click();
          await expect(blocked).toContainText('copy-route');
          await expect(blocked).toContainText('copy-first');
          await expect(producer).toBeVisible();

          await branchCards().nth(0).getByRole('button', { name: '删除分支', exact: true }).click();
          await expect(blocked).toContainText('撤回策略');
          await expect(branchCards()).toHaveCount(2);

          await branchCards().nth(0).getByRole('button', { name: '复制', exact: true }).click();
          await expect(branchCards()).toHaveCount(3);
          await expect(blocked).toBeHidden();

          await page.locator('.node-wrap-box[data-node-key="copy-first"] + [data-testid="workflow-edit-dependencies"]').click();
          const selection = page.getByTestId('workflow-dependency-selection');
          await selection.locator('.el-select__caret').click();
          const combobox = selection.getByRole('combobox');
          await expect(combobox).toHaveAttribute('aria-expanded', 'true');
          const options = page.locator('#' + await combobox.getAttribute('aria-controls')).getByRole('option');
          await expect(options).toHaveCount(1);
          await expect(options).toContainText('(copy-call)');
          await selection.locator('.el-select__caret').click();
          await page.getByTestId('workflow-save-dependencies').click();
          await expect(selection).toBeHidden();
        }
        const saved = await submit(asset, 'PUT', 'draft', 'save');
        if (asset.key === 'browser.copy-references') assertCopiedReferences(saved.draft.nodes);
        if (savedTitles) {
          const gate = saved.draft.nodes.find(node => node.nodeKey === (asset.key === 'browser.exclusive' ? 'gate' : 'fork'));
          expect(gate.config.branches[0].branchName).toBe(savedTitles[0]);
          if (asset.key === 'browser.parallel') expect(gate.config.branches[1].branchName).toBe(savedTitles[1]);
          else expect(gate.config.defaultBranchName).toBe(savedTitles[1]);
        }
        for (const item of asset.nodes) {
          const persisted = saved.draft.nodes.find(row => row.nodeKey === item.nodeKey);
          expect(persisted?.nodeTypeKey, item.nodeKey).toBe(item.nodeTypeKey);
          for (const [key, value] of Object.entries(item.config)) {
            if (key === 'nextNodeKeys' && ['browser.fields', 'browser.new-route'].includes(asset.key) && item.nodeKey === 'start') continue;
            if (asset.key === 'browser.copy-references' && item.nodeKey === 'copy-gate'
              && ['nextNodeKeys', 'branches'].includes(key)) continue;
            const expected = reordered && key === 'branches' ? [...value].reverse()
              : asset.key === 'browser.priority' && item.nodeKey === 'ranked' && key === 'nextNodeKeys'
                ? ['second-review', 'first-review', 'fallback'] : value;
            if (typeof expected === 'object') expect(persisted.config[key], item.nodeKey + '.' + key).toMatchObject(expected);
            else expect(persisted.config[key], item.nodeKey + '.' + key).toEqual(expected);
          }
        }
        if (['browser.fields', 'browser.new-route'].includes(asset.key)) {
          const next = saved.draft.nodes.find(item => item.nodeKey === 'start').config.nextNodeKeys[0];
          const inserted = saved.draft.nodes.find(item => item.nodeKey === next);
          if (asset.key === 'browser.fields') expect(inserted).toMatchObject({ nodeTypeKey: 'control.empty', config: { nextNodeKeys: ['change'] } });
          else expect(inserted).toMatchObject({ nodeTypeKey: 'control.route', config: { nextNodeKeys: ['skip'],
            routePolicy: { modeKey: 'rules', targets: [{ targetKey: 'forward', regionKey: 'forward', nodeKey: 'target' }] } } });
        }
        if (asset.key === 'browser.review') {
          const review = saved.draft.nodes.find(item => item.nodeKey === 'review').config;
          expect(review.timeoutPolicy).toEqual({ dueAfterMinutes: 360, maxReminderCount: 3, reminderIntervalMinutes: 1440 });
          expect(review.fieldPolicies.title).toBe('readOnly');
          expect(review.fieldPolicies.answer).toBeUndefined();
          expect(saved.draft.nodes.find(row => row.nodeTypeKey === 'start').config.humanFieldDefaults).toEqual({ answer: 'hidden' });
          expect(review.listeners).toEqual([
            { listenerKey: 'listener1', eventKey: 'completed', actionKey: 'notify.initiator.email', actionVersion: 1 },
            { listenerKey: 'listener2', eventKey: 'created', actionKey: 'notify.initiator', actionVersion: 1 },
            { listenerKey: 'listener3', eventKey: 'assigned', actionKey: 'notify.initiator', actionVersion: 1 }
          ]);
        }
        await button('close-editor').click();
        await expect(button('save')).toBeHidden();
        await edit(asset);
        if (savedTitles) {
          for (const [index, title] of savedTitles.entries()) await expect(branchTitle(branchCards().nth(index))).toHaveText(title);
        }
        if (asset.key === 'browser.priority') {
          await expect(branchTitle(branchCards().nth(0))).toHaveText('调整后优先');
          await expect(branchCards().nth(2).locator('.priority-title')).toHaveText('默认');
        }
        const published = await submit(asset, 'POST', 'publish', 'publish');
        expect(published.formVersionId).toBe(main);
        if (asset.key === 'browser.review') {
          expect(JSON.parse(published.canonicalJson).nodes.find(row => row.nodeKey === 'review').config.timeoutPolicy)
            .toEqual({ dueAfterMinutes: 360, maxReminderCount: 3, reminderIntervalMinutes: 1440 });
        }
        if (asset.key === 'browser.copy-references') assertCopiedReferences(JSON.parse(published.canonicalJson).nodes);
        expect(published.definitionId).toBe(asset.id);
        if (asset.key === 'browser.child-call') {
          await post('instances', { definitionVersionId: published.id, businessType: 'browser.parent',
            businessId: 'manual-child', idempotencyKey: 'manual-child', initialValues: { title: '手动发起', rows: [{ label: '父流程明细' }] } });
        }
        if (asset.key === 'browser.cc-view') {
          expect(saved.draft.nodes.find(row => row.nodeTypeKey === 'start').config.ccFieldDefaults).toMatchObject({ title: 'readOnly', answer: 'readOnly' });
          expect(saved.draft.nodes.find(row => row.nodeKey === 'visible').config.fieldPolicies).toEqual({ answer: 'hidden' });
          expect(JSON.parse(published.canonicalJson).nodes.find(row => row.nodeKey === 'visible').config.fieldPolicies).toMatchObject({ title: 'readOnly', answer: 'hidden' });
          ccInstance = (await post('instances', { definitionVersionId: published.id, businessType: 'browser.cc',
            businessId: 'cc-details', idempotencyKey: 'cc-details', initialValues: { title: '可见申请内容', answer: '不可见备注' } })).id;
        }
        if (asset.key === 'browser.priority') {
          const startPriorityWorkflow = (amount, businessId) => post('instances', {
            definitionVersionId: published.id, businessType: 'browser.priority', businessId,
            initialValues: { amount }, idempotencyKey: businessId
          });
          const started = await startPriorityWorkflow(1, 'both-match');
          const instanceDetail = await request.get(env.FULLNET_E2E_API_URL + '/api/v1/workflow/instances/' + started.id, {
            headers: { Authorization: 'Bearer ' + token() }
          });
          expect(instanceDetail.ok()).toBe(true);
          expect((await instanceDetail.json()).activeNodeKey).toBe('second-review');
          expect((await startPriorityWorkflow(0, 'neither-matches')).statusKey).toBe('completed');
        }
        for (const item of saved.draft.nodes) covered.add(item.nodeTypeKey);
        await expect(button('publish')).toBeEnabled();
        await button('close-editor').click();
        await expect(button('save')).toBeHidden();
      } catch (error) {
        const alert = (await page.locator('[role=alert]:visible, .el-message:visible').allTextContents()).join(' ');
        const summary = asset.key + ' ' + error.message.slice(0, 500) + ' ' + alert;
        failures.push(summary);
        console.error(summary);
        await page.reload();
      }
    });
  }
  expect(failures).toEqual([]);
  await test.step('待发起子流程由指定发起人选人后确认', async () => {
    await page.getByTestId('workflow-pending-starts').click();
    await page.getByTestId('workflow-pending-choose').click();
    const confirmStart = page.getByTestId('workflow-pending-confirm');
    await expect(confirmStart).toBeDisabled();
    await page.getByTestId('workflow-starter-candidate-' + users[0]).click();
    await confirmStart.click();
    await expect(page.getByTestId('workflow-pending-success')).toBeVisible();
    await expect(page.getByTestId('workflow-pending-choose')).toHaveCount(0);
    await page.keyboard.press('Escape');
  });
  expect(ccInstance).toBeTruthy();
  await page.goto('/#/workflow/cc?instanceId=' + ccInstance);
  await page.getByTestId('workflow-cc-detail').click();
  const values = page.getByTestId('workflow-cc-values');
  await expect(values).toContainText('可见申请内容');
  await expect(values).not.toContainText('不可见备注');
  await expect(values.locator('dt')).toHaveText(['title', 'amount', 'accepted', 'rows']);
  await expect(page.getByTestId('workflow-cc-mark-read')).toBeEnabled();
  await test.step('同步连接器返回人员可用于审批与抄送', async () => {
    const directoryForm = await form('directory', [field('title', 'text', true),
      { ...field('reviewer', 'select'), constraints: { options: [users[1]] } }]);
    const directory = (key, next) => node(key, 'integration.trigger', next, {
      connectorPolicy: { connectorKey: 'browser.directory', connectorVersion: 1,
        inputFields: { subject: 'title' }, outputFields: { reviewer: 'recipient' } },
      fieldPolicies: { title: 'readOnly', reviewer: 'editable' }
    });
    await draft('directory', [start('find'), directory('find', 'review'), approve('review', 'find-copy'),
      directory('find-copy', 'copy'), copy('copy', 'end'), end]);
    const asset = definitions.at(-1);
    await page.goto('/#/workflow/definitions');
    await edit(asset, directoryForm);
    for (const key of ['review', 'copy']) {
      await card(key).press('Enter');
      const ccSelects = page.getByTestId('workflow-cc-policy-editor').locator('fieldset .el-select');
      await (key === 'review' ? page.getByTestId('workflow-assignee-source-kind') : ccSelects.first()).click();
      await page.getByRole('option', { name: '远程加载人员', exact: true }).click();
      await (key === 'review' ? page.getByTestId('workflow-assignee-field') : ccSelects.nth(1)).click();
      await page.getByRole('option', { name: 'reviewer', exact: true }).click();
      await page.getByTestId(key === 'review' ? 'workflow-timeout-save' : 'workflow-cc-policy-save').filter({ visible: true }).click();
    }
    const saved = await submit(asset, 'PUT', 'draft', 'save');
    const sources = [{ resolverKindKey: 'connector_users', fieldKey: 'reviewer' }];
    expect(saved.draft.nodes.find(item => item.nodeKey === 'review').config.assigneePolicy.sources).toEqual(sources);
    expect(saved.draft.nodes.find(item => item.nodeKey === 'copy').config.recipientPolicy.sources).toEqual(sources);
    await button('close-editor').click();
    await edit(asset, directoryForm);
    await expect(card('review')).toContainText('远程加载人员');
    expect((await submit(asset, 'POST', 'publish', 'publish')).formVersionId).toBe(directoryForm);
    await button('close-editor').click();
  });
  await test.step('审批属性插入同步调用，保留下游，重新编辑固定值并发布', async () => {
    const approvalForm = await form('approval-options', [field('title'), field('answer'),
      { ...field('decision', 'radio'), constraints: { options: ['allow', 'deny'] } }]);
    await draft('follow-up', [start('review'), approve('review', 'copy'), copy('copy', 'end'), end]);
    const asset = definitions.at(-1);
    // 上一场景已在定义页，重新加载才能看到刚通过 API 创建的定义。
    await page.reload();
    await edit(asset, approvalForm);
    await card('review').press('Enter');
    for (const [control, value] of [['callback-field', 'decision'], ['accepted', 'allow'], ['rejected', 'deny']]) {
      await chooseOption(page.getByTestId('workflow-result-' + control), value);
    }
    const names = page.getByTestId('workflow-action-names');
    await names.locator('summary').click();
    await names.getByTestId('workflow-action-name-approve').fill('核准入库');
    await page.getByTestId('workflow-next-configure').click();
    const dialog = page.getByRole('dialog', { name: '后续调用', exact: true });
    await dialog.locator('.el-select').first().click();
    await page.getByRole('option', { name: 'browser.wire@1', exact: true }).click();
    await dialog.getByTestId('connector-fixed-header.X-Workflow-Label').click();
    await dialog.getByTestId('connector-literal-header.X-Workflow-Label').fill('approved');
    await dialog.getByTestId('connector-timeout').locator('input').fill('5');
    await dialog.locator('.el-select').nth(1).click();
    await page.getByRole('option', { name: 'answer', exact: true }).click();
    await dialog.getByTestId('connector-code-path').click();
    await page.getByRole('option', { name: 'meta.code', exact: true }).click();
    await dialog.getByTestId('connector-codes').fill('0, 200');
    await dialog.getByTestId('connector-ignored-codes').fill('409');
    await dialog.getByTestId('connector-terminate-codes').fill('451');
    await dialog.getByTestId('connector-save').click();
    await expect(dialog).toBeHidden();
    await page.getByTestId('workflow-listener-sync-add').click();
    const sync = page.getByRole('dialog', { name: '正常离开时同步调用', exact: true });
    await chooseOption(sync.locator('.el-select').first(), 'browser.wire@1');
    await sync.getByTestId('connector-fixed-header.X-Workflow-Label').click();
    await sync.getByTestId('connector-literal-header.X-Workflow-Label').fill('listener');
    await chooseOption(sync.locator('.el-select').nth(1), 'answer');
    await chooseOption(sync.getByTestId('connector-code-path'), 'meta.code');
    await sync.getByTestId('connector-codes').fill('200');
    await chooseOption(sync.getByTestId('connector-default-action'), '跳转到指定节点');
    await chooseOption(sync.getByTestId('connector-default-target'), 'end · end');
    await sync.getByTestId('connector-rejected-codes').fill('403');
    await sync.getByTestId('connector-route-add').click();
    await sync.getByTestId('connector-route-code').fill('409');
    await sync.getByTestId('connector-route-target').click();
    await page.getByRole('option').filter({ hasText: /· copy$/ }).click();
    await sync.getByTestId('connector-save').click();
    await expect(sync).toBeHidden();
    await page.getByTestId('workflow-timeout-save').filter({ visible: true }).click();
    const saved = await submit(asset, 'PUT', 'draft', 'save');
    expect(saved.draft.nodes.find(item => item.nodeKey === 'review').config).toMatchObject({
      actionLabels: { approve: '核准入库' }, resultCallbackFieldKey: 'decision', resultCallbackOptions: { accepted: 'allow', rejected: 'deny' }
    });
    expect(saved.draft.nodes.find(item => item.nodeKey === 'review').config.listeners).toMatchObject([
      { actionKey: 'connector.sync', eventKey: 'continued', connector: { connectorPolicy: {
        defaultCodeAction: { action: 'route', nextNodeKey: 'end' }, rejectedCodes: [403],
        routeCodes: [{ code: 409, nextNodeKey: 'copy' }], outputFields: { answer: 'data.result' }
      } } }
    ]);
    const link = saved.draft.nodes.find(item => item.nodeTypeKey === 'integration.trigger');
    expect(saved.draft.nodes.find(item => item.nodeKey === 'review').config.nextNodeKeys).toEqual([link.nodeKey]);
    expect(link.config).toMatchObject({ nextNodeKeys: ['copy'], connectorPolicy: {
      connectorKey: 'browser.wire', inputConstants: { 'header.X-Workflow-Label': 'approved' }, outputFields: { answer: 'data.result' },
      timeoutSeconds: 5, codePath: 'meta.code', acceptedCodes: [0, 200], ignoredCodes: [409], terminateCodes: [451]
    } });
    await button('close-editor').click();
    await edit(asset, approvalForm);
    await expect(card(link.nodeKey)).toContainText('browser.wire');
    await card('review').press('Enter');
    await expect(names.getByTestId('workflow-action-name-approve')).toHaveValue('核准入库');
    await page.getByTestId('workflow-listener-sync-edit').click();
    await expect(sync.getByTestId('connector-default-target')).toContainText('end');
    await expect(sync.getByTestId('connector-rejected-codes')).toHaveValue('403');
    await expect(sync.getByTestId('connector-route-code')).toHaveValue('409');
    await expect(sync.getByTestId('connector-route-target')).toContainText('copy');
    await sync.getByTestId('connector-save').click();
    await expect(sync).toBeHidden();
    await expect(page.getByTestId('workflow-result-accepted')).toContainText('allow');
    await expect(page.getByTestId('workflow-result-rejected')).toContainText('deny');
    await page.getByTestId('workflow-next-configure').click();
    const editor = page.getByRole('dialog', { name: '后续调用', exact: true });
    await expect(editor.getByTestId('connector-ignored-codes')).toHaveValue('409');
    await expect(editor.getByTestId('connector-terminate-codes')).toHaveValue('451');
    await expect(editor.getByTestId('connector-literal-header.X-Workflow-Label')).toHaveValue('approved');
    await editor.getByTestId('connector-literal-header.X-Workflow-Label').fill('accepted');
    await editor.getByTestId('connector-save').click();
    await expect(editor).toBeHidden();
    await page.getByTestId('workflow-timeout-save').filter({ visible: true }).click();
    const changed = await submit(asset, 'PUT', 'draft', 'save');
    expect(changed.draft.nodes.filter(item => item.nodeTypeKey === 'integration.trigger')).toHaveLength(1);
    expect(changed.draft.nodes.find(item => item.nodeKey === link.nodeKey).config.connectorPolicy).toMatchObject({
      inputConstants: { 'header.X-Workflow-Label': 'accepted' }, acceptedCodes: [0, 200], ignoredCodes: [409], terminateCodes: [451], timeoutSeconds: 5
    });
    expect((await submit(asset, 'POST', 'publish', 'publish')).formVersionId).toBe(approvalForm);
    await expect(button('publish')).toBeEnabled();
    await button('close-editor').click();
  });
  await test.step('远程判断在网关前插入调用，重开复用同一布尔结果', async () => {
    await draft('remote-decision', [start('gate'), node('gate', 'gateway.exclusive', null, {
      nextNodeKeys: ['left', 'right'], branches: [{ branchKey: 'yes', nextNodeKey: 'left', condition }], defaultNextNodeKey: 'right'
    }), empty('left', 'end'), empty('right', 'end'), end]);
    const asset = definitions.at(-1);
    await page.reload();
    await edit(asset);
    const branch = page.locator('.condition-node-box .content').first();
    await branch.click();
    await page.getByTestId('insert-decision').click();
    const dialog = page.getByRole('dialog', { name: '远程条件', exact: true });
    await dialog.locator('.el-select').first().click();
    await page.getByRole('option', { name: 'browser.decide@1', exact: true }).click();
    await dialog.locator('.el-select').nth(1).click();
    await page.getByRole('option', { name: 'title', exact: true }).click();
    await dialog.locator('.el-select').nth(2).click();
    await page.getByRole('option', { name: 'accepted', exact: true }).click();
    await dialog.getByTestId('connector-save').click();
    await expect(dialog).toBeHidden();
    const saved = await submit(asset, 'PUT', 'draft', 'save');
    const remote = saved.draft.nodes.find(item => item.nodeTypeKey === 'integration.trigger');
    expect(remote.config).toMatchObject({ nextNodeKeys: ['gate'], connectorPolicy: { outputFields: { accepted: 'data.allowed' } } });
    expect(saved.draft.nodes.find(item => item.nodeKey === 'gate').config.branches[0].condition)
      .toMatchObject({ fieldKey: 'accepted', operator: 'equals', value: true });
    await button('close-editor').click();
    await edit(asset);
    await branch.click();
    await page.getByTestId('reuse-result-accepted').click();
    const reused = await submit(asset, 'PUT', 'draft', 'save');
    expect(reused.draft.nodes.filter(item => item.nodeTypeKey === 'integration.trigger').map(item => item.nodeKey)).toEqual([remote.nodeKey]);
    expect((await submit(asset, 'POST', 'publish', 'publish')).formVersionId).toBe(main);
    await button('close-editor').click();
  });
  await loginAsHostUser(page, 'admin', env.FULLNET_E2E_PASSWORD);
  await test.step('消息中心按逾期催办场景生成参数并发布站内信模板', async () => {
    await page.goto('/#/notifications/templates');
    const template = key => page.getByTestId('notification-templates-' + key);
    await chooseOption(template('workflow'), '逾期催办 · workflow.todo.reminder');
    await expect(template('key')).toHaveValue('workflow.todo.reminder');
    await expect(template('parameter-add')).toHaveCount(0);
    await template('subject').fill('逾期催办');
    await template('body').fill('业务 {businessId} 的待办 {todoId} 第 {reminderSequence} 次催办');
    const created = page.waitForResponse(res => res.request().method() === 'POST' &&
      new URL(res.url()).pathname === '/api/v1/notifications/templates');
    await template('create').click();
    const response = await created;
    expect(response.status()).toBe(201);
    const saved = await response.json();
    expect(saved.templateKey).toBe('workflow.todo.reminder');
    expect(saved.channelKey).toBe('inbox');
    expect(JSON.parse(saved.draftParameterSchemaJson).parameters).toEqual(expect.arrayContaining([
      expect.objectContaining({ name: 'businessId', maxLength: 256 }),
      expect.objectContaining({ name: 'todoId', maxLength: 36 }),
      expect.objectContaining({ name: 'reminderSequence', typeKey: 'integer', required: true })
    ]));
    const published = page.waitForResponse(res => res.request().method() === 'POST' &&
      new URL(res.url()).pathname === '/api/v1/notifications/templates/' + saved.id + '/publish');
    await template('publish').click();
    expect((await published).status()).toBe(200);
    const row = page.locator('.notification-templates-table .el-table__row').filter({ hasText: saved.templateKey });
    await expect(row.getByTestId('notification-templates-state')).toContainText('已发布 v1');
  });
  await test.step('租户职级按显式顺序保存、重开并发布', async () => {
    await enterDevelopmentTenant(page, 'Acme Corporation');
    async function level(code, name, displayOrder) {
      const response = await request.post(env.FULLNET_E2E_API_URL + '/api/v1/organization/position-levels', {
        headers: { Authorization: 'Bearer ' + token(), Origin: env.FULLNET_E2E_ADMIN_ORIGIN },
        data: { code, name, displayOrder }
      });
      expect(response.status(), (await response.text()).slice(0, 200)).toBe(201);
      return (await response.json()).id;
    }
    const junior = await level('gate-junior', '初级', 90);
    const senior = await level('gate-senior', '高级', 1);
    const levelForm = await form('levels', [field('amount', 'integer')]);
    await draft('levels', [start('gate'), node('gate', 'gateway.exclusive', null, {
      nextNodeKeys: ['left', 'right'], branches: [{ branchKey: 'yes', nextNodeKey: 'left', condition }], defaultNextNodeKey: 'right'
    }), empty('left', 'end'), empty('right', 'end'), end]);
    const asset = definitions.at(-1);
    await page.goto('/#/workflow/definitions');
    await edit(asset, levelForm);
    await page.locator('.condition-node-box .content').first().click();
    await page.locator('.workflow-gateway-form .el-switch').click();
    const editor = page.locator('.workflow-gateway-form .condition-editor');
    await editor.locator('.el-select').first().click();
    await page.getByRole('option', { name: '发起人主岗位职级', exact: true }).click();
    const levels = editor.locator('.level-editor');
    for (const name of ['高级 (gate-senior)', '初级 (gate-junior)']) {
      await levels.locator('.el-select').nth(1).click();
      await page.getByRole('option', { name, exact: true }).click();
    }
    await levels.getByRole('button', { name: '调低' }).last().click();
    await expect(levels.locator('li').first()).toContainText('初级');
    await levels.locator('.el-select').first().click();
    await page.getByRole('option', { name: '小于', exact: true }).click();
    await page.getByTestId('workflow-gateway-save').click();
    const saved = await submit(asset, 'PUT', 'draft', 'save');
    expect(saved.draft.nodes.find(item => item.nodeKey === 'gate').config.branches[0].condition).toEqual({
      operator: 'lessThan', initiatorLevel: { levelIds: [junior, senior], boundaryId: senior }
    });
    await button('close-editor').click();
    await edit(asset, levelForm);
    await expect(page.locator('.condition-node-box .content').first()).toContainText('发起人主岗位职级');
    expect((await submit(asset, 'POST', 'publish', 'publish')).formVersionId).toBe(levelForm);
    await button('close-editor').click();

    await draft('titles', [start('gate'), node('gate', 'gateway.exclusive', null, {
      nextNodeKeys: ['left', 'right'], branches: [{ branchKey: 'yes', nextNodeKey: 'left', condition }], defaultNextNodeKey: 'right'
    }), empty('left', 'end'), empty('right', 'end'), end]);
    const titleAsset = definitions.at(-1);
    await page.reload();
    await edit(titleAsset, levelForm);
    await page.locator('.condition-node-box .content').first().click();
    await page.locator('.workflow-gateway-form .el-switch').click();
    await editor.locator('.el-select').first().click();
    await page.getByRole('option', { name: '发起人职称', exact: true }).click();
    const titleEditor = page.getByTestId('workflow-title-condition');
    for (const name of ['工程师', '助理工程师', '高级工程师']) {
      await titleEditor.locator('.add-title input').fill(name);
      await titleEditor.getByRole('button', { name: '添加职称' }).click();
    }
    await titleEditor.getByRole('button', { name: '调低' }).nth(1).click();
    await titleEditor.locator('.el-select').first().click();
    await page.getByRole('option', { name: '大于或等于', exact: true }).click();
    await page.getByTestId('workflow-gateway-save').click();
    const titleDraft = await submit(titleAsset, 'PUT', 'draft', 'save');
    expect(titleDraft.draft.nodes.find(item => item.nodeKey === 'gate').config.branches[0].condition).toEqual({
      operator: 'greaterThanOrEqual', initiatorTitle: { titles: ['助理工程师', '工程师', '高级工程师'], boundary: '工程师' }
    });
    await button('close-editor').click();
    await edit(titleAsset, levelForm);
    await expect(page.locator('.condition-node-box .content').first()).toContainText('发起人职称');
    expect((await submit(titleAsset, 'POST', 'publish', 'publish')).formVersionId).toBe(levelForm);
    await button('close-editor').click();
  });

  await test.step('组织任职编辑职称并重新读取', async () => {
    const headers = { Authorization: 'Bearer ' + token(), Origin: env.FULLNET_E2E_ADMIN_ORIGIN };
    const me = await request.get(env.FULLNET_E2E_API_URL + '/api/v1/me', { headers });
    expect(me.ok()).toBeTruthy();
    const position = await request.post(env.FULLNET_E2E_API_URL + '/api/v1/organization/positions', {
      headers, data: { code: 'title-membership', name: '流程测试岗位', displayOrder: 1 }
    });
    expect(position.ok()).toBeTruthy();
    const assignment = await request.post(env.FULLNET_E2E_API_URL + '/api/v1/organization/user-positions', {
      headers, data: { userId: (await me.json()).id, positionId: (await position.json()).id, isPrimary: true }
    });
    expect(assignment.ok()).toBeTruthy();
    await page.goto('/#/organization/user-positions');
    const row = page.locator('.org-user-positions-view tr').filter({ hasText: '流程测试岗位' });
    await row.getByTestId('org-user-positions-action-edit-title').click();
    await page.getByTestId('org-user-position-title').fill('高级工程师');
    await page.getByTestId('org-user-position-tags').fill('审查组，QA');
    await page.getByTestId('org-user-positions-editor-submit').click();
    await expect(row).toContainText('高级工程师');
    await page.reload();
    await expect(row).toContainText('高级工程师');
    await expect(row).toContainText('审查组');
    await expect(row).toContainText('QA');
  });

  await test.step('审批和抄送选择租户任职标签，保存后重开并发布', async () => {
    const tagForm = await form('tag-form', [field('title')]);
    await draft('personnel-tags', [start('review'), node('review', 'human.approval', 'copy',
      { assigneePolicy: { sources: [{ resolverKindKey: 'initiator' }] } }), copy('copy', 'end'), end]);
    const asset = definitions.at(-1);
    await page.goto('/#/workflow/definitions');
    await edit(asset, tagForm);
    for (const key of ['review', 'copy']) {
      await card(key).press('Enter');
      const kind = key === 'review' ? page.getByTestId('workflow-assignee-source-kind')
        : page.getByTestId('workflow-cc-policy-editor').locator('fieldset .el-select').first();
      await kind.click();
      await page.getByRole('option', { name: '指定标签', exact: true }).click();
      await page.getByTestId(key === 'review' ? 'workflow-assignee-tag' : 'workflow-cc-tag').fill('审查组');
      await page.getByTestId(key === 'review' ? 'workflow-timeout-save' : 'workflow-cc-policy-save').filter({ visible: true }).click();
    }
    const saved = await submit(asset, 'PUT', 'draft', 'save');
    const sources = [{ resolverKindKey: 'tag_members', tagName: '审查组' }];
    expect(saved.draft.nodes.find(item => item.nodeKey === 'review').config.assigneePolicy.sources).toEqual(sources);
    expect(saved.draft.nodes.find(item => item.nodeKey === 'copy').config.recipientPolicy.sources).toEqual(sources);
    await button('close-editor').click();
    await edit(asset, tagForm);
    await expect(card('review')).toContainText('审查组');
    await card('copy').press('Enter');
    await page.getByTestId('workflow-listener-add').click();
    await chooseListenerPhase('指派执行人', true);
    const toggle = page.getByTestId('workflow-listener-enabled').last();
    await expect(toggle.locator('input')).toBeChecked();
    await toggle.click();
    await expect(toggle.locator('input')).not.toBeChecked();
    await page.getByTestId('workflow-cc-policy-save').filter({ visible: true }).click();
    const changed = await submit(asset, 'PUT', 'draft', 'save');
    expect(changed.draft.nodes.find(item => item.nodeKey === 'copy').config.listeners.at(-1)).toMatchObject({ eventKey: 'assigned', enabled: false });
    await button('close-editor').click();
    await edit(asset, tagForm);
    await card('copy').press('Enter');
    await expect(toggle.locator('input')).not.toBeChecked();
    await toggle.click();
    await page.getByTestId('workflow-cc-policy-save').filter({ visible: true }).click();
    const resumed = await submit(asset, 'PUT', 'draft', 'save');
    expect(resumed.draft.nodes.find(item => item.nodeKey === 'copy').config.listeners.at(-1)).toMatchObject({ eventKey: 'assigned', enabled: true });
    expect((await submit(asset, 'POST', 'publish', 'publish')).formVersionId).toBe(tagForm);
    await button('close-editor').click();
  });
  expect(errors).toEqual([]);
  await writeFile(path.join(env.FULLNET_E2E_DESIGNER_DIRECTORY, 'result.json'), JSON.stringify([...covered]));
});
