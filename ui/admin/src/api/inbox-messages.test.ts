import { beforeEach, describe, expect, it, vi } from 'vitest';
import {
  archiveInboxMessages,
  sendTenantInboxMessage,
  getInboxUnreadCount,
  listInboxMessages,
  markInboxMessageRead,
  sendHostInboxMessage
} from './inbox-messages';
import { listInboxMessagesCursor } from './inbox-message-cursor';

const requestMock = vi.fn();

vi.mock('./http', () => ({
  http: {
    request: (...args: unknown[]) => requestMock(...args)
  },
  request: (...args: unknown[]) => requestMock(...args)
}));

const message = {
  id: '01912345-6789-7abc-8def-0123456789ab',
  title: '系统通知',
  content: '欢迎使用 Full.NET',
  status: 'unread',
  readAtUtc: null,
  createdAtUtc: '2026-07-26T00:00:00Z',
  createdByUserId: '01912345-6789-7abc-8def-0123456789cd'
};

describe('inbox-messages api', () => {
  beforeEach(() => requestMock.mockReset());

  it('uses a cursor without offset and rejects repeated or incomplete continuation', async () => {
    requestMock.mockResolvedValueOnce({ items: [message], hasMore: true, nextCursor: 'new' })
      .mockResolvedValueOnce({ items: [message], hasMore: true, nextCursor: 'old' })
      .mockResolvedValueOnce({ items: [], hasMore: true, nextCursor: null });
    const query = { pageSize: 1, cursor: 'old' };
    await expect(listInboxMessagesCursor(query)).resolves.toMatchObject({ nextCursor: 'new' });
    expect(requestMock).toHaveBeenCalledWith('/api/v1/notifications/my-inbox-messages/cursor?pageSize=1&cursor=old',
      { method: 'GET' }, undefined);
    await expect(listInboxMessagesCursor(query)).rejects.toThrow('client.invalid_inbox_message_page');
    await expect(listInboxMessagesCursor(query)).rejects.toThrow('client.invalid_inbox_message_page');
  });

  it('lists inbox messages with server filters and reads unread count', async () => {
    requestMock
      .mockResolvedValueOnce({
        items: [message],
        page: 1,
        pageSize: 20,
        total: 1
      })
      .mockResolvedValueOnce({ unreadCount: 1 });

    await expect(
      listInboxMessages({
        page: 1,
        pageSize: 20,
        title: '系统',
        status: 'unread',
        fromUtc: '2026-11-20T00:00:00.000Z',
        toUtc: '2026-12-21T00:00:00.000Z'
      })
    ).resolves.toMatchObject({ total: 1 });
    expect(requestMock).toHaveBeenNthCalledWith(
      1,
      '/api/v1/notifications/my-inbox-messages?page=1&pageSize=20&title=%E7%B3%BB%E7%BB%9F&status=unread&fromUtc=2026-11-20T00%3A00%3A00.000Z&toUtc=2026-12-21T00%3A00%3A00.000Z',
      { method: 'GET' },
      undefined
    );

    await expect(getInboxUnreadCount()).resolves.toMatchObject({ unreadCount: 1 });
    expect(requestMock).toHaveBeenNthCalledWith(
      2,
      '/api/v1/notifications/my-inbox-messages/unread-count',
      { method: 'GET' },
      undefined
    );
  });

  it('租户发送和两种归档都透传取消信号，拒绝非法未读数', async () => {
    const { signal } = new AbortController();
    requestMock.mockResolvedValueOnce(message).mockResolvedValueOnce({ unreadCount: 0 })
      .mockResolvedValueOnce({ unreadCount: -1 });
    await sendTenantInboxMessage(message.id, message.title, message.content, signal);
    await archiveInboxMessages([message.id], false, signal);
    await expect(archiveInboxMessages([message.id], true, signal)).rejects.toThrow('invalid_inbox_unread_count');
    expect(requestMock.mock.calls.map(([path]) => path)).toEqual([
      '/api/v1/notifications/tenant-inbox-messages',
      `/api/v1/notifications/my-inbox-messages/${message.id}/archive`,
      '/api/v1/notifications/my-inbox-messages/archive-batch'
    ]);
    for (const call of requestMock.mock.calls) expect(call[2]).toBe(signal);
  });

  it('marks read and sends host inbox message', async () => {
    requestMock
      .mockResolvedValueOnce({ ...message, status: 'read', readAtUtc: '2026-07-26T01:00:00Z' })
      .mockResolvedValueOnce(message);

    await expect(markInboxMessageRead(message.id))
      .resolves.toMatchObject({ status: 'read' });
    expect(requestMock).toHaveBeenNthCalledWith(
      1,
      `/api/v1/notifications/my-inbox-messages/${message.id}/read`,
      { method: 'POST' },
      undefined
    );

    await expect(sendHostInboxMessage(
      '01912345-6789-7abc-8def-0123456789ef',
      '系统通知',
      '欢迎使用 Full.NET'
    )).resolves.toMatchObject({ title: '系统通知' });
    expect(requestMock).toHaveBeenNthCalledWith(
      2,
      '/api/v1/notifications/host-inbox-messages',
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({
          recipientUserId: '01912345-6789-7abc-8def-0123456789ef',
          title: '系统通知',
          content: '欢迎使用 Full.NET'
        })
      }),
      undefined
    );
  });
});
