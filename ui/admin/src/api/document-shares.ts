import {
  documentHostBatchCreateDocumentShares,
  documentHostCreateDocumentShare,
  documentHostListDocumentShares,
  documentHostUpdateDocumentShareStatus,
  documentPublicAccessDocumentShare,
  documentPublicContentDocumentShare,
  documentPublicContentDocumentSharePreviewTask,
  documentPublicCreateDocumentSharePreviewTask,
  documentPublicGetDocumentSharePreviewTask,
  isAccessHostDocumentShareRequest,
  isCreateHostDocumentShareRequest,
  isHostDocumentShareAccessResponse,
  isHostDocumentSharePage,
  isHostDocumentShareResponse,
  isUpdateHostDocumentShareStatusRequest,
  type AccessHostDocumentShareRequest,
  type BatchCreateHostDocumentSharesRequest,
  type BatchCreateHostDocumentSharesResponse,
  type CreateHostDocumentShareRequest,
  type HostDocumentShareAccessResponse,
  type HostDocumentSharePage,
  type HostDocumentShareResponse,
  type HostDocumentPreviewTaskResponse,
  type UpdateHostDocumentShareStatusRequest
} from '@fullnet/client-contracts';
import { maxShareDocuments, nonNilGuid, validSharePassword } from '../utils/documentShareCreation';
import { http } from './http';

export type {
  BatchCreateHostDocumentShareItem,
  BatchCreateHostDocumentSharesRequest,
  BatchCreateHostDocumentSharesResponse
} from '@fullnet/client-contracts';

export interface DocumentShareListFilters {
  readonly isEnabled?: boolean;
  readonly shareCode?: string;
  readonly documentId?: string;
  readonly expiredOnly?: boolean;
  readonly activeOnly?: boolean;
  readonly minAccessCount?: number;
  readonly maxAccessCount?: number;
  readonly sortBy?: string;
  readonly sortDir?: 'asc' | 'desc';
}

/** 分页查询文档分享列表，并对响应页做失败关闭校验。 */
export async function listDocumentShares(
  page = 1,
  pageSize = 20,
  filters: DocumentShareListFilters = {},
  signal?: AbortSignal
): Promise<HostDocumentSharePage> {
  const value = await documentHostListDocumentShares(
    http,
    {
      page,
      pageSize,
      isEnabled: filters.isEnabled,
      shareCode: filters.shareCode?.trim() || undefined,
      documentId: filters.documentId?.trim() || undefined,
      expiredOnly: filters.expiredOnly || undefined,
      activeOnly: filters.activeOnly || undefined,
      minAccessCount: filters.minAccessCount,
      maxAccessCount: filters.maxAccessCount,
      sortBy: filters.sortBy,
      sortDir: filters.sortDir
    },
    signal
  );
  if (!isHostDocumentSharePage(value)) {
    throw new Error('client.invalid_document_share_page');
  }
  return value;
}

type SharePolicy = Omit<CreateHostDocumentShareRequest, 'documentId'>;

function validPolicy({ requestKey, validDays, password, maxAccessCount }: SharePolicy): boolean {
  return nonNilGuid(requestKey) && Number.isInteger(validDays) && validDays >= 1 && validDays <= 365 && validSharePassword(password)
    && (maxAccessCount == null || (Number.isInteger(maxAccessCount) && maxAccessCount > 0 && maxAccessCount <= 2147483647));
}

/** 原请求重放也必须满足初始修订和访问策略都吻合的回执才可交付链接。 */
function matchesCreation(share: HostDocumentShareResponse, policy: SharePolicy): boolean {
  return nonNilGuid(share.id) && !!share.shareCode.trim() && share.version === 1 && share.isEnabled && share.accessCount === 0
    && share.hasPassword === !!policy.password && share.maxAccessCount === (policy.maxAccessCount ?? null)
    && Date.parse(share.expireTime) - Date.parse(share.createdAtUtc) === policy.validDays * 86400000;
}

