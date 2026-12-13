import { isGuid, type CreateHostDocumentPreviewTaskRequest, type HostDocumentPreviewTaskResponse } from '@fullnet/client-contracts';

const concreteId = (id: unknown): id is string => isGuid(id) && id !== '00000000-0000-0000-0000-000000000000';

/** 服务端并发版本是正整数，超过安全范围时无法原样携带它执行取消。 */
export const validPreviewRevision = (version: number) => Number.isSafeInteger(version) && version > 0;

/** 请求省略版本时由服务端锁定当前文件。新建回执必须指向实际版本，明确指定的历史版本不能替换。 */
export function matchesCreatedPreview(task: HostDocumentPreviewTaskResponse, target: CreateHostDocumentPreviewTaskRequest): boolean {
  return concreteId(task.id) && concreteId(task.sourceFileId) && concreteId(task.versionId)
    && validPreviewRevision(task.version)
    && task.documentItemId.toLowerCase() === target.documentItemId.toLowerCase()
    && (target.versionId == null || task.versionId.toLowerCase() === target.versionId.toLowerCase());
}
