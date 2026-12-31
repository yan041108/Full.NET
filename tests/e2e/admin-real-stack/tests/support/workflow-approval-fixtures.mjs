import { expect } from '@playwright/test';
import { adminOrigin, clickMainNavLink } from './real-stack-auth.mjs';

const apiBaseUrl = process.env.FULLNET_E2E_API_URL ?? 'http://localhost:5149';

export const workflowReadOnlyTodoPermissions = [
  'identity.navigation.read',
  'platform.dashboard.read',
  'workflow.forms.read',
  'workflow.forms.create',
  'workflow.forms.publish',
  'workflow.definitions.read',
  'workflow.definitions.create',
  'workflow.definitions.publish',
  'workflow.instances.read',
  'workflow.instances.start',
  'workflow.todos.read'
];

export const tenantWorkflowReadOnlyTodoPermissions = [
  ...workflowReadOnlyTodoPermissions,
  'tenancy.tenants.read',
  'tenancy.tenants.switch'
];

export async function startFromDefinitionsPage(page, assets, reason) {
  await clickMainNavLink(page, /工作流定义/, '工作流');
  const view = page.locator('.workflow-definitions');
  const row = view.getByRole('row').filter({ hasText: assets.definitionKey });
  await expect(row).toBeVisible({ timeout: 15_000 });
  await row.getByTestId('workflow-definition-versions').click();
  await view.getByTestId('workflow-definition-start').click();
  await view.getByTestId('workflow-business-type').fill('admin.approval');
  await view.getByTestId('workflow-business-id').fill(crypto.randomUUID());
  const reasonField = view.locator('.workflow-form__field').filter({ hasText: 'reason' });
  await reasonField.locator('input').fill(reason);
  const startedResponse = page.waitForResponse(response =>
    response.url().endsWith('/api/v1/workflow/instances')
    && response.request().method() === 'POST'
  );
  await view.getByTestId('workflow-start-submit').click();
  const response = await startedResponse;
  expect(response.status(), await response.text()).toBe(201);
  return response.json();
}

function todoRowMarker(instance) {
  if (typeof instance === 'string') {
    return instance;
  }

  return instance.businessId ?? instance.id;
}

export async function filterWorkflowTodosByDefinition(page, definitionKey) {
  await page.getByTestId('workflow-todo-definition-filter').fill(definitionKey);
  await page.getByTestId('workflow-todo-filter-apply').click();
}

export async function openTodoAndAct(page, instance, decision, action, options) {
  await openTodo(page, instance, options);
  const reasonField = page.locator('.workflow-form__field').filter({ hasText: 'reason' });
  await expect(reasonField.locator('input')).toHaveAttribute('readonly', '');
  await expect(page.locator('.workflow-form__field').filter({ hasText: 'secret' }))
    .toHaveCount(0);
  await fillDecision(page, decision);
  const actionButton = page.getByTestId(`workflow-todo-${action}`);
  await expect(actionButton).toBeEnabled({ timeout: 15_000 });
  await actionButton.click();
  await expect(page.getByRole('row').filter({ hasText: todoRowMarker(instance) })).toHaveCount(0);
}

export async function openTodo(page, instance, options) {
  const definitionKey = options?.definitionKey;
  if (definitionKey) {
    await filterWorkflowTodosByDefinition(page, definitionKey);
  }
  const row = page.getByRole('row').filter({ hasText: todoRowMarker(instance) });
  await expect(row).toBeVisible({ timeout: 15_000 });
  await row.getByTestId('workflow-todo-open').click();
  await expect(page.getByTestId('workflow-form-renderer')).toBeVisible();
}

export async function fillDecision(page, value) {
  const input = page.locator('[data-field-key="decision"] input');
  await expect(input).toBeVisible({ timeout: 15_000 });
  await input.fill(value);
}

export async function publishApprovalAssets(request, clientKind, accessToken, options = {}) {
  const stamp = `${Date.now().toString(36)}-${crypto.randomUUID()}`;
  const form = await post(request, clientKind, accessToken, '/api/v1/workflow/forms', {
    formKey: `admin.approval.${stamp}`,
    draft: {
      schemaVersion: 1,
      adapterVersion: 1,
      sections: [{
        sectionKey: 'main',
        fields: [
          { fieldKey: 'reason', fieldTypeKey: 'text', required: options.reasonRequired !== false, constraints: {} },
          { fieldKey: 'secret', fieldTypeKey: 'text', required: false, constraints: {} },
          { fieldKey: 'decision', fieldTypeKey: 'text', required: false, constraints: {} }
        ]
      }]
    }
  }, 201);
  const formVersion = await post(
    request,
    clientKind,
    accessToken,
    `/api/v1/workflow/forms/${form.id}/publish`,
    { expectedRevision: form.draftRevision }
  );
  const definitionKey = `admin.approval.${stamp}`;
  const definition = await post(
    request,
    clientKind,
    accessToken,
    '/api/v1/workflow/definitions',
    {
      definitionKey,
      draft: {
        schemaVersion: 1,
        nodes: [
          {
            nodeKey: 'start',
            nodeTypeKey: 'start',
            nodeSchemaVersion: 1,
            config: { nextNodeKeys: ['approve'] }
          },
          {
            nodeKey: 'approve',
            nodeTypeKey: 'human.approval',
            nodeSchemaVersion: 1,
            config: {
              nextNodeKeys: ['end'],
              fieldPolicies: { reason: 'readOnly', secret: 'hidden', decision: 'required' }
            }
          },
          {
            nodeKey: 'end',
            nodeTypeKey: 'end',
            nodeSchemaVersion: 1,
            config: { nextNodeKeys: [] }
          }
        ]
      }
    },
    201
  );
  const version = await post(
    request,
    clientKind,
    accessToken,
    `/api/v1/workflow/definitions/${definition.id}/publish`,
    { expectedRevision: definition.draftRevision, formVersionId: formVersion.id }
  );
  return { definitionKey, versionId: version.id };
}

