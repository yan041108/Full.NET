import { describe, expect, it } from 'vitest';
import type { HostJobExecution, HostJobChainStep } from '@fullnet/client-contracts';
import { isDispatchFailure, jobRestartPlan, matchesRestartPlan } from './jobRestart';

const single: HostJobExecution = {
  id: 'run-a', jobDefinitionId: 'a', jobScheduleId: null, status: 'failed', triggerKind: 'manual',
  attemptCount: 1, scheduledForUtc: null, errorMessage: null, startedAtUtc: null, finishedAtUtc: null,
  nextAttemptAtUtc: null, createdAtUtc: '2026-07-26T00:00:00Z'
};

function chain(...statuses: HostJobChainStep['status'][]): HostJobExecution {
  const chainSteps = statuses.map((status, index) => {
    const jobDefinitionId = 'abcd'[index]!;
    const missing = ['skipped', 'unavailable', 'waiting'].includes(status);
    return { jobDefinitionId, status, executionId: missing ? null : 'run-' + jobDefinitionId,
      attemptCount: missing ? null : 1 };
  });
  return { ...single, chainRootId: single.id, status: 'succeeded', chainStep: 1, chainLength: statuses.length, chainSteps };
}

describe('重新执行范围', () => {
  it('单步失败或取消允许手动触发，派发前失败必须修复计划', () => {
    expect(jobRestartPlan(single)).toEqual({ start: 1, ids: ['a'] });
    expect(jobRestartPlan({ ...single, status: 'cancelled', attemptCount: 0 })).toEqual({ start: 1, ids: ['a'] });
    const rejected = { ...single, triggerKind: 'cron', jobScheduleId: 'schedule', attemptCount: 0 };
    expect(isDispatchFailure(rejected)).toBe(true);
    expect(jobRestartPlan(rejected)).toBeUndefined();
    for (const status of ['succeeded', 'running', 'pending', 'cancelling'] as const) {
      expect(jobRestartPlan({ ...single, status })).toBeUndefined();
    }
  });

  it('只执行失败、取消或未能入队的后缀，最后一步失败仅重跑一步', () => {
    for (const status of ['failed', 'cancelled', 'skipped'] as const) {
      expect(jobRestartPlan(chain('succeeded', status, 'skipped'))).toEqual({ start: 2, ids: ['b', 'c'] });
    }
    expect(jobRestartPlan(chain('succeeded', 'unavailable', 'failed'))).toEqual({ start: 3, ids: ['c'] });
    expect(jobRestartPlan(chain('succeeded', 'succeeded'))).toBeUndefined();
  });

  it('活跃链、缺少起点和后续状态不完整时不能推测执行范围', () => {
    expect(jobRestartPlan(chain('succeeded', 'pending', 'waiting'))).toBeUndefined();
    expect(jobRestartPlan(chain('succeeded', 'unavailable', 'skipped'))).toBeUndefined();
    expect(jobRestartPlan(chain('succeeded', 'failed', 'unavailable'))).toBeUndefined();
    expect(jobRestartPlan(chain('succeeded', 'failed', 'running'))).toBeUndefined();
    expect(jobRestartPlan({ ...chain('succeeded', 'failed'), chainSteps: null })).toBeUndefined();
  });

  it('拒绝确认后返回的其他触发轮次、顺序或中止位置', () => {
    const row = chain('succeeded', 'failed', 'skipped');
    const plan = jobRestartPlan(row)!;
    expect(matchesRestartPlan(row, row, plan)).toBe(true);
    expect(matchesRestartPlan(row, { ...row, scheduledForUtc: '2026-07-26T00:01:00Z' }, plan)).toBe(false);
    expect(matchesRestartPlan(row, { ...row, chainRootId: 'other' }, plan)).toBe(false);
    expect(matchesRestartPlan(row, row, { start: 2, ids: ['c', 'b'] })).toBe(false);
    expect(matchesRestartPlan(row, chain('succeeded', 'succeeded', 'failed'), plan)).toBe(false);
  });
});
