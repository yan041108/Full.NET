import { workflowConfirmSubprocessStart, workflowListMySubprocessStarts,
  type WorkflowPendingStart, type WorkflowPendingStartPage } from '@fullnet/client-contracts';
import { workflowFormIdValid, workflowFormRevisionValid } from '../guards/workflow-form-guards';
import { validWorkflowInstance } from '../guards/workflow-instance-guards';
import { http } from './http';
import { readWorkflowAssigneeSelections, type WorkflowAssigneeSelections } from './workflow-starter-selections';

const invalid = (): never => { throw Error('client.invalid_workflow_pending_start'); };
function validItem(item: WorkflowPendingStart): boolean {
  return [item.itemId, item.callId, item.parentInstanceId, item.definitionVersionId].every(workflowFormIdValid) &&
    workflowFormRevisionValid(item.revision) && Number.isSafeInteger(item.sequenceNo) && item.sequenceNo > 0 &&
    !!item.nodeKey && !!item.nodeName.trim() && Number.isFinite(Date.parse(item.createdAtUtc));
}

/** 每次从当前会话获取服务端授权的待发起项，不缓存跨租户结果。 */
export async function listPendingStarts(page: number, signal: AbortSignal): Promise<WorkflowPendingStartPage> {
  if (!Number.isSafeInteger(page) || page < 1 || page > 1000000) return invalid();
  const result = await workflowListMySubprocessStarts(http, { page }, signal);
  if (result.page !== page || result.items.length > 20 || !result.items.every(validItem) ||
      new Set(result.items.map(item => item.itemId.toLowerCase())).size !== result.items.length) return invalid();
  return result;
}

/** 只确认服务端固定的那一项，不能从列表或选人组件透传表单或发起人。 */
export async function confirmPendingStart(item: WorkflowPendingStart, selections: WorkflowAssigneeSelections, signal: AbortSignal) {
  if (!validItem(item)) return invalid();
  const result = await workflowConfirmSubprocessStart(http, { itemId: item.itemId, body: {
    parentInstanceId: item.parentInstanceId, callId: item.callId, definitionVersionId: item.definitionVersionId,
    expectedRevision: item.revision, assigneeSelections: readWorkflowAssigneeSelections(selections)
  } }, signal);
  if (!validWorkflowInstance(result) || result.definitionVersionId !== item.definitionVersionId ||
      result.businessType !== 'workflow.child' || result.businessId !== item.itemId) return invalid();
  return result;
}
