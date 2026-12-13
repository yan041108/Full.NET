import { beforeEach, expect, it, vi } from 'vitest';
import { isCursorPage } from '@fullnet/client-contracts';
import { importTask } from '../test/task-lifecycle-fixtures';
import { listMyAgentRuns, listMyImportTasks, listMyReportingTasks } from './my-tasks';
const request = vi.hoisted(() => vi.fn());
vi.mock('./http', () => ({ http: { request } }));
beforeEach(() => vi.resetAllMocks());
it('本人查询使用生成操作、固定页上限、来源筛选和取消信号', async () => {
  request.mockResolvedValue({ items: [], nextCursor: null, hasMore: false });
  const signal = new AbortController().signal;
  await listMyImportTasks('before', 'execution_failed', signal);
  const url = new URL(request.mock.calls[0]![0], 'https://localhost');
  expect(url.pathname).toBe('/api/v1/import-export/tasks/mine');
  expect([...url.searchParams]).toEqual([['pageSize', '20'], ['statusKey', 'execution_failed'], ['cursor', 'before']]);
  expect(request.mock.calls[0]![2]).toBe(signal);
  await listMyReportingTasks(undefined, 'failed', signal);
  expect(request.mock.lastCall![0]).toBe('/api/v1/reporting/export-tasks/mine?pageSize=20&statusKey=failed');
  await listMyAgentRuns('before', 'awaiting_approval', signal);
  expect(request.mock.lastCall![0]).toBe('/api/v1/ai/agent/runs/mine?pageSize=20&statusKey=awaiting_approval&cursor=before');
  expect(request.mock.lastCall![2]).toBe(signal);
});
it('生成契约与游标交叉约束共同拒绝损坏的来源响应', async () => {
  for (const value of [{ items: [], nextCursor: 'again', hasMore: true }, { items: [], nextCursor: 'again', hasMore: false },
    { items: [{ id: 'invalid' }], nextCursor: null, hasMore: false }]) {
    request.mockResolvedValue(value); await expect(listMyReportingTasks()).rejects.toThrow();
    await expect(listMyAgentRuns()).rejects.toThrow();
  }
});
it('本人导入页拒绝超出请求范围、状态错配、重复标识、无效版本和原游标', async () => {
  for (const items of [
    Array.from({ length: 21 }, (_, index) => ({ ...importTask, id: importTask.id.slice(0, -2) + String(index).padStart(2, '0') })),
    [importTask, { ...importTask, id: importTask.id.toUpperCase() }], [{ ...importTask, statusKey: 'queued' }], [{ ...importTask, version: 0 }]
  ]) {
    request.mockResolvedValueOnce({ items, nextCursor: null, hasMore: false });
    await expect(listMyImportTasks(undefined, 'preview_succeeded')).rejects.toThrow('invalid_my_import_tasks');
  }
  request.mockResolvedValueOnce({ items: [importTask], nextCursor: 'before', hasMore: true });
  await expect(listMyImportTasks('before')).rejects.toThrow('invalid_my_import_tasks');
  request.mockResolvedValueOnce({ items: [importTask], nextCursor: null, hasMore: false });
  expect((await listMyImportTasks()).items).toEqual([importTask]);
});
it('游标页拒绝超过接口上限或缺失后续位置的摘要', () => {
  const item = (value: unknown): value is number => typeof value === 'number';
  expect(isCursorPage({ items: Array(101).fill(1), nextCursor: null, hasMore: false }, item)).toBe(false);
  expect(isCursorPage({ items: [1], nextCursor: null, hasMore: true }, item)).toBe(false);
  expect(isCursorPage({ items: [1], nextCursor: 'next', hasMore: true }, item)).toBe(true);
});
