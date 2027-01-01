import { isFullNetProblemDetails, type HostJobDefinition } from '@fullnet/client-contracts';
import { disableHostJobDefinition, enableHostJobDefinition } from '../api/host-jobs';

export type DefinitionTarget = Pick<HostJobDefinition, 'id' | 'jobKey' | 'displayName' | 'version'>;

export interface DefinitionBatchProgress {
  total: number;
  settled: number;
  stop: boolean;
}

export interface DefinitionBatchReport {
  enabled: boolean;
  success: number;
  failed: number;
  unknown: number;
  skipped: number;
  issues: (DefinitionTarget & { outcome: 'failed' | 'unknown' | 'skipped'; code?: string })[];
}

/** 仅明确的单项冲突或记录消失允许继续。断线可能发生在写入之后，不能推断为失败或重放。 */
export async function runDefinitionBatch(
  rows: DefinitionTarget[],
  enabled: boolean,
  progress: DefinitionBatchProgress,
  signal: AbortSignal
): Promise<DefinitionBatchReport> {
  const update = enabled ? enableHostJobDefinition : disableHostJobDefinition;
  const report: DefinitionBatchReport = { enabled, success: 0, failed: 0, unknown: 0, skipped: 0, issues: [] };
  for (const row of rows) {
    signal.throwIfAborted();
    if (progress.stop) break;
    try {
      const result = await update(row.id, row.version, signal);
      signal.throwIfAborted();
      if (result.id !== row.id || result.jobKey !== row.jobKey || result.isEnabled !== enabled || result.version <= row.version) {
        report.issues.push({ ...row, outcome: 'unknown' });
        report.unknown++;
        break;
      }
      report.success++;
    } catch (error) {
      signal.throwIfAborted();
      const problem = isFullNetProblemDetails(error) ? error : undefined;
      const conflict = (problem?.status === 409 && problem.code === 'jobs.definition_concurrency_conflict')
        || (problem?.status === 404 && problem.code === 'jobs.definition_not_found');
      const outcome = conflict || (problem && [400, 401, 403, 422, 429].includes(problem.status)) ? 'failed' : 'unknown';
      const code = problem && /^[a-z][a-z0-9_.]{0,99}$/i.test(problem.code) ? problem.code : undefined;
      report.issues.push({ ...row, outcome, code });
      report[outcome]++;
      if (!conflict) break;
    } finally {
      progress.settled++;
    }
  }
  for (const row of rows.slice(progress.settled)) {
    report.issues.push({ ...row, outcome: 'skipped' });
    report.skipped++;
  }
  return report;
}
