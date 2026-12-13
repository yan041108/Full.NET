import type { ImportExportTaskDetailResponse, ImportExportTaskResponse } from '@fullnet/client-contracts';
import { matchesImportColumns } from '../api/import-profiles';

export type FrozenTask = Pick<ImportExportTaskDetailResponse,
  'id' | 'tenantId' | 'schemaKey' | 'worksheetKey' | 'sourceFileId' | 'requestedByUserId' | 'version' | 'columnMappings'>;

/** 未确认写入只保留核对所需字段，不复制预览行。 */
export function frozenTask(task: ImportExportTaskDetailResponse): FrozenTask {
  const { id, tenantId, schemaKey, worksheetKey, sourceFileId, requestedByUserId, version, columnMappings } = task;
  return { id, tenantId, schemaKey, worksheetKey, sourceFileId, requestedByUserId, version, columnMappings };
}

export function sameTaskIdentity(left: FrozenTask, right: FrozenTask): boolean {
  return left.id.toLowerCase() === right.id.toLowerCase() && left.tenantId.toLowerCase() === right.tenantId.toLowerCase()
    && left.schemaKey === right.schemaKey && left.worksheetKey === right.worksheetKey
    && left.sourceFileId.toLowerCase() === right.sourceFileId.toLowerCase()
    && left.requestedByUserId.toLowerCase() === right.requestedByUserId.toLowerCase();
}

/** 标准模板与自定义映射不能互换，服务端可以按目标列重排。 */
export function sameFrozenColumns(detail: FrozenTask, baseline?: FrozenTask): boolean {
  if (!baseline) return true;
  return matchesImportColumns(baseline.columnMappings ? { columns: baseline.columnMappings } : undefined, detail.columnMappings);
}

/** 同步执行可能直接返回终态，异步执行也可能已被领取或取消。 */
export function validImportReceipt(detail: ImportExportTaskDetailResponse, target: FrozenTask, cancel: boolean): boolean {
  return sameTaskIdentity(detail, target) && sameFrozenColumns(detail, target)
    && Number.isSafeInteger(detail.version) && detail.version > target.version
    && (cancel ? detail.statusKey === 'canceled'
      : ['queued', 'executing', 'execution_succeeded', 'execution_partial', 'execution_failed', 'canceled'].includes(detail.statusKey));
}

export function importSourceExpired(task: ImportExportTaskResponse): boolean {
  return ['expired', 'releasing', 'released'].includes(task.sourceRetention.stateKey);
}
