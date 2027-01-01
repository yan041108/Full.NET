import type { CreateHostJobScheduleRequest, UpdateHostJobScheduleRequest } from '@fullnet/client-contracts';
import {
  isHostJobExecution,
  isHostJobSchedule,
  jobsTriggerHostJobSchedule,
  type HostJobExecution,
  isHostJobScheduleCronPreview,
  isHostJobScheduleDefinitionOptionList,
  isHostJobSchedulePage,
  jobsBatchPauseHostJobSchedules,
  jobsBatchResumeHostJobSchedules,
  jobsCreateHostJobSchedule,
  jobsDeleteHostJobSchedule,
  jobsListHostJobScheduleDefinitionOptions,
  jobsGetHostJobSchedule,
  jobsListHostJobSchedules,
  jobsPauseHostJobSchedule,
  jobsPreviewHostJobScheduleCron,
  jobsResetHostJobScheduleCounters,
  jobsResumeHostJobSchedule,
  jobsUpdateHostJobSchedule,
  type BatchChangeHostJobScheduleStateResponse,
  type HostJobSchedule,
  type HostJobScheduleCronPreview,
  type HostJobScheduleDefinitionOption,
  type HostJobSchedulePage
} from '@fullnet/client-contracts';
import { http } from './http';

/** Host 作业计划列表查询参数；搜索词会在发送前做 trim 规范化。 */
export interface ListHostJobSchedulesParams {
  page?: number;
  pageSize?: number;
  jobDefinitionId?: string;
  search?: string;
  isEnabled?: boolean;
  state?: 'enabled' | 'paused' | 'completed' | 'failure_limit';
  triggerKind?: string;
}

/** 按执行记录的来源 ID 查询当前配置，拒绝显示其他对象的响应。 */
export async function getHostJobSchedule(id: string, signal?: AbortSignal): Promise<HostJobSchedule> {
  const value = await jobsGetHostJobSchedule(http, { scheduleId: id }, signal);
  if (!isHostJobSchedule(value) || value.id !== id) throw new Error('client.invalid_host_job_schedule');
  return value;
}

/** 分页查询 Host 作业计划列表，并对响应页做失败关闭校验。 */
export async function listHostJobSchedules(
  params: ListHostJobSchedulesParams = {},
  signal?: AbortSignal
): Promise<HostJobSchedulePage> {
  const search = params.search?.trim();
  const value = await jobsListHostJobSchedules(
    http,
    {
      page: params.page ?? 1,
      pageSize: params.pageSize ?? 20,
      jobDefinitionId: params.jobDefinitionId,
      search: search ? search : undefined,
      isEnabled: params.isEnabled,
      state: params.state,
      triggerKind: params.triggerKind
    },
    signal
  );
  if (!isHostJobSchedulePage(value)) {
    throw new Error('client.invalid_host_job_schedule_page');
  }

  return value;
}

/** 查询可供创建计划的作业定义选项目录。 */
export async function listHostJobScheduleDefinitionOptions(
  signal?: AbortSignal
): Promise<HostJobScheduleDefinitionOption[]> {
  const value = await jobsListHostJobScheduleDefinitionOptions(http, {}, signal);
  if (!isHostJobScheduleDefinitionOptionList(value)) {
    throw new Error('client.invalid_host_job_schedule_definition_options');
  }

  return value;
}

/** 预览 Cron 表达式在指定时区下的触发时间。 */
export async function previewHostJobScheduleCron(
  cronExpression: string,
  timeZoneId: string,
  signal?: AbortSignal,
  window?: { startTime?: string; endTime?: string; occurrenceCount?: number; excludedDates?: string }
): Promise<HostJobScheduleCronPreview> {
  const value = await jobsPreviewHostJobScheduleCron(
    http,
    { cronExpression, timeZoneId, ...window },
    signal
  );
  if (!isHostJobScheduleCronPreview(value)) {
    throw new Error('client.invalid_host_job_schedule_cron_preview');
  }

  return value;
}

/** 创建和更新共用可空字段规整规则，保留未提交后继顺序与显式清空的区别。 */
function scheduleBody<T extends CreateHostJobScheduleRequest | UpdateHostJobScheduleRequest>(request: T) {
  return {
    ...request,
    cronExpression: request.cronExpression ?? null,
    oneTimeAtUtc: request.oneTimeAtUtc ?? null,
    startTime: request.startTime ?? null,
    endTime: request.endTime ?? null,
    args: request.args ?? null,
    description: request.description?.trim() || null
  };
}

export async function createHostJobSchedule(
  request: CreateHostJobScheduleRequest,
  signal?: AbortSignal
): Promise<HostJobSchedule> {
  const body = scheduleBody(request);
  const value = await jobsCreateHostJobSchedule(http, { body }, signal);
  if (!isHostJobSchedule(value) || value.jobDefinitionId.toLowerCase() !== request.jobDefinitionId.toLowerCase()
    || value.version !== 1 || value.isEnabled !== !request.startPaused || (value.description ?? null) !== body.description) {
    throw new Error('client.invalid_host_job_schedule');
  }

  return value;
}

/** 更新 Host 作业计划，同时核对版本和说明回读值。 */
export async function updateHostJobSchedule(
  id: string,
  request: UpdateHostJobScheduleRequest,
  signal?: AbortSignal
): Promise<HostJobSchedule> {
  const body = scheduleBody(request);
  const value = await jobsUpdateHostJobSchedule(http, { scheduleId: id, body }, signal);
  if (!matchesChange(value, id, request.version) || (value.description ?? null) !== body.description) {
    throw new Error('client.invalid_host_job_schedule');
  }

  return value;
}

