import type { WorkflowFormField } from '@fullnet/client-contracts';
import { connectorRouteKeys, maySkipConnectorOutput, designerActivities, designerRouteTargets, requiredDesignerPredecessors } from './workflow-designer-graph';
import type { WorkflowVue3Node } from './workflow-vue3-adapter';
const uuid = /^(?!00000000-0000-0000-0000-000000000000$)[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/iu;
const object = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value);

/** 人员和部门引用只能选择已发布形状中的稳定标识选项，不把普通文本提升为身份。 */
export function workflowAssigneeReferenceFields(fields: readonly WorkflowFormField[]): readonly WorkflowFormField[] {
  return fields.filter(field => ['select', 'checkbox'].includes(field.fieldTypeKey) && object(field.constraints) && Array.isArray(field.constraints.options) &&
    field.constraints.options.length > 0 && field.constraints.options.every(value => typeof value === 'string' && uuid.test(value)) &&
    new Set(field.constraints.options.map(value => String(value).toLowerCase())).size === field.constraints.options.length);
}

/** 两类来源引用相同的必经活动，但运行时分别读取完成动作与实际待办。 */
export function isPreviousActivitySource(kind: unknown): kind is 'previous_node_actors' | 'previous_node_participants' {
  return kind === 'previous_node_actors' || kind === 'previous_node_participants';
}

/** 前序候选须支配目标；条件分支未选中也能到达目标时不能引用该分支的处理人。 */
export function workflowPreviousActorNodes(root: WorkflowVue3Node, target: string): readonly { key: string; label: string }[] {
  return requiredDesignerPredecessors(root, target, [1, 21, 18, 19, 17])
    .map(node => ({ key: node.id!, label: node.nodeName || node.id! }));
}

/** 远程人员必须由相邻同步触发器写入，动态跳转直接进入用人节点时不能保证回执来源。 */
export function connectorPersonnelKeys(root: WorkflowVue3Node, target: string): string[] {
  if (!target) return [];
  const nodes = Array.from(designerActivities(root));
  if (nodes.some(node => connectorRouteKeys(node).includes(target) || designerRouteTargets(node).some(route => route.nodeKey === target))) return [];
  const producer = nodes.find(node => Number(node.type) === 6 && node.childNode?.id === target);
  if (!producer || !object(producer.connectorPolicy) || maySkipConnectorOutput(producer.connectorPolicy) ||
      !object(producer.connectorPolicy.outputFields) ||
      !requiredDesignerPredecessors(root, target, [6]).some(node => node.id === producer.id)) return [];
  return Object.keys(producer.connectorPolicy.outputFields);
}
