import {
  isCursorPage, isInboxMessage, notificationsListMyInboxMessagesCursor,
  type CursorPage, type InboxMessage
} from '@fullnet/client-contracts';
import type { InboxMessageListQuery } from './inbox-messages';
import { http } from './http';

/** 顺序浏览只取游标页，精确总数仍由需要总数的通知面板读取。 */
export async function listInboxMessagesCursor(
  query: Omit<InboxMessageListQuery, 'page'> & { cursor?: string },
  signal?: AbortSignal
): Promise<CursorPage<InboxMessage>> {
  const value = await notificationsListMyInboxMessagesCursor(http, {
    pageSize: query.pageSize ?? 20,
    ...(query.cursor && { cursor: query.cursor }),
    ...(query.title?.trim() && { title: query.title.trim() }),
    ...(query.status && { status: query.status }),
    ...(query.archived && { archived: true }),
    ...(query.producerKey?.trim() && { producerKey: query.producerKey.trim() }),
    ...(query.sceneKey?.trim() && { sceneKey: query.sceneKey.trim() }),
    ...(query.fromUtc?.trim() && { fromUtc: query.fromUtc.trim() }),
    ...(query.toUtc?.trim() && { toUtc: query.toUtc.trim() })
  }, signal);
  if (!isCursorPage(value, isInboxMessage) || value.items.length > (query.pageSize ?? 20)
      || (value.hasMore && value.nextCursor === query.cursor)) {
    throw new Error('client.invalid_inbox_message_page');
  }
  return value;
}
