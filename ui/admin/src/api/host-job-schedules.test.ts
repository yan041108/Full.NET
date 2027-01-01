import { beforeEach, describe, expect, it, vi } from 'vitest';
import { http } from './http';
import {
  batchPauseHostJobSchedules,
  batchResumeHostJobSchedules,
  createHostJobSchedule,
  updateHostJobSchedule,
  listHostJobScheduleDefinitionOptions,
  getHostJobSchedule,
  listHostJobSchedules,
  pauseHostJobSchedule,
  resetHostJobScheduleCounters,
  triggerHostJobSchedule,
  previewHostJobScheduleCron
} from './host-job-schedules';

vi.mock('./http', () => ({
  http: {
    request: vi.fn(),
    requestBlob: vi.fn()
  }
}));
const requestMock = vi.mocked(http.request);

const definitionId = '01912345-6789-7abc-8def-0123456789ab';

it('预览透传起止时间，暂停创建核对服务端状态', async () => {
  const range = { startTime: '2099-01-01T08:00:00+08:00', endTime: '2099-01-03T00:00:00Z', occurrenceCount: 2 };
  requestMock.mockResolvedValueOnce({ humanDescription: 'jobs.cron.custom',
    nextExecutionAtUtc: range.startTime, nextOccurrencesUtc: [range.startTime] });
  await previewHostJobScheduleCron('0 9 * * *', 'UTC', undefined, range);
  const query = new URL(requestMock.mock.calls.at(-1)![0], 'http://localhost').searchParams;
  expect(query.get('startTime')).toBe(range.startTime);
  expect(query.get('endTime')).toBe(range.endTime);
  expect(query.get('occurrenceCount')).toBe('2');
  const createPaused = () => createHostJobSchedule({
    jobDefinitionId: definitionId, triggerKind: 'cron', timeZoneId: 'UTC', misfirePolicy: 'skip',
    cronExpression: '0 9 * * *', startPaused: true
  });
  requestMock.mockResolvedValueOnce({ ...schedule, isEnabled: false }).mockResolvedValueOnce(schedule);
  await expect(createPaused()).resolves.toMatchObject({ isEnabled: false });
  expect(JSON.parse(String(requestMock.mock.calls.at(-1)![1]?.body))).toMatchObject({ startPaused: true });
  await expect(createPaused()).rejects.toThrow('client.invalid_host_job_schedule');
});

const schedule = {
  id: '01912345-6789-7abc-8def-0123456789ad',
  jobDefinitionId: definitionId,
  jobDefinitionJobKey: 'jobs.ping',
  jobDefinitionDisplayName: '探针任务',
  triggerKind: 'cron',
  cronExpression: '0 9 * * *',
  timeZoneId: 'UTC',
  oneTimeAtUtc: null,
  misfirePolicy: 'skip',
  isEnabled: true,
  nextExecutionAtUtc: '2026-08-03T09:00:00Z',
  lastExecutionAtUtc: null,
  completedAtUtc: null,
  numberOfRuns: 0,
  numberOfErrors: 0,
  startTime: null,
  endTime: null,
  args: null,
  createdAtUtc: '2026-07-26T00:00:00Z',
  updatedAtUtc: null,
  version: 1
};

