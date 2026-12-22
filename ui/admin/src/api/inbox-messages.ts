import {
  isInboxMessage,
  isInboxMessagePage,
  isInboxUnreadCount,
  isSentInboxMessagePage,
  type InboxMessage,
  type InboxMessagePage,
  type InboxUnreadCount,
  type SentInboxMessagePage
} from '@fullnet/client-contracts';
// 壳层也读取未读数；启动入口由相同 OpenAPI 生成，避免首屏依赖全部业务 Operation。
import {
  notificationsGetMyInboxUnreadCount,
  notificationsMarkAllMyInboxMessagesRead,
  notificationsMarkMyInboxMessageRead,
  notificationsSendHostInboxMessage,
  notificationsArchiveMyInboxMessage,
  notificationsArchiveMyInboxMessages
} from '@fullnet/client-contracts/startup';
import { http, request } from './http';

export interface InboxMessageListQuery {
  page?: number;
  pageSize?: number;
  title?: string;
  status?: 'read' | 'unread' | '';
  archived?: boolean;
  producerKey?: string;
  sceneKey?: string;
  fromUtc?: string;
  toUtc?: string;
}

function buildListQuery(query: InboxMessageListQuery): string {
  const params = new URLSearchParams();
  params.set('page', String(query.page ?? 1));
  params.set('pageSize', String(query.pageSize ?? 20));
  if (query.title?.trim()) {
    params.set('title', query.title.trim());
  }
  if (query.status) {
    params.set('status', query.status);
  }
  if (query.archived) params.set('archived', 'true');
  if (query.producerKey?.trim()) params.set('producerKey', query.producerKey.trim());
  if (query.sceneKey?.trim()) params.set('sceneKey', query.sceneKey.trim());
  if (query.fromUtc?.trim()) params.set('fromUtc', query.fromUtc.trim());
  if (query.toUtc?.trim()) params.set('toUtc', query.toUtc.trim());
  return params.toString();
}

/** 归档与已读分开，批量入口使用独立精确权限。 */
export async function archiveInboxMessages(ids: string[], batch: boolean, signal?: AbortSignal): Promise<InboxUnreadCount> {
  const value = batch
    ? await notificationsArchiveMyInboxMessages(http, { body: { messageIds: ids } }, signal)
    : await notificationsArchiveMyInboxMessage(http, { messageId: ids[0]! }, signal);
  if (!isInboxUnreadCount(value) || value.unreadCount < 0) throw new Error('client.invalid_inbox_unread_count');
  return value;
}

/** 分页查询当前用户站内信列表，并对响应页做失败关闭校验。 */
export async function listInboxMessages(
  query: InboxMessageListQuery = {},
  signal?: AbortSignal
): Promise<InboxMessagePage> {
  const value = await request<unknown>(
    `/api/v1/notifications/my-inbox-messages?${buildListQuery(query)}`,
    { method: 'GET' },
    signal
  );
  if (!isInboxMessagePage(value)) {
    throw new Error('client.invalid_inbox_message_page');
  }

  return value;
}

/** 分页查询当前用户已发送站内信列表。 */
export async function listSentInboxMessages(
  query: Pick<InboxMessageListQuery, 'page' | 'pageSize' | 'title' | 'fromUtc' | 'toUtc'> = {},
  signal?: AbortSignal
): Promise<SentInboxMessagePage> {
  const params = new URLSearchParams();
  params.set('page', String(query.page ?? 1));
  params.set('pageSize', String(query.pageSize ?? 20));
  if (query.title?.trim()) {
    params.set('title', query.title.trim());
  }
  if (query.fromUtc?.trim()) {
    params.set('fromUtc', query.fromUtc.trim());
  }
  if (query.toUtc?.trim()) {
    params.set('toUtc', query.toUtc.trim());
  }

  const value = await request<unknown>(
    `/api/v1/notifications/my-inbox-messages/sent?${params.toString()}`,
    { method: 'GET' },
    signal
  );
  if (!isSentInboxMessagePage(value)) {
    throw new Error('client.invalid_sent_inbox_message_page');
  }

  return value;
}

/** 查询当前用户未读站内信数量。 */
export async function getInboxUnreadCount(
  signal?: AbortSignal
): Promise<InboxUnreadCount> {
  const value = await notificationsGetMyInboxUnreadCount(http, {}, signal);
  if (!isInboxUnreadCount(value) || value.unreadCount < 0) {
    throw new Error('client.invalid_inbox_unread_count');
  }

  return value;
}

/** 将单条站内信标记为已读。 */
export async function markInboxMessageRead(
  id: string,
  signal?: AbortSignal
): Promise<InboxMessage> {
  const value = await notificationsMarkMyInboxMessageRead(
    http,
    { messageId: id },
    signal
  );
  if (!isInboxMessage(value)) {
    throw new Error('client.invalid_inbox_message');
  }

  return value;
}

/** 将当前用户全部站内信标记为已读。 */
export async function markAllInboxMessagesRead(
  signal?: AbortSignal
): Promise<InboxUnreadCount> {
  const value = await notificationsMarkAllMyInboxMessagesRead(http, {}, signal);
  if (!isInboxUnreadCount(value) || value.unreadCount < 0) {
    throw new Error('client.invalid_inbox_unread_count');
  }

  return value;
}

/** 租户发送入口由服务端会话确定当前租户及收件人资格。 */
export async function sendTenantInboxMessage(recipientUserId: string, title: string, content: string, signal?: AbortSignal): Promise<InboxMessage> {
  const value = await request<unknown>('/api/v1/notifications/tenant-inbox-messages', {
    method: 'POST', headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ recipientUserId, title, content })
  }, signal);
  if (!isInboxMessage(value)) throw new Error('client.invalid_inbox_message');
  return value;
}

/** 由 Host 向指定用户发送站内信。 */
export async function sendHostInboxMessage(
  recipientUserId: string,
  title: string,
  content: string,
  signal?: AbortSignal
): Promise<InboxMessage> {
  const value = await notificationsSendHostInboxMessage(
    http,
    { body: { recipientUserId, title, content } },
    signal
  );
  if (!isInboxMessage(value)) {
    throw new Error('client.invalid_inbox_message');
  }

  return value;
}

/** 导出站内信列表、明细与未读数模型，供收件箱页和实时未读提醒共享同一契约。 */
export type { InboxMessage, InboxMessagePage, InboxUnreadCount, SentInboxMessagePage };
export type { SentInboxMessage } from '@fullnet/client-contracts';
