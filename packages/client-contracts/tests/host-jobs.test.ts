import { describe, expect, it } from 'vitest';
import {
  isChangeHostJobScheduleStateRequest,
  isCreateHostJobDefinitionRequest,
  isCreateHostJobScheduleRequest,
  isDisableHostJobDefinitionRequest,
  isEnableHostJobDefinitionRequest,
  isHostJobDefinition,
  isHostJobDefinitionPage,
  isHostJobExecution,
  isHostJobExecutionCancellable,
  isHostJobExecutionPage,
  isHostJobSchedule,
  isHostJobScheduleCronPreview,
  isHostJobScheduleDefinitionOption,
  isHostJobScheduleDefinitionOptionList,
  isHostJobSchedulePage,
  isUpdateHostJobDefinitionRequest,
  isUpdateHostJobScheduleRequest
} from '../src/host-jobs';
import { JOB_HANDLER_KINDS } from '../src/index';

describe('host-jobs contracts', () => {
  it('exports handler kinds from the package barrel', () => {
    expect(JOB_HANDLER_KINDS).toEqual({ ping: 'ping', http: 'http' });
  });

  // 中文注释：HostJobDefinition.groupName 对应 C# 端 JobDefinition.GroupName，默认 null 或 'System' 等分组字符串
  const definition = {
    id: '01912345-6789-7abc-8def-0123456789ab',
    jobKey: 'jobs.ping',
    handlerKind: 'ping',
    args: null,
    displayName: '探针任务',
    description: '烟囱验证',
    groupName: 'System',
    isEnabled: true,
    allowConcurrentExecutions: false,
    createdAtUtc: '2026-07-26T00:00:00Z',
    updatedAtUtc: null,
    version: 1
  };

  const execution = {
    id: '01912345-6789-7abc-8def-0123456789ac',
    jobDefinitionId: definition.id,
    jobScheduleId: null,
    status: 'succeeded',
    triggerKind: 'manual',
    scheduledForUtc: null,
    errorMessage: null,
    startedAtUtc: '2026-07-26T00:00:01Z',
    finishedAtUtc: '2026-07-26T00:00:02Z',
    nextAttemptAtUtc: null,
    attemptCount: 1,
    createdAtUtc: '2026-07-26T00:00:00Z'
  };

  it('校验任务链步号、根执行与后继链接', () => {
    const row = { ...execution, chainRootId: execution.id, chainStep: 1, chainLength: 3,
      nextExecutionId: '01912345-6789-7abc-8def-0123456789ad' };
    expect(isHostJobExecution(row)).toBe(true);
    expect(isHostJobExecution({ ...row, status: 'failed' })).toBe(false);
    expect(isHostJobExecution({ ...row, chainStep: 0 })).toBe(false);
    expect(isHostJobExecution({ ...row, chainLength: 11 })).toBe(false);
    expect(isHostJobExecution({ ...row, nextExecutionId: row.id })).toBe(false);
    expect(isHostJobExecution({ ...row, chainRootId: null })).toBe(false);
  });

  it('拒绝总览与当前记录不符、预分配标识泄露或跨链跳转', () => {
    const root = { jobDefinitionId: definition.id, executionId: execution.id, status: 'succeeded', attemptCount: 1 };
    const next = { jobDefinitionId: '01912345-6789-7abc-8def-0123456789ae',
      executionId: '01912345-6789-7abc-8def-0123456789ad', status: 'pending', attemptCount: 0 };
    const waiting = { jobDefinitionId: '01912345-6789-7abc-8def-0123456789af', executionId: null, status: 'waiting', attemptCount: null };
    const detail = { ...execution, chainRootId: execution.id, chainStep: 1, chainLength: 3,
      nextExecutionId: next.executionId, chainSteps: [root, next, waiting] };
    expect(isHostJobExecution(detail)).toBe(true);
    expect(isHostJobExecution({ ...detail, chainSteps: [root, next] })).toBe(false);
    expect(isHostJobExecution({ ...detail, chainSteps: [root, next, next] })).toBe(false);
    expect(isHostJobExecution({ ...detail, chainSteps: [root, next, { ...waiting, executionId: definition.id }] })).toBe(false);
    expect(isHostJobExecution({ ...detail, chainSteps: [{ ...root, status: 'failed' }, next, waiting] })).toBe(false);
    expect(isHostJobExecution({ ...detail, nextExecutionId: definition.id })).toBe(false);
    expect(isHostJobExecution({ ...execution, chainSteps: detail.chainSteps })).toBe(false);
  });

  it('accepts valid host job payloads', () => {
    expect(isHostJobDefinition(definition)).toBe(true);
    expect(isHostJobDefinition({ ...definition, allowConcurrentExecutions: true, maxConcurrentExecutions: 2 })).toBe(true);
    expect(isHostJobDefinition({ ...definition, allowConcurrentExecutions: true, maxConcurrentExecutions: 65 })).toBe(false);
    expect(isHostJobDefinition({ ...definition, allowConcurrentExecutions: false, maxConcurrentExecutions: 2 })).toBe(false);
    expect(isHostJobDefinition({ ...definition, retryCount: 2, retryDelaySeconds: 5, executionTimeoutSeconds: 60 })).toBe(true);
    expect(isHostJobDefinition({ ...definition, retryCount: 0 })).toBe(true);
    expect(isHostJobDefinition({ ...definition, retryCount: 10 })).toBe(false);
    expect(isHostJobDefinition({ ...definition, executionTimeoutSeconds: 0 })).toBe(false);
    expect(isHostJobDefinition({ ...definition, retryCount: 0, retryDelaySeconds: 3 })).toBe(false);
    expect(isHostJobDefinitionPage({
      items: [definition],
      page: 1,
      pageSize: 20,
      total: 1
    })).toBe(true);
    expect(isHostJobExecution(execution)).toBe(true);
    expect(isHostJobExecutionPage({
      items: [execution],
      page: 1,
      pageSize: 20,
      total: 1
    })).toBe(true);
    expect(isCreateHostJobDefinitionRequest({
      jobKey: 'jobs.ping',
      handlerKind: 'ping',
      displayName: '探针'
    })).toBe(true);
    expect(isUpdateHostJobDefinitionRequest({
      displayName: '探针',
      handlerKind: 'ping',
      allowConcurrentExecutions: false,
      version: 1
    })).toBe(true);
    expect(isDisableHostJobDefinitionRequest({ version: 1 })).toBe(true);
    expect(isEnableHostJobDefinitionRequest({ version: 1 })).toBe(true);
    expect(isEnableHostJobDefinitionRequest({ version: 1.5 })).toBe(false);
    expect(isHostJobExecution({ ...execution, status: 'cancelling' })).toBe(true);
    expect(isHostJobExecution({ ...execution, status: 'cancelled' })).toBe(true);
    expect(isHostJobExecutionCancellable('running')).toBe(true);
    expect(isHostJobExecutionCancellable('cancelled')).toBe(false);
  });

  it('rejects invalid job keys', () => {
    expect(isHostJobDefinition({ ...definition, id: 'bad' })).toBe(false);
    expect(isHostJobExecution({ ...execution, status: 'unknown' })).toBe(false);
  });

  it('accepts valid host job schedule payloads', () => {
    // 中文注释：HostJobSchedule 新增 5 个字段与 C# JobSchedule 公共契约对齐：
    // numberOfRuns / numberOfErrors 为累计整数统计；startTime / endTime 为调度窗口边界；args 为传入作业的 JSON 字符串
    const schedule = {
      id: '01912345-6789-7abc-8def-0123456789ad',
      jobDefinitionId: definition.id,
      jobDefinitionJobKey: definition.jobKey,
      jobDefinitionDisplayName: definition.displayName,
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

    expect(isHostJobSchedule(schedule)).toBe(true);
    for (const description of [null, '中'.repeat(500), '多行\n说明']) {
      expect(isHostJobSchedule({ ...schedule, description })).toBe(true);
    }
    for (const description of [123, 'x'.repeat(501), 'a\0b']) {
      expect(isHostJobSchedule({ ...schedule, description })).toBe(false);
    }
    const catchUp = { ...schedule, misfirePolicy: 'fire_once' };
    for (const maxCatchUpRuns of [null, 2, 10]) {
      expect(isHostJobSchedule({ ...catchUp, policy: { maxCatchUpRuns } })).toBe(true);
    }
    for (const maxCatchUpRuns of [1, 2.5, 11, '3']) {
      expect(isHostJobSchedule({ ...catchUp, policy: { maxCatchUpRuns } })).toBe(false);
    }
    expect(isHostJobSchedule({ ...schedule, policy: { maxCatchUpRuns: 3 } })).toBe(false);
    expect(isHostJobSchedule({ ...catchUp, triggerKind: 'one_time', policy: { maxCatchUpRuns: 3 } })).toBe(false);
    expect(isHostJobSchedule({ ...schedule, policy: { excludedDates: ['2028-02-29'] } })).toBe(true);
    expect(isHostJobSchedule({ ...schedule, policy: { excludedDates: ['2026-02-29'] } })).toBe(false);
    expect(isHostJobSchedule({ ...schedule, policy: { excludedDates: ['2028-02-29', '2028-02-29'] } })).toBe(false);
    expect(isHostJobSchedule({ ...schedule, triggerKind: 'one_time', policy: { excludedDates: ['2028-02-29'] } })).toBe(false);
    for (const maxTotalFailures of [null, 1, 2147483647]) {
      expect(isHostJobSchedule({ ...schedule, policy: { maxTotalFailures } })).toBe(true);
    }
    for (const maxTotalFailures of [0, 1.5, 2147483648, '30']) {
      expect(isHostJobSchedule({ ...schedule, policy: { maxTotalFailures } })).toBe(false);
    }
    for (const executionTimeoutSeconds of [null, 1, 86400]) {
      expect(isHostJobSchedule({ ...schedule, policy: { executionTimeoutSeconds } })).toBe(true);
    }
    for (const executionTimeoutSeconds of [0, 1.5, 86401, '30']) {
      expect(isHostJobSchedule({ ...schedule, policy: { executionTimeoutSeconds } })).toBe(false);
    }
    expect(isHostJobSchedule({ ...schedule, successorIds: [execution.id] })).toBe(true);
    expect(isHostJobSchedule({ ...schedule, successorIds: [schedule.jobDefinitionId] })).toBe(false);
    expect(isHostJobSchedule({ ...schedule, successorIds: [execution.id, execution.id.toUpperCase()] })).toBe(false);
    expect(isHostJobSchedule({ ...schedule, successorIds: ['invalid'] })).toBe(false);
    expect(isHostJobSchedulePage({
      items: [schedule],
      page: 1,
      pageSize: 20,
      total: 1
    })).toBe(true);
    expect(isCreateHostJobScheduleRequest({
      jobDefinitionId: definition.id,
      triggerKind: 'cron',
      timeZoneId: 'UTC',
      misfirePolicy: 'skip',
      cronExpression: '0 9 * * *'
    })).toBe(true);
    expect(isUpdateHostJobScheduleRequest({
      triggerKind: 'cron',
      timeZoneId: 'UTC',
      misfirePolicy: 'skip',
      version: 1
    })).toBe(true);
    expect(isChangeHostJobScheduleStateRequest({ version: 1 })).toBe(true);
    expect(isHostJobScheduleDefinitionOption({
      id: definition.id,
      jobKey: definition.jobKey,
      handlerKind: definition.handlerKind,
      displayName: definition.displayName
    })).toBe(true);
    expect(isHostJobScheduleDefinitionOptionList([
      {
        id: definition.id,
        jobKey: definition.jobKey,
        handlerKind: definition.handlerKind,
        displayName: definition.displayName
      }
    ])).toBe(true);
    expect(isHostJobScheduleCronPreview({
      humanDescription: 'jobs.cron.macro.daily',
      nextExecutionAtUtc: '2026-08-03T09:00:00Z',
      nextOccurrencesUtc: ['2026-08-03T09:00:00Z', '2026-08-04T09:00:00Z']
    })).toBe(true);
  });

  it('负向测试：缺少 HostJobDefinition / HostJobSchedule 必填字段时返回 false', () => {
    // 中文注释：缺少 groupName（应为 string|null）时 isHostJobDefinition 返回 false
    expect(isHostJobDefinition({
      id: definition.id,
      jobKey: definition.jobKey,
      displayName: definition.displayName,
      description: definition.description,
      // 注意：未提供 groupName
      isEnabled: definition.isEnabled,
      createdAtUtc: definition.createdAtUtc,
      updatedAtUtc: definition.updatedAtUtc,
      version: definition.version
    })).toBe(false);

    // 中文注释：缺少 numberOfRuns（应为整数）时 isHostJobSchedule 返回 false
    expect(isHostJobSchedule({
      id: '01912345-6789-7abc-8def-0123456789ad',
      jobDefinitionId: definition.id,
      jobDefinitionJobKey: definition.jobKey,
      jobDefinitionDisplayName: definition.displayName,
      triggerKind: 'cron',
      cronExpression: '0 9 * * *',
      timeZoneId: 'UTC',
      oneTimeAtUtc: null,
      misfirePolicy: 'skip',
      isEnabled: true,
      nextExecutionAtUtc: '2026-08-03T09:00:00Z',
      lastExecutionAtUtc: null,
      completedAtUtc: null,
      // 注意：未提供 numberOfRuns
      numberOfErrors: 0,
      startTime: null,
      endTime: null,
      args: null,
      createdAtUtc: '2026-07-26T00:00:00Z',
      updatedAtUtc: null,
      version: 1
    })).toBe(false);

    // 中文注释：缺少 numberOfErrors / startTime / endTime / args 时 isHostJobSchedule 返回 false
    expect(isHostJobSchedule({
      id: '01912345-6789-7abc-8def-0123456789ad',
      jobDefinitionId: definition.id,
      jobDefinitionJobKey: definition.jobKey,
      jobDefinitionDisplayName: definition.displayName,
      triggerKind: 'cron',
      cronExpression: '0 9 * * *',
      timeZoneId: 'UTC',
      oneTimeAtUtc: null,
      misfirePolicy: 'skip',
      isEnabled: true,
      nextExecutionAtUtc: '2026-08-03T09:00:00Z',
      lastExecutionAtUtc: null,
      completedAtUtc: null,
      numberOfRuns: 0
      // 注意：未提供 numberOfErrors / startTime / endTime / args
    } as unknown as Parameters<typeof isHostJobSchedule>[0])).toBe(false);
  });
});
