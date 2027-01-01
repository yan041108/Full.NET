import type { HostJobExecution } from '@fullnet/client-contracts';

/** 提交回执保持原样。查询到的最终状态不代表本次取消请求一定成功。 */
export interface CancellationResult {
  outcome: 'cancelled' | 'cancelling' | 'failed' | 'unknown' | 'skipped';
  code?: string;
  check?: {
    status: HostJobExecution['status'] | 'missing' | 'unavailable';
    at: number;
  };
}

export interface CancellationReceipt {
  completedAt: number;
  results: CancellationResult[];
}

export function needsCancellationCheck(item: CancellationResult): boolean {
  if (item.outcome === 'cancelled' || item.outcome === 'skipped') return false;
  const status = item.check?.status;
  return !status || status === 'pending' || status === 'running' || status === 'cancelling' || status === 'unavailable';
}

/** 核对原执行及所属任务和计划，不能用队列中相邻的执行或链内其他步骤代替。 */
export function matchesCancellation(row: HostJobExecution, response: HostJobExecution): boolean {
  return row.id.toLowerCase() === response.id.toLowerCase()
    && row.jobDefinitionId.toLowerCase() === response.jobDefinitionId.toLowerCase()
    && row.jobScheduleId === response.jobScheduleId
    && (row.chainRootId ?? null) === (response.chainRootId ?? null)
    && (row.chainStep ?? null) === (response.chainStep ?? null);
}
