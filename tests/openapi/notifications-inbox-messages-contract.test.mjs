import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const repositoryRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const contractPath = path.join(
  repositoryRoot,
  'contracts/openapi/notifications-inbox-messages-v1.json'
);
const contractsSourcePath = path.join(
  repositoryRoot,
  'src/Modules/Full.NET.Modules.Notifications/Contracts/InboxMessageContracts.cs'
);
const myEndpointSourcePath = path.join(
  repositoryRoot,
  'src/Modules/Full.NET.Modules.Notifications/Features/ManageMyInboxMessages/Endpoint.cs'
);
const hostEndpointSourcePath = path.join(
  repositoryRoot,
  'src/Modules/Full.NET.Modules.Notifications/Features/SendHostInboxMessages/Endpoint.cs'
);
const tenantEndpointSourcePath = path.join(
  repositoryRoot,
  'src/Modules/Full.NET.Modules.Notifications/Features/SendTenantInboxMessages/Endpoint.cs'
);

test('站内信 OpenAPI 夹具与 C# 契约和端点源码一致', async () => {
  const contract = JSON.parse(await readFile(contractPath, 'utf8'));
  const contractsSource = await readFile(contractsSourcePath, 'utf8');
  const myEndpointSource = await readFile(myEndpointSourcePath, 'utf8');
  const hostEndpointSource = await readFile(hostEndpointSourcePath, 'utf8');
  const tenantEndpointSource = await readFile(tenantEndpointSourcePath, 'utf8');

  assert.equal(contract.id, 'notifications-inbox-messages-v1');
  assert.match(contractsSource, /record InboxMessageResponse/u);
  assert.match(contractsSource, /record SendHostInboxMessageRequest/u);
  assert.match(contractsSource, /record SendTenantInboxMessageRequest/u);
  assert.match(contractsSource, /record SentInboxMessageResponse/u);
  assert.match(
    myEndpointSource,
    /MapGroup\("\/api\/v1\/notifications\/my-inbox-messages"\)/u
  );
  assert.match(
    hostEndpointSource,
    /MapGroup\("\/api\/v1\/notifications\/host-inbox-messages"\)/u
  );
  assert.match(myEndpointSource, /\.WithTags\("NotificationsMyInboxMessages"\)/u);
  assert.match(hostEndpointSource, /\.WithTags\("NotificationsHostInboxMessages"\)/u);
  assert.match(myEndpointSource, /\.WithName\("notificationsListMyInboxMessages"\)/u);
  const cursor = contract.paths.find(entry => entry.path.endsWith('/cursor'));
  assert.equal(cursor.operations[0].permission, 'notifications.inbox.read');
  assert.deepEqual(contract.schemas[cursor.operations[0].responseSchema].properties, ['items', 'nextCursor', 'hasMore']);
  const operation = myEndpointSource.split('group.MapGet("/cursor"')[1].split('group.MapGet(')[0];
  assert.match(operation, /\.WithName\("notificationsListMyInboxMessagesCursor"\)/u);
  assert.match(operation, /Produces<CursorPage<InboxMessageResponse>>/u);
  assert.match(operation, /RequireAuthorization\(FullNetPermissionPolicies.For\(InboxPermissions.Read\)\)/u);
  assert.match(myEndpointSource, /\.WithName\("notificationsListMySentInboxMessages"\)/u);
  assert.match(myEndpointSource, /\.WithName\("notificationsGetMyInboxUnreadCount"\)/u);
  assert.match(myEndpointSource, /\.WithName\("notificationsMarkMyInboxMessageRead"\)/u);
  assert.match(myEndpointSource, /\.WithName\("notificationsMarkAllMyInboxMessagesRead"\)/u);
  assert.match(
    tenantEndpointSource,
    /MapGroup\("\/api\/v1\/notifications\/tenant-inbox-messages"\)/u
  );
  assert.match(tenantEndpointSource, /\.WithTags\("NotificationsTenantInboxMessages"\)/u);
  assert.match(tenantEndpointSource, /\.WithName\("notificationsSendTenantInboxMessage"\)/u);
  assert.match(hostEndpointSource, /\.WithName\("notificationsSendHostInboxMessage"\)/u);
});
