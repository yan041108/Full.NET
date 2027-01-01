import type { HostJobExecution } from '@fullnet/client-contracts';

export interface JobRestartPlan {
  start: number;
  ids: string[];
}

/** 派发前失败没有合法的链快照，单独重跑首步会绕过原计划的后续校验。 */
export function isDispatchFailure(row: HostJobExecution): boolean {
  return row.status === 'failed' && !!row.jobScheduleId && !row.chainRootId && row.attemptCount === 0;
}

/** 只重跑能确定的中止点及其后尚未入队的步骤，绝不从当前选中的成功步骤推算起点。 */
export function jobRestartPlan(row: HostJobExecution): JobRestartPlan | undefined {
  if (!row.chainRootId) {
    if (isDispatchFailure(row) || (row.status !== 'failed' && row.status !== 'cancelled')) return;
    return { start: 1, ids: [row.jobDefinitionId] };
  }
  const steps = row.chainSteps;
  if (!steps || steps.length !== row.chainLength) return;
  const index = steps.findIndex(step => step.status === 'failed' || step.status === 'cancelled' || step.status === 'skipped');
  if (index < 0 || steps.slice(0, index).some(step => step.status !== 'succeeded' && step.status !== 'unavailable')) return;
  const first = steps[index]!;
  // 前一步成功、但后继定义失效时，后继从未入队。缺少前驱证据时不猜测中止位置。
  if (first.status === 'skipped' && steps[index - 1]?.status !== 'succeeded') return;
  if (steps.slice(index + 1).some(step => step.status !== 'skipped')) return;
  return { start: index + 1, ids: steps.slice(index).map(step => step.jobDefinitionId) };
}

/** 确认框打开期间可能发生历史清理。重新核对同一次执行、触发时间和操作者确认的完整顺序。 */
export function matchesRestartPlan(source: HostJobExecution, fresh: HostJobExecution, plan: JobRestartPlan): boolean {
  const actual = jobRestartPlan(fresh);
  return source.id === fresh.id && source.jobDefinitionId === fresh.jobDefinitionId &&
    source.chainRootId === fresh.chainRootId && source.chainStep === fresh.chainStep &&
    source.jobScheduleId === fresh.jobScheduleId && source.scheduledForUtc === fresh.scheduledForUtc &&
    source.status === fresh.status && actual?.start === plan.start && actual.ids.length === plan.ids.length &&
    actual.ids.every((id, index) => id === plan.ids[index]);
}

/** 列表先筛选可重跑状态，任务链起点仍须读取执行详情。 */
export function isBatchRestartCandidate(row: HostJobExecution): boolean {
  return (row.status === 'failed' || row.status === 'cancelled') && !isDispatchFailure(row);
}

/** 后继从未入队时，服务端使用成功前驱的快照恢复该后继。 */
export function restartSourceId(row: HostJobExecution, plan: JobRestartPlan): string | undefined {
  if (!row.chainRootId) return row.id;
  const point = row.chainSteps?.[plan.start - 1];
  return (point?.status === 'skipped' ? row.chainSteps?.[plan.start - 2]?.executionId : point?.executionId) ?? undefined;
}

export function matchesRestartResult(source: HostJobExecution, plan: JobRestartPlan, result: HostJobExecution): boolean {
  return result.id !== source.id && result.id !== source.chainRootId &&
    result.jobDefinitionId === plan.ids[0] && result.triggerKind === 'manual' && result.jobScheduleId === null &&
    (plan.ids.length > 1 ? result.chainRootId === result.id && result.chainLength === plan.ids.length : !result.chainRootId);
}

export const maxBatchRestart = 20;

export interface BatchRestartResult {
  source: HostJobExecution;
  label: string;
  outcome: 'submitted' | 'failed' | 'unknown' | 'skipped';
  created?: HostJobExecution;
}
