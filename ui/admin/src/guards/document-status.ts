import { HOST_DOCUMENT_STATUSES as status, isGuid, type HostDocumentItemResponse } from '@fullnet/client-contracts';
import { sameDocumentVersion } from '../api/document-version-state';

const transitions = {
  publish: [status.Draft, status.Published],
  archive: [status.Published, status.Archived],
  unarchive: [status.Archived, status.Draft]
} as const;
export type DocumentStatusAction = keyof typeof transitions;

/** 页面与适配器共用前置条件，过期行和直接调用都不能跳过状态顺序。 */
export function canChangeDocumentStatus(item: HostDocumentItemResponse, action: DocumentStatusAction): boolean {
  return Object.hasOwn(transitions, action) && item.status === transitions[action][0]
    && isGuid(item.id) && item.id !== '00000000-0000-0000-0000-000000000000'
    && item.deletedAtUtc === null && item.deletedByUserId === null
    && Number.isSafeInteger(item.version) && item.version > 0 && item.version < Number.MAX_SAFE_INTEGER
    && (action !== 'publish' || item.currentVersion !== null);
}

/** 状态命令在同一事务内只推进一次修订，不会替换当前文件。 */
export function matchesDocumentStatusChange(item: HostDocumentItemResponse, action: DocumentStatusAction, updated: HostDocumentItemResponse): boolean {
  return item.id.toLowerCase() === updated.id.toLowerCase() && updated.status === transitions[action][1]
    && updated.version === item.version + 1 && updated.deletedAtUtc === null && updated.deletedByUserId === null
    && sameDocumentVersion(item.currentVersion, updated.currentVersion);
}