/** 真实栈默认不绑定审批流程；为流水号更新场景准备可从空初始表单启动的版本。 */
export async function ensureSerialRuleUpdateApprovalScenario(request, clientKind, accessToken) {
  const scenarioKey = 'serial_numbers.host_rule.update';
  const listResponse = await request.get(`${apiBaseUrl}/api/v1/data-approvals/scenarios`, {
    headers: apiHeaders(clientKind, accessToken)
  });
  expect(listResponse.status(), await listResponse.text()).toBe(200);
  const scenario = (await listResponse.json()).find(item => item.scenarioKey === scenarioKey);
  expect(scenario).toBeDefined();
  if (scenario.isEnabled) {
    return;
  }

  const assets = await publishApprovalAssets(request, clientKind, accessToken, {
    reasonRequired: false
  });
  const response = await request.put(
    `${apiBaseUrl}/api/v1/data-approvals/scenarios/${scenarioKey}`,
    {
      data: {
        isEnabled: true,
        workflowDefinitionVersionId: assets.versionId,
        version: scenario.version ?? null
      },
      headers: apiHeaders(clientKind, accessToken)
    }
  );
  expect(response.status(), await response.text()).toBe(200);
  expect((await response.json()).isEnabled).toBe(true);
}

export async function startInstance(request, clientKind, accessToken, definitionVersionId, reason) {
  return post(request, clientKind, accessToken, '/api/v1/workflow/instances', {
    definitionVersionId,
    businessType: 'admin.approval',
    businessId: crypto.randomUUID(),
    initialValues: { reason, secret: 'must remain hidden' },
    idempotencyKey: `start-${crypto.randomUUID()}`
  }, 201);
}

export async function getInstance(request, clientKind, accessToken, instanceId) {
  const response = await request.get(`${apiBaseUrl}/api/v1/workflow/instances/${instanceId}`, {
    headers: apiHeaders(clientKind, accessToken)
  });
  expect(response.status(), await response.text()).toBe(200);
  return response.json();
}

export async function getMyTodo(request, clientKind, accessToken, instanceId) {
  const response = await request.get(`${apiBaseUrl}/api/v1/workflow/todos/mine`, {
    headers: apiHeaders(clientKind, accessToken)
  });
  expect(response.status(), await response.text()).toBe(200);
  const todo = (await response.json()).items.find(item => item.instanceId === instanceId);
  expect(todo, `实例 ${instanceId} 应产生当前用户待办`).toBeDefined();
  return { ...todo, ...await getTodoActionRevision(request, clientKind, accessToken, todo.id) };
}

export async function getTodoActionRevision(request, clientKind, accessToken, todoId) {
  const response = await request.get(`${apiBaseUrl}/api/v1/workflow/todos/${todoId}/runtime`, {
    headers: apiHeaders(clientKind, accessToken)
  });
  expect(response.status(), await response.text()).toBe(200);
  const { revision, submissionRevision } = await response.json();
  expect(revision).toBeGreaterThan(0);
  expect(submissionRevision).toBeGreaterThan(0);
  return { expectedRevision: revision, expectedFormRevision: submissionRevision };
}

export async function assertDangerousPatchesReturn422(request, clientKind, accessToken, todoId) {
  const revisions = await getTodoActionRevision(request, clientKind, accessToken, todoId);
  const patches = [
    { fieldPatch: { reason: 42 }, comment: 'invalid type' },
    { fieldPatch: { reason: 'changed' }, comment: 'read only' },
    { fieldPatch: { secret: 'exposed' }, comment: 'hidden' },
    { fieldPatch: {}, comment: 'missing required' },
    { fieldPatch: { injected: 'forbidden' }, comment: 'unknown field' }
  ];
  for (const patch of patches) {
    const response = await request.post(
      `${apiBaseUrl}/api/v1/workflow/todos/${todoId}/approve`,
      {
        data: {
          ...revisions,
          fieldPatch: patch.fieldPatch,
          comment: patch.comment,
          idempotencyKey: crypto.randomUUID()
        },
        headers: apiHeaders(clientKind, accessToken)
      }
    );
    expect(response.status(), `${patch.comment}: ${await response.text()}`).toBe(422);
    expect((await response.json()).code).toBe('workflow.schema.invalid');
  }
}

export async function post(request, clientKind, accessToken, path, data, expectedStatus = 200) {
  const response = await request.post(`${apiBaseUrl}${path}`, {
    data,
    headers: apiHeaders(clientKind, accessToken)
  });
  expect(response.status(), await response.text()).toBe(expectedStatus);
  return response.json();
}

export function apiHeaders(clientKind, accessToken) {
  return {
    Authorization: `Bearer ${accessToken}`,
    Origin: adminOrigin(clientKind),
    'Content-Type': 'application/json'
  };
}
