import { isGuid, type HostDocumentItemResponse, type HostDocumentVersionResponse } from '@fullnet/client-contracts';

const sameId = (left: string, right: string) => left.toLowerCase() === right.toLowerCase();
const validId = (value: unknown): value is string => isGuid(value) && value !== '00000000-0000-0000-0000-000000000000';

/** 首次上传在事务内返回刚写入的版本。重放会重读当前文档，实际追加的版本此时可能已是历史版本。 */
export function matchesUploadedVersion(result: HostDocumentItemResponse, itemId: string, file: File, retry: boolean):
  result is HostDocumentItemResponse & { appliedVersionId: string; currentVersion: HostDocumentVersionResponse } {
  const current = result.currentVersion;
  if (!sameId(result.id, itemId) || !validId(result.appliedVersionId) || result.deletedAtUtc !== null || result.deletedByUserId !== null
    || !Number.isSafeInteger(result.version) || result.version < 1 || !current || !validId(current.id) || !validId(current.fileId)
    || !Number.isSafeInteger(current.versionNumber) || current.versionNumber < 1) return false;
  return sameId(current.id, result.appliedVersionId) ? current.sizeBytes === file.size : retry;
}

/** 同一历史版本不能换用其他文件。仅比较不可变字段，描述和显示格式不参与身份判断。 */
export function sameDocumentVersion(left: HostDocumentVersionResponse | null, right: HostDocumentVersionResponse | null): boolean {
  return left === null || right === null ? left === right
    : sameId(left.id, right.id) && left.versionNumber === right.versionNumber && sameId(left.fileId, right.fileId)
      && left.sizeBytes === right.sizeBytes && left.contentHash === right.contentHash;
}

/** 回滚在事务内返回，手动删除则在提交后重新读取文档，可能已包含后续写入。 */
export function matchesVersionChange(kind: 'rollback' | 'delete', result: HostDocumentItemResponse,
  itemId: string, revision: number, versionId: string): boolean {
  if (!sameId(result.id, itemId) || !Number.isSafeInteger(result.version) || result.version <= revision || !result.currentVersion) return false;
  const selected = sameId(result.currentVersion.id, versionId);
  return kind === 'rollback' ? selected && result.version === revision + 1 : !selected;
}