/** 创建文档分享；请求与响应都必须通过运行时契约校验。 */
export async function createDocumentShare(
  req: CreateHostDocumentShareRequest,
  signal?: AbortSignal
): Promise<HostDocumentShareResponse> {
  const snapshot = { ...req };
  if (!isCreateHostDocumentShareRequest(snapshot) || !nonNilGuid(snapshot.documentId) || !validPolicy(snapshot)) {
    throw new Error('client.invalid_create_document_share_request');
  }
  const value = await documentHostCreateDocumentShare(http, { body: snapshot }, signal, { retryUnauthorized: false });
  if (!isHostDocumentShareResponse(value)) {
    throw new Error('client.invalid_document_share');
  }
  if (value.documentId.toLowerCase() !== snapshot.documentId.toLowerCase() || !matchesCreation(value, snapshot))
    throw new Error('client.invalid_document_share_identity');
  return value;
}

/** 更新文档分享状态，例如启用、停用或过期。 */
export async function updateDocumentShareStatus(
  id: string,
  req: UpdateHostDocumentShareStatusRequest,
  signal?: AbortSignal
): Promise<HostDocumentShareResponse> {
  // 状态与修订同时冻结，响应必须对应原写入；服务端同一事务内将修订递增一次。
  const snapshot = { ...req };
  if (!isUpdateHostDocumentShareStatusRequest(snapshot)) {
    throw new Error('client.invalid_update_document_share_status_request');
  }
  const value = await documentHostUpdateDocumentShareStatus(
    http,
    { id, body: snapshot },
    signal
  );
  if (!isHostDocumentShareResponse(value)) {
    throw new Error('client.invalid_document_share');
  }
  if (value.id.toLowerCase() !== id.toLowerCase() || value.isEnabled !== snapshot.isEnabled || value.version !== snapshot.version + 1)
    throw new Error('client.invalid_document_share_identity');
  return value;
}

/** 批量创建文档分享；逐文档返回成功或失败原因。 */
export async function batchCreateDocumentShares(
  req: BatchCreateHostDocumentSharesRequest,
  signal?: AbortSignal
): Promise<BatchCreateHostDocumentSharesResponse> {
  // 每份文档仅允许一个结果，允许乱序及 UUID 大小写差异。
  if (!Array.isArray(req.documentIds) || !req.documentIds.length || req.documentIds.length > maxShareDocuments
    || !req.documentIds.every(nonNilGuid) || !validPolicy(req)) throw new Error('client.invalid_create_document_share_request');
  const documentIds = [...req.documentIds];
  const remaining = new Set(documentIds.map(id => id.toLowerCase()));
  if (remaining.size !== documentIds.length) throw new Error('client.invalid_create_document_share_request');
  const snapshot = { ...req, documentIds };
  const value = await documentHostBatchCreateDocumentShares(http, { body: snapshot }, signal, { retryUnauthorized: false });
  const shareIds = new Set<string>();
  const codes = new Set<string>();
  let succeeded = 0;
  if (value.results.length !== documentIds.length) throw new Error('client.invalid_document_share_batch');
  for (const item of value.results) {
    const key = item.documentId.toLowerCase();
    if (!remaining.delete(key)) throw new Error('client.invalid_document_share_batch');
    if (!item.succeeded) {
      if (item.share !== null || !item.errorCode?.trim()) throw new Error('client.invalid_document_share_batch');
      continue;
    }
    const share = item.share;
    if (item.errorCode !== null || !isHostDocumentShareResponse(share) || share.documentId.toLowerCase() !== key
      || !matchesCreation(share, snapshot) || shareIds.has(share.id.toLowerCase()) || codes.has(share.shareCode))
      throw new Error('client.invalid_document_share_batch');
    shareIds.add(share.id.toLowerCase());
    codes.add(share.shareCode);
    succeeded++;
  }
  if (succeeded !== value.succeededCount) throw new Error('client.invalid_document_share_batch');
  return value;
}

