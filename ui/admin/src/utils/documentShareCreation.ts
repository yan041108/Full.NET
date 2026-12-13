import { isGuid, type HostDocumentItemResponse } from '@fullnet/client-contracts';

export const maxShareDocuments = 50;
export const nonNilGuid = (id: string) => isGuid(id) && id !== '00000000-0000-0000-0000-000000000000';

/** 候选只检查文档状态，最终分享权限和当前版本由服务端在事务内确认。 */
export function isShareCandidate(item: HostDocumentItemResponse): boolean {
  return nonNilGuid(item.id) && item.status === 1 && item.deletedAtUtc === null
    && !!item.currentVersion && nonNilGuid(item.currentVersion.id);
}

/** 公开访问页会去除首尾空白，创建时明确拒绝，避免悄悄改变口令或取消保护。 */
export function validSharePassword(value: string | null | undefined): boolean {
  return value == null || (typeof value === 'string' && value.length >= 8 && value.length <= 128 && value === value.trim());
}
