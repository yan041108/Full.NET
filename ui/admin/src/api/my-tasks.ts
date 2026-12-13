import { isCursorPage, isImportExportTaskResponse, isReportingExportTask, isAiAgentRunResponse,
  importExportListMyImportTasks, reportingListMyExportTasks, aiListMyAgentRuns,
  type AiAgentRunResponse, type CursorPage, type ImportExportTaskResponse, type ReportingExportTask } from '@fullnet/client-contracts';
import { http } from './http';

/** 只接收本次筛选的有界摘要，拒绝重复行与未前进的游标。 */
function validPage(page: CursorPage<{ id: string; statusKey: string }>, cursor?: string, statusKey?: string) {
  return page.items.length <= 20 && (!page.nextCursor || page.nextCursor !== cursor)
    && new Set(page.items.map(row => row.id.toLowerCase())).size === page.items.length
    && page.items.every(row => row.id !== '00000000-0000-0000-0000-000000000000' && (!statusKey || row.statusKey === statusKey));
}

/** 身份来自服务器，查询不接受用户或租户覆盖参数。 */
export async function listMyImportTasks(cursor?: string, statusKey?: string, signal?: AbortSignal): Promise<CursorPage<ImportExportTaskResponse>> {
  const value = await importExportListMyImportTasks(http, { pageSize: 20, cursor, statusKey }, signal);
  if (!isCursorPage(value, isImportExportTaskResponse) || !validPage(value, cursor, statusKey)
    || value.items.some(row => !Number.isSafeInteger(row.version) || row.version < 1)) throw new Error('client.invalid_my_import_tasks');
  return value;
}
export async function listMyReportingTasks(cursor?: string, statusKey?: string, signal?: AbortSignal): Promise<CursorPage<ReportingExportTask>> {
  const value = await reportingListMyExportTasks(http, { pageSize: 20, cursor, statusKey }, signal);
  if (!isCursorPage(value, isReportingExportTask) || !validPage(value, cursor, statusKey)) throw new Error('client.invalid_my_reporting_tasks');
  return value;
}
/** 服务端仅返回当前租户本人摘要；列表不触发模型调用或事件流。 */
export async function listMyAgentRuns(cursor?: string, statusKey?: string, signal?: AbortSignal): Promise<CursorPage<AiAgentRunResponse>> {
  const value = await aiListMyAgentRuns(http, { pageSize: 20, cursor, statusKey }, signal);
  if (!isCursorPage(value, isAiAgentRunResponse) || !validPage(value, cursor, statusKey)) throw new Error('client.invalid_my_agent_runs');
  return value;
}