/** 公开请求仅携带本次操作的口令、幂等键或匿名分享凭据。 */
function publicShareInput(shareCode: string, req: AccessHostDocumentShareRequest) {
  const code = shareCode.trim();
  if (!code) throw new Error('client.invalid_public_document_share_code');
  if (!isAccessHostDocumentShareRequest(req)) throw new Error('client.invalid_access_document_share_request');
  const { password, requestKey, previewGrant, accessTypeKey } = req;
  return { shareCode: code, body: { password, requestKey, previewGrant, accessTypeKey } };
}
function checkPublicPreviewTask(task: Omit<HostDocumentPreviewTaskResponse, 'outputAvailabilityKey'> & { outputAvailabilityKey?: unknown }): asserts task is HostDocumentPreviewTaskResponse {
  if (task.outputAvailabilityKey != null
    || !nonNilGuid(task.id) || !nonNilGuid(task.documentItemId) || !nonNilGuid(task.sourceFileId)
    || task.versionId === null || !nonNilGuid(task.versionId) || !Number.isSafeInteger(task.version) || task.version < 1)
    throw new Error('client.invalid_document_preview_task_identity');
}
/** 通过分享码访问文档分享，可附带访问密码等公开访问参数。 */
export async function accessDocumentShareByCode(
  shareCode: string,
  req: AccessHostDocumentShareRequest = {},
  signal?: AbortSignal
): Promise<HostDocumentShareAccessResponse> {
  const input = publicShareInput(shareCode, req);
  const value = await documentPublicAccessDocumentShare(
    http,
    input,
    signal,
    { retryUnauthorized: false, skipAuthentication: true }
  );
  if (!isHostDocumentShareAccessResponse(value) || value.shareCode !== input.shareCode || !nonNilGuid(value.shareId) || !nonNilGuid(value.documentId)
    || !Number.isSafeInteger(value.fileSizeBytes) || value.fileSizeBytes < 0 || !Number.isSafeInteger(value.accessCountRemaining) || value.accessCountRemaining < 0) {
    throw new Error('client.invalid_document_share_access');
  }
  return value;
}

/** 使用匿名分享凭据读取会话绑定的文件。 */
export async function loadDocumentShareContentByCode(
  shareCode: string,
  req: AccessHostDocumentShareRequest = {},
  signal?: AbortSignal
): Promise<Blob> {
  const input = publicShareInput(shareCode, req);
  return documentPublicContentDocumentShare(
    http,
    input,
    signal,
    { retryUnauthorized: false, skipAuthentication: true }
  );
}

const publicShareOptions = { retryUnauthorized: false, skipAuthentication: true };

/** 匿名分享：提交 Office 预览转换任务。 */
export async function createDocumentSharePreviewTaskByCode(
  shareCode: string,
  req: AccessHostDocumentShareRequest = {},
  signal?: AbortSignal
): Promise<HostDocumentPreviewTaskResponse> {
  const input = publicShareInput(shareCode, req);
  const value = await documentPublicCreateDocumentSharePreviewTask(
    http,
    input,
    signal,
    publicShareOptions
  );
  checkPublicPreviewTask(value); return value;
}

/** 匿名分享：查询预览任务状态。 */
export async function getDocumentSharePreviewTaskByCode(
  shareCode: string,
  taskId: string,
  req: AccessHostDocumentShareRequest = {},
  signal?: AbortSignal
): Promise<HostDocumentPreviewTaskResponse> {
  const input = publicShareInput(shareCode, req); if (!nonNilGuid(taskId)) throw new Error('client.invalid_document_preview_task_identity');
  const value = await documentPublicGetDocumentSharePreviewTask(
    http,
    { ...input, taskId },
    signal,
    publicShareOptions
  );
  // 生成操作验证响应结构；公开轮询还必须拒绝另一个任务的合法响应。
  checkPublicPreviewTask(value); if (value.id.toLowerCase() !== taskId.toLowerCase()) throw new Error('client.invalid_document_preview_task_identity');
  return value;
}

/** 匿名分享：读取已完成的预览任务输出（通常为 PDF）。 */
export async function loadDocumentSharePreviewTaskContentByCode(
  shareCode: string,
  taskId: string,
  req: AccessHostDocumentShareRequest = {},
  signal?: AbortSignal
): Promise<Blob> {
  const input = publicShareInput(shareCode, req); if (!nonNilGuid(taskId)) throw new Error('client.invalid_document_preview_task_identity');
  return documentPublicContentDocumentSharePreviewTask(
    http,
    { ...input, taskId },
    signal,
    publicShareOptions
  );
}

/** 导出分享页所需的请求、分页与公开访问模型，避免管理端和公开访问流程契约漂移。 */
export type {
  AccessHostDocumentShareRequest,
  CreateHostDocumentShareRequest,
  HostDocumentShareAccessResponse,
  HostDocumentSharePage,
  HostDocumentShareResponse,
  UpdateHostDocumentShareStatusRequest
};
