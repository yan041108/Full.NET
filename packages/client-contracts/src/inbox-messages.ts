export interface InboxMessage {
  id: string;
  title: string;
  content: string;
  status: 'unread' | 'read';
  readAtUtc: string | null;
  createdAtUtc: string;
  createdByUserId: string | null;
  archivedAtUtc?: string | null;
  revokedAtUtc?: string | null;
  revocationReason?: string | null;
  producerKey?: string | null;
  sceneKey?: string | null;
  deepLink?: { resourceTypeKey: 'workflow_todo' | 'workflow_instance' | 'job_execution'; resourceId: string } | null;
}

export interface InboxMessagePage {
  items: InboxMessage[];
  page: number;
  pageSize: number;
  total: number;
}

export interface SentInboxMessage {
  id: string;
  recipientUserId: string;
  title: string;
  content: string;
  status: 'unread' | 'read';
  readAtUtc: string | null;
  createdAtUtc: string;
}

export interface SentInboxMessagePage {
  items: SentInboxMessage[];
  page: number;
  pageSize: number;
  total: number;
}

export interface InboxUnreadCount {
  unreadCount: number;
}

export interface SendHostInboxMessageRequest {
  recipientUserId: string;
  title: string;
  content: string;
}

const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export function isInboxMessage(value: unknown): value is InboxMessage {
  return isRecord(value)
    && isGuid(value.id)
    && isNonEmptyString(value.title)
    && (isNonEmptyString(value.content) || (value.content === '' && typeof value.revokedAtUtc === 'string'))
    && (value.status === 'unread' || value.status === 'read')
    && (value.readAtUtc === null || typeof value.readAtUtc === 'string')
    && typeof value.createdAtUtc === 'string'
    && (value.createdByUserId === null || isGuid(value.createdByUserId))
    && (value.deepLink === undefined || value.deepLink === null
      || (isRecord(value.deepLink) && isGuid(value.deepLink.resourceId)
        && (value.deepLink.resourceTypeKey === 'workflow_todo' || value.deepLink.resourceTypeKey === 'workflow_instance'
          || (value.deepLink.resourceTypeKey === 'job_execution' && value.producerKey === 'jobs'
            && value.sceneKey === 'jobs.execution_failed' && value.deepLink.resourceId !== '00000000-0000-0000-0000-000000000000'))));
}

export function isInboxMessagePage(value: unknown): value is InboxMessagePage {
  return isRecord(value)
    && Array.isArray(value.items)
    && value.items.every(isInboxMessage)
    && Number.isInteger(value.page)
    && Number.isInteger(value.pageSize)
    && Number.isInteger(value.total);
}

export function isSentInboxMessage(value: unknown): value is SentInboxMessage {
  return isRecord(value)
    && isGuid(value.id)
    && isGuid(value.recipientUserId)
    && isNonEmptyString(value.title)
    && isNonEmptyString(value.content)
    && (value.status === 'unread' || value.status === 'read')
    && (value.readAtUtc === null || typeof value.readAtUtc === 'string')
    && typeof value.createdAtUtc === 'string';
}

export function isSentInboxMessagePage(value: unknown): value is SentInboxMessagePage {
  return isRecord(value)
    && Array.isArray(value.items)
    && value.items.every(isSentInboxMessage)
    && Number.isInteger(value.page)
    && Number.isInteger(value.pageSize)
    && Number.isInteger(value.total);
}

export function isInboxUnreadCount(value: unknown): value is InboxUnreadCount {
  return isRecord(value) && Number.isInteger(value.unreadCount);
}

export function isSendHostInboxMessageRequest(
  value: unknown
): value is SendHostInboxMessageRequest {
  return isRecord(value)
    && isGuid(value.recipientUserId)
    && isNonEmptyString(value.title)
    && isNonEmptyString(value.content);
}

function isGuid(value: unknown): value is string {
  return typeof value === 'string' && guidPattern.test(value);
}

function isNonEmptyString(value: unknown): value is string {
  return typeof value === 'string' && value.trim().length > 0;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}
