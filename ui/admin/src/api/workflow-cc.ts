import {
  workflowGetMyCcDetail,
  type WorkflowCcDetailResponse,
  workflowListMyCc,
  workflowMarkCcRead,
  type WorkflowCcReadResponse,
  type WorkflowCcResponse
} from '@fullnet/client-contracts';
import { http } from './http';
import { workflowFormIdValid } from '../guards/workflow-form-guards';
import { validWorkflowCc, validWorkflowCcDetail, validWorkflowCcList, validWorkflowCcReceipt } from '../guards/workflow-cc-guards';

/** 查询当前用户的有界工作流抄送列表。 */
export async function listMyWorkflowCc(
  signal?: AbortSignal, page = 1, instanceId?: string
): Promise<WorkflowCcResponse[]> {
  const result = await workflowListMyCc(http, { ...(page !== 1 ? { page } : {}), ...(instanceId ? { instanceId } : {}) }, signal);
  if (!validWorkflowCcList(result)) throw Error('client.invalid_workflow_cc_list');
  return result;
}

/** 详情只按已授权的列表记录读取，不回退到通用实例表单。 */
export async function getMyWorkflowCcDetail(row: WorkflowCcResponse, signal?: AbortSignal): Promise<WorkflowCcDetailResponse> {
  if (!validWorkflowCc(row)) throw Error('client.invalid_workflow_cc');
  const result = await workflowGetMyCcDetail(http, { ccId: row.id }, signal);
  if (!validWorkflowCcDetail(result, row)) throw Error('client.invalid_workflow_cc_detail');
  return result;
}

/** 幂等标记当前用户自己的单条工作流抄送为已读。 */
export async function markWorkflowCcRead(
  ccId: string,
  signal?: AbortSignal
): Promise<WorkflowCcReadResponse> {
  if (!workflowFormIdValid(ccId)) throw Error('client.invalid_workflow_cc_id');
  const result = await workflowMarkCcRead(http, { ccId }, signal);
  if (!validWorkflowCcReceipt(result, ccId)) throw Error('client.invalid_workflow_cc_receipt');
  return result;
}

export type { WorkflowCcDetailResponse, WorkflowCcReadResponse, WorkflowCcResponse };
