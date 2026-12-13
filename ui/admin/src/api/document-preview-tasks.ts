import {
  documentHostGetPreviewCapabilities,
  documentHostCancelPreviewTask,
  documentHostRetryPreviewTask,
  type DocumentPreviewCapabilities,
  documentHostCreateDocumentPreviewTask,
  documentHostDownloadDocumentPreviewTaskContent,
  documentHostGetDocumentPreviewTask,
  documentHostListDocumentPreviewTasks,
  isCreateHostDocumentPreviewTaskRequest,
  isHostDocumentPreviewTaskPage,
  isHostDocumentPreviewTaskResponse,
  type CreateHostDocumentPreviewTaskRequest,
  type DocumentPreviewTaskListQuery,
  type HostDocumentPreviewTaskPage,
  type HostDocumentPreviewTaskResponse
} from '@fullnet/client-contracts';
import { http } from './http';
import { openDocumentBlob } from './host-document-items';
import { matchesCreatedPreview, validPreviewRevision } from '../tasks/documentPreviewTaskState';

/** 分页查询 Office 预览转换任务。 */
export async function listDocumentPreviewTasks(
  query: DocumentPreviewTaskListQuery = {},
  signal?: AbortSignal
): Promise<HostDocumentPreviewTaskPage> {
  const { page = 1, pageSize = 20, documentItemId } = query;
  const statusKey = query.statusKey?.trim() || undefined;
  const value = await documentHostListDocumentPreviewTasks(
    http,
    {
      page,
      pageSize,
      documentItemId,
      statusKey
    },
    signal
  );
  if (!isHostDocumentPreviewTaskPage(value) || value.page !== page || value.pageSize !== pageSize
    || new Set(value.items.map(row => row.id.toLowerCase())).size !== value.items.length
    || value.items.some(row => !validPreviewRevision(row.version) || row.id === '00000000-0000-0000-0000-000000000000'
      || statusKey !== undefined && row.statusKey !== statusKey || documentItemId !== undefined && row.documentItemId.toLowerCase() !== documentItemId.toLowerCase())) {
    throw new Error('client.invalid_document_preview_task_page');
  }
  return value;
}

/** 创建 Office 预览转换任务。 */
export async function createDocumentPreviewTask(
  req: CreateHostDocumentPreviewTaskRequest,
  signal?: AbortSignal
): Promise<HostDocumentPreviewTaskResponse> {
  // 发送与响应复核共用固定副本，不能在等待期间借用调用方后改的文档或版本。
  const snapshot = { ...req, versionId: req.versionId ?? null };
  if (!isCreateHostDocumentPreviewTaskRequest(snapshot) || snapshot.documentItemId === '00000000-0000-0000-0000-000000000000' || snapshot.versionId === '00000000-0000-0000-0000-000000000000') {
    throw new Error('client.invalid_create_document_preview_task_request');
  }
  const value = await documentHostCreateDocumentPreviewTask(http, {
    body: snapshot
  }, signal, { retryUnauthorized: false });
  if (!isHostDocumentPreviewTaskResponse(value)) {
    throw new Error('client.invalid_document_preview_task');
  }
  if (!matchesCreatedPreview(value, snapshot))
    throw new Error('client.invalid_document_preview_task_identity');
  return value;
}

/** 读取单条预览转换任务详情。 */
export async function getDocumentPreviewTask(
  taskId: string,
  signal?: AbortSignal
): Promise<HostDocumentPreviewTaskResponse> {
  const value = await documentHostGetDocumentPreviewTask(http, { taskId }, signal);
  if (!isHostDocumentPreviewTaskResponse(value)) {
    throw new Error('client.invalid_document_preview_task');
  }
  if (!validPreviewRevision(value.version) || value.id.toLowerCase() !== taskId.toLowerCase()) throw new Error('client.invalid_document_preview_task_identity');
  return value;
}

/** 下载并打开已成功转换的 PDF 预览内容。 */
export async function openDocumentPreviewTaskContent(
  taskId: string,
  signal?: AbortSignal
): Promise<void> {
  const blob = await documentHostDownloadDocumentPreviewTaskContent(http, { taskId }, signal);
  if (signal?.aborted) return;
  openDocumentBlob(blob);
}

export type {
  CreateHostDocumentPreviewTaskRequest,
  HostDocumentPreviewTaskPage,
  HostDocumentPreviewTaskResponse
};

/** 能力来自服务端，未知或请求失败时页面不开放转换入口。 */
export function getDocumentPreviewCapabilities(signal?: AbortSignal): Promise<DocumentPreviewCapabilities> {
  return documentHostGetPreviewCapabilities(http, {}, signal, { retryUnauthorized: false, skipAuthentication: true });
}
/** 取消携带页面读取的版本，避免误取消并发完成任务。 */
export async function cancelDocumentPreviewTask(task: HostDocumentPreviewTaskResponse, signal?: AbortSignal): Promise<HostDocumentPreviewTaskResponse> {
  const { id, version, statusKey } = task;
  const expectedVersion = statusKey === 'cancelled' ? version : version + 1;
  if (!validPreviewRevision(version) || !validPreviewRevision(expectedVersion)) throw new Error('client.invalid_document_preview_task');
  const value = await documentHostCancelPreviewTask(http, { taskId: id, body: { version } }, signal, { retryUnauthorized: false });
  if (!isHostDocumentPreviewTaskResponse(value) || value.id.toLowerCase() !== id.toLowerCase()
    || value.statusKey !== 'cancelled' || value.version !== expectedVersion)
    throw new Error('client.invalid_document_preview_task');
  return value;
}
/** 人工重试产生新任务与新上传身份。 */
export async function retryDocumentPreviewTask(taskId: string, signal?: AbortSignal): Promise<HostDocumentPreviewTaskResponse> {
  const value = await documentHostRetryPreviewTask(http, { taskId }, signal, { retryUnauthorized: false });
  if (!isHostDocumentPreviewTaskResponse(value) || value.id.toLowerCase() === taskId.toLowerCase()) throw new Error('client.invalid_document_preview_task');
  return value;
}
