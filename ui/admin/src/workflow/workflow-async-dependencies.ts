import { requiredDesignerPredecessors } from './workflow-designer-graph';
import type { WorkflowVue3Node } from './workflow-vue3-adapter';

export function workflowAsyncDependencyCandidates(root: WorkflowVue3Node, consumer: string): WorkflowVue3Node[] {
  return requiredDesignerPredecessors(root, consumer, [11]);
}
