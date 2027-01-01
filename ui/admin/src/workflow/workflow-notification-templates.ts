import type { NotificationTemplateParameterDefinition } from '@fullnet/client-contracts';

/** 与工作流通知目录保持一致。活动指派和待办分配是两种不同的事件。 */
export const workflowTemplateScenes = [
  'workflow.todo.assigned', 'workflow.todo.reminder', 'workflow.todo.manual_reminder', 'workflow.todo.escalation',
  'workflow.cc.assigned', 'workflow.activity.created', 'workflow.activity.assigned', 'workflow.activity.completed',
  'workflow.activity.rejected', 'workflow.instance.completed', 'workflow.instance.rejected', 'workflow.instance.cancelled'
] as const;

export type WorkflowTemplateScene = typeof workflowTemplateScenes[number];

export function workflowTemplateKey(scene: WorkflowTemplateScene, channel: string): string {
  return channel === 'inbox' ? scene : `${scene}.${channel}`;
}

/** 外发与站内信接收相同的参数。模板没有引用的字段也要声明，避免投递时被当作未知参数。 */
export function workflowParameters(scene: WorkflowTemplateScene): NotificationTemplateParameterDefinition[] {
  const text = (name: string, maxLength: number) => ({ name, typeKey: 'string', required: true, maxLength });
  const number = (name: string) => ({ name, typeKey: 'integer', required: true, maxLength: null });
  const schema: NotificationTemplateParameterDefinition[] = [
    text('instanceId', 36), text('businessType', 128), text('businessId', 256)
  ];
  if (scene.startsWith('workflow.todo.')) schema.push(text('todoId', 36));
  if (scene === 'workflow.todo.reminder') schema.push(number('reminderSequence'));
  if (scene === 'workflow.todo.manual_reminder') schema.push(text('manualRequestId', 36), number('manualSequence'));
  return schema;
}