/** 暂停 Host 作业计划。 */
export async function pauseHostJobSchedule(
  id: string,
  version: number,
  signal?: AbortSignal
): Promise<HostJobSchedule> {
  const value = await jobsPauseHostJobSchedule(
    http,
    {
      scheduleId: id,
      body: { version }
    },
    signal
  );
  if (!matchesChange(value, id, version, false)) {
    throw new Error('client.invalid_host_job_schedule');
  }

  return value;
}

/** 恢复 Host 作业计划。 */
export async function resumeHostJobSchedule(
  id: string,
  version: number,
  signal?: AbortSignal
): Promise<HostJobSchedule> {
  const value = await jobsResumeHostJobSchedule(
    http,
    {
      scheduleId: id,
      body: { version }
    },
    signal
  );
  if (!matchesChange(value, id, version, true)) {
    throw new Error('client.invalid_host_job_schedule');
  }

  return value;
}

/** 重置后计划仍需显式恢复，不能把仅部分清零的响应当成成功。 */
export async function resetHostJobScheduleCounters(
  id: string,
  version: number,
  signal?: AbortSignal
): Promise<HostJobSchedule> {
  const value = await jobsResetHostJobScheduleCounters(http, { scheduleId: id, body: { version } }, signal);
  if (!matchesChange(value, id, version, false) || value.triggerKind !== 'cron' || value.completedAtUtc != null ||
    value.nextExecutionAtUtc != null || value.numberOfRuns !== 0 || value.numberOfErrors !== 0 || value.failureStreak !== 0) {
    throw new Error('client.invalid_host_job_schedule');
  }

  return value;
}

/** 立即执行只提交计划版本和请求标识，参数和后继由服务端读取。 */
export async function triggerHostJobSchedule(
  row: HostJobSchedule, requestId: string, signal: AbortSignal
): Promise<HostJobExecution> {
  const run = await jobsTriggerHostJobSchedule(http, {
    scheduleId: row.id, requestId, body: { version: row.version }
  }, signal);
  if (!isHostJobExecution(run) || run.jobDefinitionId !== row.jobDefinitionId ||
    run.triggerKind !== 'manual' || run.jobScheduleId != null ||
    (row.successorIds?.length && (run.chainRootId !== run.id || run.chainLength !== row.successorIds.length + 1))) {
    throw new Error('client.invalid_host_job_execution');
  }
  return run;
}

/** 状态写入在事务内回读，只有本次修订和目标状态一致时才向用户确认。 */
function matchesChange(value: unknown, id: string, version: number, enabled?: boolean): value is HostJobSchedule {
  return isHostJobSchedule(value) && value.id.toLowerCase() === id.toLowerCase()
    && value.version === version + 1 && (enabled === undefined || value.isEnabled === enabled);
}

/** 生成客户端已检查响应结构，这里按计划 ID 核对逐条结果，不能用汇总数替代逐项确认。 */
function verifyBatch(
  value: BatchChangeHostJobScheduleStateResponse,
  items: Array<{ scheduleId: string; version: number }>,
  enabled: boolean
) {
  const expected = new Map(items.map(item => [item.scheduleId.toLowerCase(), item.version]));
  const valid = expected.size === items.length && value.results.length === items.length
    && value.succeededCount === value.results.filter(result => result.succeeded).length
    && value.results.every(result => {
      const id = result.scheduleId.toLowerCase();
      const version = expected.get(id);
      if (version === undefined) return false;
      expected.delete(id);
      return result.succeeded
        ? result.errorCode === null && matchesChange(result.schedule, id, version, enabled)
        : result.schedule === null && !!result.errorCode?.trim();
    });
  if (!valid) throw new Error('client.invalid_host_job_schedule_batch');
  return value;
}

/** 批量暂停 Host 作业计划并返回逐条结果。 */
export async function batchPauseHostJobSchedules(
  items: Array<{ scheduleId: string; version: number }>,
  signal?: AbortSignal
): Promise<BatchChangeHostJobScheduleStateResponse> {
  const value = await jobsBatchPauseHostJobSchedules(
    http,
    { body: { items } },
    signal
  );
  return verifyBatch(value, items, false);
}

/** 批量恢复 Host 作业计划并返回逐条结果。 */
export async function batchResumeHostJobSchedules(
  items: Array<{ scheduleId: string; version: number }>,
  signal?: AbortSignal
): Promise<BatchChangeHostJobScheduleStateResponse> {
  const value = await jobsBatchResumeHostJobSchedules(
    http,
    { body: { items } },
    signal
  );
  return verifyBatch(value, items, true);
}

/** 删除 Host 作业计划。 */
export async function deleteHostJobSchedule(
  id: string,
  version: number,
  signal?: AbortSignal
): Promise<void> {
  await jobsDeleteHostJobSchedule(
    http,
    {
      scheduleId: id,
      body: { version }
    },
    signal
  );
}

/** 导出作业计划列表、目录、Cron 预览与计划详情模型，供计划页和编辑表单共享同一契约。 */
export type {
  BatchChangeHostJobScheduleStateResponse,
  HostJobSchedule,
  HostJobScheduleCronPreview,
  HostJobScheduleDefinitionOption,
  HostJobSchedulePage
};
