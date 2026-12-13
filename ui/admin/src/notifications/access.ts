import { isGuid, type IdentitySessionSnapshot } from '@fullnet/client-contracts';

type Context = Pick<IdentitySessionSnapshot, 'state' | 'currentUser' | 'switching'>;

/** 壳层也会收到切换中的快照，只有身份和作用域一致时才允许查询通知。 */
export function notificationUser(context: Context) {
  const user = context.currentUser;
  if (context.state !== 'authenticated' || context.switching || !user?.sessionId || !user.id
    || user.passwordChangeRequired) return undefined;
  const valid = user.tenantId === null ? user.scope === 'host'
    : isGuid(user.tenantId) && user.scope === 'tenant:' + user.tenantId.replaceAll('-', '').toLowerCase();
  return valid ? user : undefined;
}

export const notificationPermissions = {
  inbox: 'notifications.inbox.read',
  notices: 'notifications.announcements.received.read',
  todos: 'workflow.todos.read'
} as const;

export type NotificationTab = keyof typeof notificationPermissions;

/** 消息、收件公告、待办按各自的读取权限显示，收件公告只在宿主上下文可用。 */
export function notificationTabs(context: Context & { can(permission: string): boolean }): NotificationTab[] {
  const user = notificationUser(context);
  if (!user) return [];
  const tabs: NotificationTab[] = ['inbox', 'notices', 'todos'];
  return tabs.filter(tab => (tab !== 'notices' || user.tenantId === null) && context.can(notificationPermissions[tab]));
}