describe('host-job-schedules api', () => {
  beforeEach(() => requestMock.mockReset());

  it('将生命周期筛选与分页一起发到服务端', async () => {
    requestMock.mockResolvedValueOnce({ items: [], page: 2, pageSize: 20, total: 0 });
    await listHostJobSchedules({ page: 2, state: 'failure_limit' });
    const url = new URL(requestMock.mock.calls[0][0], 'http://localhost');
    expect(url.searchParams.get('state')).toBe('failure_limit');
    expect(url.searchParams.get('page')).toBe('2');
    expect(url.searchParams.has('isEnabled')).toBe(false);
  });

  it('lists schedules and definition options', async () => {
    requestMock
      .mockResolvedValueOnce({
        items: [schedule],
        page: 1,
        pageSize: 20,
        total: 1
      })
      .mockResolvedValueOnce([{
        id: definitionId,
        jobKey: 'jobs.ping',
        handlerKind: 'ping',
        displayName: '探针任务'
      }]);

    await expect(listHostJobSchedules({ jobDefinitionId: definitionId }))
      .resolves.toMatchObject({ total: 1 });
    await expect(listHostJobScheduleDefinitionOptions()).resolves.toHaveLength(1);
    expect(requestMock).toHaveBeenNthCalledWith(
      1,
      `/api/v1/jobs/host-schedules?page=1&pageSize=20&jobDefinitionId=${definitionId}`,
      { method: 'GET' },
      undefined
    );
    expect(requestMock).toHaveBeenNthCalledWith(
      2,
      '/api/v1/jobs/host-schedules/definition-options',
      { method: 'GET' },
      undefined
    );
  });

  it('previews cron and creates a schedule', async () => {
    requestMock
      .mockResolvedValueOnce({
        humanDescription: 'jobs.cron.macro.daily',
        nextExecutionAtUtc: '2026-08-03T09:00:00Z',
        nextOccurrencesUtc: ['2026-08-03T09:00:00Z']
      })
      .mockResolvedValueOnce(schedule);

    await expect(previewHostJobScheduleCron('0 9 * * *', 'UTC'))
      .resolves.toMatchObject({ humanDescription: 'jobs.cron.macro.daily' });
    expect(requestMock).toHaveBeenNthCalledWith(
      1,
      '/api/v1/jobs/host-schedules/cron-preview?cronExpression=0+9+*+*+*&timeZoneId=UTC',
      { method: 'GET' },
      undefined
    );

    await expect(
      createHostJobSchedule({
        jobDefinitionId: definitionId, triggerKind: 'cron', timeZoneId: 'UTC', misfirePolicy: 'skip',
        cronExpression: '0 9 * * *'
      })
    ).resolves.toMatchObject({ triggerKind: 'cron' });
    expect(requestMock).toHaveBeenNthCalledWith(
      2,
      '/api/v1/jobs/host-schedules',
      expect.objectContaining({
        method: 'POST',
        body: expect.any(String)
      }),
      undefined
    );
    expect(JSON.parse(String(requestMock.mock.calls[1][1]?.body))).toEqual({
      jobDefinitionId: definitionId, triggerKind: 'cron', cronExpression: '0 9 * * *',
      timeZoneId: 'UTC', oneTimeAtUtc: null, misfirePolicy: 'skip', startTime: null,
      endTime: null, args: null, description: null
    });
  });

  it('规范化说明，拒绝说明未更新的回读结果，空白显式清空', async () => {
    const body = { triggerKind: 'cron', timeZoneId: 'UTC', misfirePolicy: 'skip', cronExpression: '0 9 * * *',
      description: '  生成报表  ', version: 1 };
    requestMock.mockResolvedValueOnce({ ...schedule, description: '生成报表', version: 2 })
      .mockResolvedValueOnce({ ...schedule, description: '旧说明', version: 2 })
      .mockResolvedValueOnce({ ...schedule, description: null, version: 2 });
    await expect(updateHostJobSchedule(schedule.id, body)).resolves.toMatchObject({ description: '生成报表' });
    expect(JSON.parse(String(requestMock.mock.calls.at(-1)![1]?.body))).toMatchObject({
      ...body, description: '生成报表', oneTimeAtUtc: null, startTime: null, endTime: null, args: null
    });
    await expect(updateHostJobSchedule(schedule.id, body)).rejects.toThrow('client.invalid_host_job_schedule');
    await updateHostJobSchedule(schedule.id, { ...body, description: '  ' });
    expect(JSON.parse(String(requestMock.mock.calls.at(-1)![1]?.body))).toMatchObject({ description: null });
  });

  it('立即执行只发送版本与请求标识，拒绝错绑定义和自动计划的回执', async () => {
    const requestId = crypto.randomUUID();
    const run = { id: crypto.randomUUID(), jobDefinitionId: definitionId, jobScheduleId: null,
      status: 'pending', triggerKind: 'manual', scheduledForUtc: null, errorMessage: null, startedAtUtc: null,
      finishedAtUtc: null, nextAttemptAtUtc: null, attemptCount: 0, createdAtUtc: schedule.createdAtUtc };
    const signal = new AbortController().signal;
    requestMock.mockResolvedValueOnce(run);
    await expect(triggerHostJobSchedule(schedule, requestId, signal)).resolves.toMatchObject(run);
    expect(requestMock).toHaveBeenCalledWith('/api/v1/jobs/host-schedules/' + schedule.id + '/trigger?requestId=' + requestId,
      expect.objectContaining({ method: 'POST', body: JSON.stringify({ version: 1 }) }), signal);
    for (const patch of [{ jobDefinitionId: crypto.randomUUID() }, { jobScheduleId: schedule.id }, { triggerKind: 'cron' }]) {
      requestMock.mockResolvedValueOnce({ ...run, ...patch });
      await expect(triggerHostJobSchedule(schedule, requestId, signal)).rejects.toThrow('client.invalid_host_job_execution');
    }
  });

  it('重置按版本提交并拒绝仍有计数或被启用的响应', async () => {
    const reset = { ...schedule, nextExecutionAtUtc: null, failureStreak: 0, isEnabled: false, version: 2 };
    requestMock.mockResolvedValueOnce(reset);
    await expect(resetHostJobScheduleCounters(schedule.id, 1)).resolves.toEqual(reset);
    expect(requestMock).toHaveBeenCalledWith(
      '/api/v1/jobs/host-schedules/' + schedule.id + '/reset-counters',
      expect.objectContaining({ method: 'POST', body: JSON.stringify({ version: 1 }) }), undefined);
    for (const invalid of [{ numberOfRuns: 1 }, { numberOfErrors: 1 }, { failureStreak: 1 }, { isEnabled: true }, { version: 1 }]) {
      requestMock.mockResolvedValueOnce({ ...reset, ...invalid });
      await expect(resetHostJobScheduleCounters(schedule.id, 1)).rejects.toThrow('client.invalid_host_job_schedule');
    }
  });

  it('pauses a schedule with optimistic concurrency', async () => {
    requestMock.mockResolvedValueOnce({ ...schedule, isEnabled: false, version: 2 });

    await expect(pauseHostJobSchedule(schedule.id, 1))
      .resolves.toMatchObject({ isEnabled: false });
    expect(requestMock).toHaveBeenCalledWith(
      `/api/v1/jobs/host-schedules/${schedule.id}/pause`,
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ version: 1 })
      }),
      undefined
    );
  });

  const items = [{ scheduleId: schedule.id, version: 1 }, { scheduleId: definitionId, version: 2 }];
  const paused = { scheduleId: schedule.id, succeeded: true, errorCode: null, message: null,
    schedule: { ...schedule, isEnabled: false, version: 2 } };
  const failed = { scheduleId: definitionId, succeeded: false, errorCode: 'jobs.schedule_concurrency_conflict',
    message: null, schedule: null };

  it('按 ID 匹配乱序的逐项结果，接受真实部分失败', async () => {
    const batch = { succeededCount: 1, results: [failed, paused] };
    requestMock.mockResolvedValueOnce(batch);
    await expect(batchPauseHostJobSchedules(items)).resolves.toEqual(batch);
  });

  it.each([
    { succeededCount: 2, results: [paused, failed] },
    { succeededCount: 1, results: [paused] },
    { succeededCount: 2, results: [paused, paused] },
    { succeededCount: 1, results: [paused, { ...failed, errorCode: null }] },
    { succeededCount: 1, results: [paused, { ...failed, schedule: schedule }] },
    { succeededCount: 1, results: [{ ...paused, schedule: { ...paused.schedule, version: 1 } }, failed] },
    { succeededCount: 1, results: [{ ...paused, schedule: { ...paused.schedule, id: definitionId } }, failed] }
  ])('拒绝无法对应所选计划和修订的批量结果 %#', async batch => {
    requestMock.mockResolvedValueOnce(batch);
    await expect(batchPauseHostJobSchedules(items)).rejects.toThrow('client.invalid_host_job_schedule_batch');
  });

  it('恢复操作不接受仍为暂停状态的成功回执', async () => {
    requestMock.mockResolvedValueOnce({ succeededCount: 1, results: [paused, failed] });
    await expect(batchResumeHostJobSchedules(items)).rejects.toThrow('client.invalid_host_job_schedule_batch');
  });

  it.each([{ ...paused.schedule, id: definitionId }, { ...paused.schedule, version: 3 },
    { ...paused.schedule, isEnabled: true }])('单条暂停核对对象、修订和状态 %#', async result => {
    requestMock.mockResolvedValueOnce(result);
    await expect(pauseHostJobSchedule(schedule.id, 1)).rejects.toThrow('client.invalid_host_job_schedule');
  });
});

it('按 ID 读取当前配置，拒绝返回其他对象', async () => {
  const item = schedule;
  const signal = new AbortController().signal;
  requestMock.mockResolvedValueOnce(item).mockResolvedValueOnce({ ...item, id: '01912345-6789-7abc-8def-0123456789af' });
  await expect(getHostJobSchedule(item.id, signal)).resolves.toEqual(item);
  expect(requestMock.mock.calls.at(-1)?.[0]).toBe('/api/v1/jobs/host-schedules/' + item.id);
  expect(requestMock.mock.calls.at(-1)?.[2]).toBe(signal);
  await expect(getHostJobSchedule(item.id)).rejects.toThrow('client.invalid_host_job_schedule');
});
