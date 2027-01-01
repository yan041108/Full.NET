<script setup lang="ts">
import { isPersonnelTag } from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import { isTenantSessionContext } from '../auth/tenant-session-context';
import { computed, defineAsyncComponent, nextTick, onBeforeUnmount, provide, ref, watch } from 'vue';
import type { WorkflowDefinitionDraft, WorkflowFormField } from '@fullnet/client-contracts';
import type { WorkflowRecipientCandidateResponse } from '@fullnet/client-contracts';
import { ElAlert, ElButton, ElDrawer, ElInput, ElInputNumber, ElOption, ElSelect, ElSwitch } from 'element-plus';
import { listWorkflowOrganizationUnitCandidates, listWorkflowPositionCandidates, listWorkflowRecipientCandidates, listWorkflowRoleCandidates, previewWorkflowAssignees } from '../api/workflow-definitions';
import { useAdminI18n } from '../i18n/adminI18n';
import { readWorkflowActions, workflowHumanActions, workflowTaskActions, workflowVoteActions, workflowClaimActions } from './workflow-human-actions';
import { readVotePolicy } from './workflow-vote-policy';
import { connectorPersonnelKeys, isPreviousActivitySource, workflowAssigneeReferenceFields, workflowPreviousActorNodes } from './workflow-assignee-references';
import WorkflowDurationInput from './WorkflowDurationInput.vue';
import WorkflowListenerRouteCheck from './WorkflowListenerRouteCheck.vue';
import { assertTimeoutPolicy, readAssigneeHandling, type WorkflowAssigneeHandling } from './workflow-vue3-adapter';
import WorkflowConditionEditor from './WorkflowConditionEditor.vue';
import WorkflowGatewayConnector from './WorkflowGatewayConnector.vue';
import WorkflowNextConnector from './WorkflowNextConnector.vue';
import { readWorkflowCollaboration, type WorkflowCollaborationConfiguration } from './workflow-collaboration-node';
import { readWorkflowRoutePolicy, type WorkflowRoutePolicy } from './workflow-route';
import { readWorkflowSubprocess, type WorkflowSubprocessConfiguration } from './workflow-subprocess';
import { readWorkflowBusinessCommand, type WorkflowBusinessCommandConfiguration } from './workflow-business-command';
import { configureNextConnector, readWorkflowConnector, type WorkflowConnectorConfiguration } from './workflow-connector';
import { readWorkflowFieldMutation, type WorkflowFieldMutationConfiguration } from './workflow-field-mutation';
import { readWorkflowSlaPolicy } from './workflow-sla-policy';
import { readWorkflowResultCallback } from './workflow-result-callback';
import { readFieldDefaults, staleFieldKeys, type FieldAccess } from './workflow-field-defaults';
import { readWorkflowActivityListeners, type WorkflowActivityListener } from './workflow-activity-listeners';
import { readWorkflowDelayPolicy, type WorkflowDelayPolicy } from './workflow-delay-policy';
import { readWorkflowCondition, type WorkflowConditionConfig } from './workflow-conditions';
import NodeWrap from './vendor/workflow-vue3/src/components/nodeWrap.vue';
import { copyWorkflowBranch } from './workflow-branch-copy';
import { designerActivities, requiredDesignerPredecessors } from './workflow-designer-graph';
import { workflowAsyncDependencyCandidates } from './workflow-async-dependencies';
import { removeWorkflowSelection, type WorkflowRemovalBlocker, type WorkflowRemovalTarget } from './workflow-designer-removal';
import { useStore } from './vendor/workflow-vue3/src/stores/index.js';
import type { WorkflowVue3Node } from './workflow-vue3-adapter';
import { readWorkflowAwaitDependencies, fromWorkflowVue3Tree, readApprovalPolicy, readAssigneePolicy, readGroupApprovalConfiguration, readTaskPolicy, readClaimPolicy, readWithdrawalPolicy, readStarterSelectionPolicy, readInitiatorScope, readStartAccess, readFlowAdministratorUserIds, readCcFieldPolicies, readCcRecipientPolicy } from './workflow-vue3-adapter';
import './vendor/workflow-vue3/src/css/workflow.css';
import './vendor/workflow-vue3/src/css/override-element-ui.css';
import './vendor/workflow-vue3/src/css/dialog.css';

// 仅在打开相应节点配置时加载编辑器，画布浏览无需下载所有业务表单。
const WorkflowVotePolicyEditor = defineAsyncComponent(() => import('./WorkflowVotePolicyEditor.vue'));
const WorkflowAssigneeHandlingEditor = defineAsyncComponent(() => import('./WorkflowAssigneeHandlingEditor.vue'));
const WorkflowFlowAdministratorEditor = defineAsyncComponent(() => import('./WorkflowFlowAdministratorEditor.vue'));
const WorkflowCcRecipientPolicyEditor = defineAsyncComponent(() => import('./WorkflowCcRecipientPolicyEditor.vue'));
const WorkflowDelayPolicyEditor = defineAsyncComponent(() => import('./WorkflowDelayPolicyEditor.vue'));
const WorkflowFieldMutationEditor = defineAsyncComponent(() => import('./WorkflowFieldMutationEditor.vue'));
const WorkflowConnectorEditor = defineAsyncComponent(() => import('./WorkflowConnectorEditor.vue'));
const WorkflowBusinessCommandEditor = defineAsyncComponent(() => import('./WorkflowBusinessCommandEditor.vue'));
const WorkflowSubprocessEditor = defineAsyncComponent(() => import('./WorkflowSubprocessEditor.vue'));
const WorkflowCollaborationEditor = defineAsyncComponent(() => import('./WorkflowCollaborationEditor.vue'));
const WorkflowRouteEditor = defineAsyncComponent(() => import('./WorkflowRouteEditor.vue'));
const WorkflowFieldAccessEditor = defineAsyncComponent(() => import('./WorkflowFieldAccessEditor.vue'));
const WorkflowActivityListenerEditor = defineAsyncComponent(() => import('./WorkflowActivityListenerEditor.vue'));

const props = withDefaults(defineProps<{
  modelValue: WorkflowVue3Node;
  disabled: boolean;
  enabledNodeTypes?: readonly string[];
  gatewayFields?: readonly WorkflowFormField[];
  definitionId?: string;
  formVersionId?: string;
  canReadCollaboration?: boolean;
}>(), {
  enabledNodeTypes: () => ['start', 'human.approval', 'end'],
  gatewayFields: () => [],
  canReadCollaboration: false
});
const emit = defineEmits<{
  'update:modelValue': [value: WorkflowVue3Node];
  'update:draft': [draft: WorkflowDefinitionDraft];
  'validation-error': [code: string];
}>();
const store = useStore();
const { t } = useAdminI18n();
const session = useSessionStore();
const restrictStart = ref(false);
const startAccess = ref<{ sources: Record<string, unknown>[] }>({ sources: [] });
provide('fullnetWorkflowStarterLabel', (node: WorkflowVue3Node) =>
  t(node.startAccess ? 'workflowDesigner.access.limited' : 'workflowDesigner.assignee.selectionAll'));
watch(() => store.promoterDrawer, visible => {
  if (!visible) return;
  restrictStart.value = nodeConfig.value.startAccess !== undefined;
  startAccess.value = restrictStart.value ? readStartAccess(nodeConfig.value.startAccess)
    : { sources: [{ resolverKindKey: 'specified_users', userIds: [] }] };
});
function saveStartAccess(policy?: { sources: Record<string, unknown>[] }): void {
  if (props.disabled || restrictStart.value !== Boolean(policy)) return;
  const root = { ...nodeConfig.value };
  if (policy) root.startAccess = readStartAccess(policy);
  else delete root.startAccess;
  nodeConfig.value = root;
  store.setPromoter(false);
}
const withdrawalDrawer = ref(false);
const administratorDrawer = ref(false);
const administratorUserIds = ref<string[]>([]);
const withdrawalMode = ref<'disabled' | 'before_any_human_action' | 'at_active_nodes'>('disabled');
const withdrawalNodeKeys = ref<string[]>([]);
// 只向主线上可确定后继的节点提供结束出口。分支中的隐式汇合点不能用主线结束节点代替。
function connectorEndKey(id?: string): string | undefined {
  if (!id) return;
  for (let node: WorkflowVue3Node | null | undefined = nodeConfig.value; node; node = node.childNode) {
    if (node.id === id) return nodeConfig.value.endNodeKey ?? 'end';
  }
}
const triggerNode = computed(() => (store.triggerConfig1 as { value?: WorkflowVue3Node }).value);
const reviewNode = computed(() => (store.approverConfig1 as { value?: WorkflowVue3Node }).value);
const copyNode = computed(() => (store.copyerConfig1 as { value?: WorkflowVue3Node }).value);
const subprocessTimeoutTargets = computed(() => {
  const current = (store.subProcessConfig1 as { value?: WorkflowVue3Node }).value?.id;
  if (!current) return [];
  const root = cloneWorkflowTree(nodeConfig.value);
  // 新增节点尚未保存固定资产，临时最小策略仅用于读取既有拓扑，不写入草稿。
  function prepare(node: WorkflowVue3Node): void {
    if (node.id === current) {
      const value = node as Record<string, unknown>;
      value.subprocessPolicy = { definitionVersionId: '11111111-1111-4111-8111-111111111111', inputFields: {}, outputFields: {} }; value.fieldPolicies = {};
      for (const key of ['boundSubprocess', 'multiInstancePolicy', 'starterPolicy', 'childTimeoutPolicy', 'resultCallbackFieldKey']) delete value[key];
    }
    if (node.childNode) prepare(node.childNode); for (const branch of node.conditionNodes ?? []) prepare(branch);
  }
  prepare(root);
  try {
    const nodes = fromWorkflowVue3Tree(root).nodes; const byKey = new Map(nodes.map(node => [node.nodeKey, node]));
    const seen = new Set<string>(); const pending = [current];
    while (pending.length) {
      const key = pending.pop()!; if (seen.has(key)) continue; seen.add(key);
      const config = byKey.get(key)?.config; if (!isRecord(config)) continue;
      if (Array.isArray(config.nextNodeKeys)) for (const next of config.nextNodeKeys) if (typeof next === 'string') pending.push(next);
      if (Array.isArray(config.branches)) for (const branch of config.branches) if (isRecord(branch) && typeof branch.nextNodeKey === 'string') pending.push(branch.nextNodeKey);
      if (typeof config.defaultNextNodeKey === 'string') pending.push(config.defaultNextNodeKey);
    }
    return nodes.filter(node => seen.has(node.nodeKey) && node.nodeKey !== current && !['start', 'gateway.parallel', 'gateway.inclusive'].includes(node.nodeTypeKey))
      .map(node => ({ key: node.nodeKey, label: isRecord(node.config) && typeof node.config.nodeName === 'string' ? node.config.nodeName : node.nodeKey }));
  }
  catch { return []; }
});
const withdrawalNodes = computed(() => {
  try { return fromWorkflowVue3Tree(nodeConfig.value).nodes.filter(node => ['human.approval', 'human.group_approval', 'human.task', 'human.vote', 'human.claim'].includes(node.nodeTypeKey))
    .map(node => ({ key: node.nodeKey, label: isRecord(node.config) && typeof node.config.nodeName === 'string' ? node.config.nodeName : node.nodeKey })); }
  catch { return []; }
});
const ccCandidates = ref<WorkflowRecipientCandidateResponse[]>([]);
const ccRecipientUserIds = ref<string[]>([]);
const ccCandidatesLoading = ref(false);
const ccAccess = ref<FieldAccess>({});
const ccDefaults = ref<FieldAccess>({});
const ccEffective = computed(() => ({ ...ccDefaults.value, ...ccAccess.value }));
const ccNextConnector = ref<WorkflowVue3Node>();
const activityNextConnector = ref<WorkflowVue3Node>();
const ccListeners = ref<WorkflowActivityListener[]>([]);
const ccRecipientMode = ref<'users' | 'policy'>('users');
const ccRecipientPolicy = ref<{ sources: Record<string, unknown>[] }>({ sources: [{ resolverKindKey: 'initiator' }] });
const ccPreviousNodes = computed(() => {
  const envelope = store.copyerConfig1 as { value?: WorkflowVue3Node }; const target = envelope.value?.id;
  return workflowPreviousActorNodes(nodeConfig.value, target ?? '');
});
const slaEnabled = ref(false);
const resultCallbackField = ref('');
const resultOptions = ref({ accepted: '', rejected: '' });
const supportsResultOptions = computed(() => !editingClaim.value && !editingTask.value && !editingVote.value);
const selectedResultChoices = computed(() => {
  const field = resultCallbackCandidates.value.find(item => item.fieldKey === resultCallbackField.value);
  if (!field || field.fieldTypeKey === 'switch') return undefined;
  const raw = field.constraints.options;
  return Array.isArray(raw) ? raw.filter((option): option is string => typeof option === 'string') : [];
});
const activityListeners = ref<WorkflowActivityListener[]>([]);
const fieldAccess = ref<Record<string, string>>({});
const humanDefaults = ref<FieldAccess>({});
const humanEffective = computed(() => ({ ...humanDefaults.value, ...fieldAccess.value }));
const resultCallbackCandidates = computed(() => {
  const grants = humanEffective.value;
  return props.gatewayFields.filter(field => field.fieldTypeKey === 'switch' ||
    (supportsResultOptions.value && ['select', 'radio'].includes(field.fieldTypeKey) && Array.isArray(field.constraints.options) && field.constraints.options.length >= 2)).map(field => ({ ...field,
    writable: grants[field.fieldKey] === undefined || grants[field.fieldKey] === 'editable' || grants[field.fieldKey] === 'required' }));
});
const slaDueMinutes = ref(1440);
const slaPauseMode = ref('elapsed');
const slaAction = ref('suspend');
const timeoutEnabled = ref(false);
const timeoutDueMinutes = ref(1440);
const timeoutReminderIntervalMinutes = ref(60);
const timeoutMode = ref<'once' | 'repeat' | 'escalation'>('repeat');
const timeoutMaxReminderCount = ref(3);
const timeoutEscalationEnabled = ref(false);
const timeoutEscalationMinutes = ref(2880);
const timeoutEscalationRecipientUserId = ref('');
const withEscalation = computed(() => timeoutMode.value === 'escalation' || timeoutEscalationEnabled.value);
const timeoutPolicyDraft = computed(() => {
  const repeat = timeoutMode.value === 'repeat';
  const interval = timeoutReminderIntervalMinutes.value;
  // 单次提醒和仅升级不消费间隔，但服务端调度策略仍要求有合法值。
  return {
    dueAfterMinutes: timeoutDueMinutes.value,
    reminderIntervalMinutes: repeat || (interval >= 1 && interval <= 43200) ? interval : 60,
    maxReminderCount: repeat ? timeoutMaxReminderCount.value : timeoutMode.value === 'once' ? 1 : 0,
    ...(withEscalation.value ? {
      escalationAfterMinutes: timeoutEscalationMinutes.value,
      escalationRecipientUserId: timeoutEscalationRecipientUserId.value
    } : {})
  };
});
const timeoutValid = computed(() => {
  if (!timeoutEnabled.value) return true;
  if (timeoutMode.value === 'repeat' && timeoutMaxReminderCount.value < 2) return false;
  try { assertTimeoutPolicy(timeoutPolicyDraft.value); return true; }
  catch { return false; }
});
const approvalSignRequired = ref(false);
const approvalCommentRequired = ref(false);
const returnTargetNodeKey = ref('');
const returnTargets = computed(() => {
  const envelope = store.approverConfig1 as { value?: WorkflowVue3Node };
  return requiredDesignerPredecessors(nodeConfig.value, envelope.value?.id ?? '', [1, 21, 18]);
});
const actionLabels = ref<Record<string, string>>({});
const approvalAllowedActions = ref<string[]>([...workflowHumanActions]);
const approvalModeKey = ref<'single' | 'all' | 'any' | 'nOfM' | 'percent' | 'sequential'>('single');
const approvalApproverUserIds = ref<string[]>([]);
const editingGroups = ref(false);
const editingTask = ref(false);
const editingVote = ref(false);
const editingClaim = ref(false);
const claimAllowRelease = ref(true);
const votePolicy = ref<Record<string, unknown>>({ ballotFormVersionId: '', participationPercentage: 100, approvalPercentage: 100, allowAbstain: true });
const taskCompletionMode = ref<'all' | 'any' | 'sequential'>('all');
const actionKind = computed(() => editingClaim.value ? 'human.claim' : editingTask.value ? 'human.task' : editingVote.value ? 'human.vote' : 'human.approval');
const availableHumanActions = computed(() => editingClaim.value ? workflowClaimActions : editingTask.value ? workflowTaskActions : editingVote.value ? workflowVoteActions : workflowHumanActions);
const approvalGroups = ref<Record<string, unknown>[]>([]);
const approvalGroupIndex = ref(0);
const groupGateMode = ref<'all' | 'any' | 'nOfM' | 'percent'>('all');
const groupGateRequired = ref(2);
const groupGatePercentage = ref(100);

const approvalRequiredApprovals = ref(2);
const approvalRequiredPercentage = ref(100);
const assigneeSourceKind = ref<'default' | 'initiator' | 'specified_users' | 'role_members' | 'flow_administrators' | 'organization_unit_leader' | 'initiator_primary_unit_leader' | 'initiator_direct_manager' | 'initiator_ancestor_unit_leader' | 'position_members' | 'tag_members' | 'organization_unit_members' | 'initiator_leader_chain' | 'connector_users' | 'form_users' | 'form_units' | 'previous_node_actors' | 'previous_node_participants' | 'starter_selected_users'>('default');
const starterSelectionKey = ref('');
const starterSelectionMode = ref<'single' | 'multiple'>('single');
const starterSelectionMaximum = ref(20);
const starterSelectionRange = ref<'all' | 'specified_users' | 'role_members'>('all');
const assigneeFieldKey = ref('');
const assigneePreviousNodeKey = ref('');
const assigneeReferenceFields = computed(() => workflowAssigneeReferenceFields(props.gatewayFields));
function connectorFields(envelope: unknown) {
  const target = (envelope as { value?: WorkflowVue3Node })?.value?.id;
  const outputs = connectorPersonnelKeys(nodeConfig.value, target ?? '');
  return assigneeReferenceFields.value.filter(field => outputs.includes(field.fieldKey));
}
const assigneeConnectorFields = computed(() => connectorFields(store.approverConfig1));
const ccConnectorFields = computed(() => connectorFields(store.copyerConfig1));
const assigneePreviousNodes = computed(() => {
  const envelope = store.approverConfig1 as { value?: WorkflowVue3Node };
  return workflowPreviousActorNodes(nodeConfig.value, envelope.value?.id ?? '');
});
const dynamicAssignees = computed(() => ['connector_users', 'form_users', 'form_units', 'previous_node_actors', 'previous_node_participants', 'starter_selected_users', 'flow_administrators'].includes(assigneeSourceKind.value) ||
  assigneeSources.value.some(source => ['connector_users', 'form_users', 'form_units', 'previous_node_actors', 'previous_node_participants', 'starter_selected_users', 'flow_administrators'].includes(String(source.resolverKindKey))));
const assigneeSources = ref<Record<string, unknown>[]>([]);
const assigneeHandling = ref<WorkflowAssigneeHandling>();
const assigneeSourceIndex = ref(0);
const assigneeUserIds = ref<string[]>([]);
const assigneeRoleIds = ref<string[]>([]);
const assigneePositionIds = ref<string[]>([]);
const assigneeTagName = ref('');
const assigneeMaximumLevels = ref(3);
const assigneeUnitId = ref('');
const assigneeAncestorLevel = ref(1);
const assigneePreviewUsers = ref<readonly WorkflowRecipientCandidateResponse[]>([]);
const assigneePreviewLoading = ref(false);
const assigneePreviewError = ref('');
const roleCandidates = ref<Array<{ id: string; code: string; name: string }>>([]);
const organizationUnitCandidates = ref<Array<{ id: string; code: string; name: string }>>([]);
const roleCandidatesLoading = ref(false);
const organizationUnitCandidatesLoading = ref(false);
const positionCandidates = ref<Array<{ id: string; code: string; name: string }>>([]);
const positionCandidatesLoading = ref(false);
const positionCandidatesError = ref(false);
const gatewayContainer = computed(() => (store.conditionsConfig1 as { value?: WorkflowVue3Node }).value);
const gatewayCondition = ref<WorkflowVue3Node>();
const gatewayAdvanced = ref(false);
const gatewayExpression = ref<WorkflowConditionConfig>({ fieldKey: '', operator: 'isNotEmpty' });
const gatewayFieldKey = ref('');
const gatewayOperator = ref('equals');
const gatewayValue = ref<string | number | boolean>('');
const selectedGatewayField = computed(() =>
  props.gatewayFields.find(field => field.fieldKey === gatewayFieldKey.value));
const gatewayOperators = computed(() => {
  const common = [
    { value: 'equals', label: '等于' },
    { value: 'notEquals', label: '不等于' }
  ];
  const ordered = ['integer', 'money', 'decimal', 'date', 'time', 'datetime']
    .includes(selectedGatewayField.value?.fieldTypeKey ?? '')
    ? [
        { value: 'greaterThan', label: '大于' },
        { value: 'greaterThanOrEqual', label: '大于或等于' },
        { value: 'lessThan', label: '小于' },
        { value: 'lessThanOrEqual', label: '小于或等于' }
      ]
    : [];
  return [...common, ...ordered,
    { value: 'isEmpty', label: '为空' },
    { value: 'isNotEmpty', label: '不为空' }];
});
const transientDesignerKeys = new Set([
  'error',
  'errorTip',
  'settype',
  'examineMode',
  'nodeUserList',
  'placeHolder'
]);
// 复制设计器只能暴露服务端同时声明为可发布、可执行的节点类型。
provide(
  'fullnetWorkflowEnabledNodeTypes',
  computed(() => new Set(props.enabledNodeTypes))
);
provide('fullnetWorkflowApprovalPresentation', approvalPresentation);
provide('fullnetWorkflowCcPresentation', ccPresentation);
provide('fullnetWorkflowDelayPresentation', delayPresentation);
provide('fullnetWorkflowFieldPresentation', fieldPresentation);
provide('fullnetWorkflowConnectorPresentation', connectorPresentation);
provide('fullnetWorkflowSubprocessPresentation', subprocessPresentation);
provide('fullnetWorkflowRoutePresentation', routePresentation);
const collaborationNode = ref<WorkflowVue3Node>();
let applyCollaboration: ((node: WorkflowVue3Node) => void) | undefined;
provide('fullnetWorkflowCollaborationPresentation', collaborationPresentation);
provide('fullnetWorkflowEditCollaboration', (node: WorkflowVue3Node, apply: (node: WorkflowVue3Node) => void) => {
  if (props.disabled) return;
  collaborationNode.value = cloneWorkflowTree(node); applyCollaboration = apply;
});
watch(() => [props.definitionId, props.formVersionId, props.disabled, props.canReadCollaboration], () => { collaborationNode.value = undefined; applyCollaboration = undefined; });
function collaborationPresentation(node: WorkflowVue3Node): { text: string; error: boolean; tip: string } {
  try { return { text: readWorkflowCollaboration(node).collaborationPolicy.grantId, error: false, tip: '' }; }
  catch { const text = t('workflowDesigner.collaboration.invalid'); return { text, error: true, tip: text }; }
}
function saveCollaboration(value: WorkflowCollaborationConfiguration): void {
  if (props.disabled || !props.canReadCollaboration || !collaborationNode.value || !applyCollaboration) return;
  applyCollaboration({ ...collaborationNode.value, ...readWorkflowCollaboration(value) });
  collaborationNode.value = undefined; applyCollaboration = undefined;
}
const nodeConfig = ref<WorkflowVue3Node>(cloneWorkflowTree(props.modelValue));

function hasStaleAccess(local: FieldAccess, defaults: FieldAccess, cc: boolean): boolean {
  // 未选择表单时允许继续编辑草稿，已绑定表单的失效字段必须显式清理。
  return props.gatewayFields.length > 0 && [local, defaults].some(grants => staleFieldKeys(props.gatewayFields, grants, cc).length > 0);
}

/** 所有节点校验通过后才提交全局设置，取消抽屉不会改动其他节点。 */
function commitFieldDefaults(key: 'humanFieldDefaults' | 'ccFieldDefaults', values: FieldAccess) {
  const root = { ...nodeConfig.value };
  if (Object.keys(values).length) root[key] = { ...values };
  else delete root[key];
  nodeConfig.value = root;
}

provide('fullnetWorkflowCopyBranch', (gatewayId: string, index: number) => {
  if (props.disabled) return;
  const next = cloneWorkflowTree(nodeConfig.value);
  if (copyWorkflowBranch(next, gatewayId, index)) nodeConfig.value = next;
});
const removalBlockers = ref<WorkflowRemovalBlocker[]>([]);
const removalNotice = ref<HTMLElement>();
provide('fullnetWorkflowRemove', (target: WorkflowRemovalTarget) => {
  if (props.disabled) return;
  const next = cloneWorkflowTree(nodeConfig.value);
  const result = removeWorkflowSelection(next, target);
  if (result.kind === 'blocked') {
    removalBlockers.value = result.blockers;
    void nextTick(() => removalNotice.value?.scrollIntoView?.({ block: 'nearest' }));
  } else if (result.kind === 'removed') {
    removalBlockers.value = [];
    nodeConfig.value = next;
  }
});
provide('fullnetWorkflowDeleteNodeLabel', computed(() => t('workflowDesigner.removal.deleteNode')));

const dependencyNodeKey = ref('');
const dependencyKeys = ref<string[]>([]);
const dependencyError = ref(false);
const dependencyNodes = computed(() => workflowAsyncDependencyCandidates(nodeConfig.value, dependencyNodeKey.value));
const unavailableDependencyKeys = computed(() =>
  dependencyKeys.value.filter(key => !dependencyNodes.value.some(node => node.id === key)));
provide('fullnetWorkflowDependencyLabel', computed(() => t('workflowDesigner.dependencies.title')));
// 画布仅显示判断维度，不在卡片上展开用户、角色或组织标识。
provide('fullnetWorkflowConditionPresentation', (value: unknown) => {
  if (!value) return '';
  let condition: WorkflowConditionConfig;
  try { condition = readWorkflowCondition(value, 0, readInitiatorScope); } catch { return ''; }
  const kinds = new Set<string>();
  function collect(item: WorkflowConditionConfig): void {
    if (item.initiatorTitle) kinds.add('professional_title');
    if (item.initiatorLevel) kinds.add('primary_level');
    for (const source of item.initiatorScope?.sources ?? []) kinds.add(String(source.resolverKindKey));
    item.conditions?.forEach(collect);
  }
  collect(condition);
  if (!kinds.size) return '';
  const names: Record<string, string> = {
    specified_users: t('workflowDesigner.assignee.specifiedUsers'), role_members: t('workflowDesigner.assignee.roleMembers'),
    organization_unit_members: t('workflowDesigner.assignee.unitMembers'), position_members: t('workflowDesigner.assignee.positionMembers'),
    professional_title: t('workflowDesigner.conditions.title'),
    primary_level: t('workflowDesigner.conditions.level'),
    initiator_primary_unit_leader: t('workflowDesigner.conditions.primaryLeader')
  };
  if (condition.initiatorLevel || condition.initiatorTitle) {
    const op = condition.operator === 'between' ? 'range' : condition.operator;
    return (condition.initiatorTitle ? names.professional_title : names.primary_level) + ' · ' + t(('workflowDesigner.conditions.' + op) as Parameters<typeof t>[0]);
  }
  const comparison = condition.initiatorScope
    ? t(condition.operator === 'in' ? 'workflowDesigner.conditions.member' : 'workflowDesigner.conditions.nonMember')
    : t(condition.operator === 'and' ? 'workflowDesigner.conditions.and' : 'workflowDesigner.conditions.or');
  return [t('workflowDesigner.conditions.initiator'), comparison, ...Array.from(kinds, kind => names[kind])].join(' · ');
});
provide('fullnetWorkflowDeleteBranchLabel', computed(() => t('workflowDesigner.conditions.deleteBranch')));
provide('fullnetWorkflowCanvasReadOnly', computed(() => props.disabled));
provide('fullnetWorkflowBranchOrderLabels', {
  get earlier() { return t('workflowDesigner.conditions.moveEarlier'); },
  get later() { return t('workflowDesigner.conditions.moveLater'); },
  get fallback() { return t('workflowDesigner.conditions.defaultOrder'); },
  priority: (position: number) => t('workflowDesigner.conditions.priorityOrder', { position }),
  position: (position: number) => t('workflowDesigner.conditions.branchOrder', { position })
});
provide('fullnetWorkflowEditDependencies', (node: WorkflowVue3Node): void => {
  if (props.disabled || !node.id || !props.enabledNodeTypes.includes('integration.async_trigger')) return;
  dependencyNodeKey.value = node.id;
  try { dependencyKeys.value = readWorkflowAwaitDependencies(node.awaitActivityNodeKeys) ?? []; dependencyError.value = false; }
  catch { dependencyKeys.value = []; dependencyError.value = true; }
});
function saveDependencies(): void {
  if (props.disabled || !dependencyNodeKey.value) return;
  try {
    const selected = readWorkflowAwaitDependencies(dependencyKeys.value);
    if (selected?.some(key => !dependencyNodes.value.some(node => node.id === key))) {
      dependencyError.value = true;
      return;
    }
    // 保存时重新定位目标并核对当前拓扑，避免抽屉期间的变更让原候选失效。
    const target = [...designerActivities(nodeConfig.value)].find(node => node.id === dependencyNodeKey.value) as
      Record<string, unknown> | undefined;
    if (!target) { dependencyError.value = true; return; }
    if (selected) target.awaitActivityNodeKeys = selected; else delete target.awaitActivityNodeKeys;
    dependencyNodeKey.value = '';
  } catch {
    dependencyError.value = true;
  }
}
watch(() => props.disabled, disabled => { if (disabled) dependencyNodeKey.value = ''; });

let syncingExternalModel = true;
let lastEmittedModel: WorkflowVue3Node | undefined;
let lastSemanticJson = serializeComparableWorkflowTree(nodeConfig.value);
store.setFlowNodeConfig(nodeConfig.value);
void nextTick(() => {
  syncingExternalModel = false;
});

watch(() => props.modelValue, value => {
  // v-model 原样回送刚发出的对象，不再克隆整树并重建所有递归节点的依赖。
  if (value === lastEmittedModel) return;
  removalBlockers.value = [];
  collaborationNode.value = undefined; applyCollaboration = undefined;
  dependencyNodeKey.value = '';
  syncingExternalModel = true;
  nodeConfig.value = cloneWorkflowTree(value);
  lastSemanticJson = serializeComparableWorkflowTree(nodeConfig.value);
  store.setFlowNodeConfig(nodeConfig.value);
  void nextTick(() => {
    syncingExternalModel = false;
  });
});
watch(nodeConfig, value => {
  store.setFlowNodeConfig(value);

  // 复制设计器挂载时会补充校验状态等内部字段；外部模型同步期间不得把这些
  // 内部变更反向上抛，否则深度监听会在父子组件之间形成无穷回写闭环。
  if (syncingExternalModel) return;
  const semanticJson = serializeComparableWorkflowTree(value);
  if (semanticJson === lastSemanticJson) return;
  removalBlockers.value = [];
  lastSemanticJson = semanticJson;
  lastEmittedModel = cloneWorkflowTree(value);
  emit('update:modelValue', lastEmittedModel);
}, { deep: true });

watch(() => store.copyerDrawer, visible => {
  if (!visible) return;
  const envelope = store.copyerConfig1 as {
    value?: WorkflowVue3Node;
    id?: number | string;
  };
  ccNextConnector.value = undefined;
  ccRecipientUserIds.value = Array.isArray(envelope.value?.recipientUserIds)
    ? envelope.value.recipientUserIds.filter((value): value is string => typeof value === 'string')
    : [];
  ccRecipientMode.value = envelope.value?.recipientPolicy === undefined ? 'users' : 'policy';
  try {
    ccDefaults.value = readFieldDefaults(nodeConfig.value.ccFieldDefaults, true);
    ccAccess.value = readCcFieldPolicies(envelope.value?.fieldPolicies ?? {});
    ccListeners.value = readWorkflowActivityListeners(envelope.value?.listeners ?? [], true);
    ccRecipientPolicy.value = envelope.value?.recipientPolicy === undefined ? { sources: [{ resolverKindKey: 'initiator' }] } : readCcRecipientPolicy(envelope.value.recipientPolicy); }
  catch { emit('validation-error', 'client.invalid_workflow_cc_recipients'); store.setCopyer(false); return; }
  void loadCcCandidates();
});

watch(() => store.approverDrawer, visible => {
  if (!visible) return;
  const envelope = store.approverConfig1 as { value?: WorkflowVue3Node };
  humanDefaults.value = readFieldDefaults(nodeConfig.value.humanFieldDefaults, false);
  fieldAccess.value = isRecord(envelope.value?.fieldPolicies) ? { ...envelope.value.fieldPolicies } as Record<string, string> : {};
  editingTask.value = Number(envelope.value?.type) === 18;
  editingVote.value = Number(envelope.value?.type) === 19;
  editingClaim.value = Number(envelope.value?.type) === 17;
  claimAllowRelease.value = editingClaim.value ? readClaimPolicy(envelope.value?.claimPolicy).allowRelease : true;
  if (editingVote.value) votePolicy.value = isRecord(envelope.value?.votePolicy) ? JSON.parse(JSON.stringify(envelope.value.votePolicy)) as Record<string, unknown> :
    { ballotFormVersionId: '', participationPercentage: 100, approvalPercentage: 100, allowAbstain: true };
  taskCompletionMode.value = editingTask.value ? readTaskPolicy(envelope.value?.taskPolicy).completionModeKey : 'all';
  const sla = isRecord(envelope.value?.slaPolicy) ? envelope.value.slaPolicy : undefined;
  resultCallbackField.value = typeof envelope.value?.resultCallbackFieldKey === 'string' ? envelope.value.resultCallbackFieldKey : '';
  const mapping = envelope.value?.resultCallbackOptions;
  resultOptions.value = isRecord(mapping) ? { accepted: String(mapping.accepted), rejected: String(mapping.rejected) } : { accepted: '', rejected: '' };
  activityNextConnector.value = undefined;
  activityListeners.value = readWorkflowActivityListeners(envelope.value?.listeners ?? []);
  slaEnabled.value = sla !== undefined; slaDueMinutes.value = readInteger(sla?.dueAfterMinutes, 1440);
  slaPauseMode.value = typeof sla?.pauseModeKey === 'string' ? sla.pauseModeKey : 'elapsed';
  slaAction.value = typeof sla?.actionKey === 'string' ? sla.actionKey : 'suspend';
  const configuredPolicy = envelope.value?.timeoutPolicy;
  const policy: Record<string, unknown> | undefined = isRecord(configuredPolicy)
    ? configuredPolicy : undefined;
  timeoutEnabled.value = policy !== undefined;
  timeoutDueMinutes.value = readInteger(policy?.dueAfterMinutes, 1440);
  timeoutReminderIntervalMinutes.value = readInteger(policy?.reminderIntervalMinutes, 60);
  const reminders = readInteger(policy?.maxReminderCount, 3);
  timeoutMode.value = reminders === 0 ? 'escalation' : reminders === 1 ? 'once' : 'repeat';
  timeoutMaxReminderCount.value = reminders > 1 ? reminders : 3;
  timeoutEscalationEnabled.value = reminders > 0 && policy?.escalationAfterMinutes !== undefined;
  timeoutEscalationMinutes.value = readInteger(policy?.escalationAfterMinutes, 2880);
  timeoutEscalationRecipientUserId.value = typeof policy?.escalationRecipientUserId === 'string'
    ? policy.escalationRecipientUserId
    : '';
  approvalSignRequired.value = envelope.value?.signRequired === true;
  approvalCommentRequired.value = envelope.value?.commentRequired === true;
  returnTargetNodeKey.value = typeof envelope.value?.returnTargetNodeKey === 'string' ? envelope.value.returnTargetNodeKey : '';
  const { permissions: operationPermissions, actionLabels: names, allowAbstain } = readWorkflowActions(
    envelope.value?.operationPermissions, envelope.value?.actionLabels, actionKind.value);
  actionLabels.value = names;
  if (allowAbstain !== undefined) votePolicy.value.allowAbstain = allowAbstain;
  approvalAllowedActions.value = availableHumanActions.value.filter(key => operationPermissions === undefined || operationPermissions[key] === true);
  editingGroups.value = Number(envelope.value?.type) === 21;
  approvalGroups.value = editingGroups.value && Array.isArray(envelope.value?.groups)
    ? JSON.parse(JSON.stringify(envelope.value.groups)) as Record<string, unknown>[] : [];
  approvalGroupIndex.value = 0;
  const gate = isRecord(envelope.value?.groupApprovalPolicy) ? envelope.value.groupApprovalPolicy : undefined;
  groupGateMode.value = ['all', 'any', 'nOfM', 'percent'].includes(String(gate?.modeKey)) ? gate!.modeKey as typeof groupGateMode.value : 'all';
  groupGateRequired.value = readInteger(gate?.requiredApprovals, 2);
  groupGatePercentage.value = readInteger(gate?.requiredPercentage, 100);
  loadMemberConfiguration(editingGroups.value ? approvalGroups.value[0] : envelope.value);
  void loadCcCandidates();
  void loadRoleCandidates();
  void loadOrganizationUnitCandidates();
  void loadPositionCandidates();
});

/** 切换组时仅替换组内选人编辑状态，节点动作及超时配置仍属于整个活动。 */
function loadMemberConfiguration(config: Record<string, unknown> | undefined): void {
  const configuredApproval = isRecord(config?.approvalPolicy)
    ? config?.approvalPolicy as Record<string, unknown>
    : undefined;
  const configuredMode = configuredApproval?.modeKey;
  approvalModeKey.value = configuredMode === 'all' || configuredMode === 'any' || configuredMode === 'nOfM' || configuredMode === 'percent' || configuredMode === 'sequential'
    ? configuredMode
    : 'single';
  approvalApproverUserIds.value = Array.isArray(configuredApproval?.approverUserIds)
    ? configuredApproval.approverUserIds.filter(
      (value): value is string => typeof value === 'string')
    : [];
  approvalRequiredApprovals.value = readInteger(configuredApproval?.requiredApprovals, 2);
  approvalRequiredPercentage.value = readInteger(configuredApproval?.requiredPercentage, 100);
  const configuredAssignee = isRecord(config?.assigneePolicy)
    ? config?.assigneePolicy as Record<string, unknown>
    : undefined;
  assigneeSources.value = Array.isArray(configuredAssignee?.sources)
    ? JSON.parse(JSON.stringify(configuredAssignee.sources)) as Record<string, unknown>[] : [];
  assigneeHandling.value = configuredAssignee?.handling === undefined ? undefined : readAssigneeHandling(configuredAssignee.handling);
  assigneeSourceIndex.value = 0;
  loadAssigneeSource();
  assigneePreviewUsers.value = [];
  assigneePreviewError.value = '';
}

/** 切换前保留当前组的完整闭合配置，避免跨组编辑丢失。 */
function selectApprovalGroup(index: number): void {
  if (index === approvalGroupIndex.value || !saveCurrentGroup()) return;
  approvalGroupIndex.value = index;
  loadMemberConfiguration(approvalGroups.value[index]);
}

function saveCurrentGroup(): boolean {
  try { if (assigneeHandling.value !== undefined) readAssigneeHandling(assigneeHandling.value); }
  catch { emit('validation-error', 'client.invalid_workflow_assignee_policy'); return false; }
  const member: Record<string, unknown> = {};
  if (!writeMemberConfiguration(member)) return false;
  const current = approvalGroups.value[approvalGroupIndex.value];
  if (!current) return false;
  approvalGroups.value[approvalGroupIndex.value] = { groupKey: current.groupKey, groupName: current.groupName,
    ...(member.assigneePolicy === undefined
      ? member.approvalPolicy === undefined ? { assigneePolicy: { sources: [{ resolverKindKey: 'initiator' }] } } : {}
      : { assigneePolicy: member.assigneePolicy }),
    ...(member.approvalPolicy === undefined ? {} : { approvalPolicy: member.approvalPolicy }) };
  return true;
}

function addApprovalGroup(): void {
  if (approvalGroups.value.length >= 8 || !saveCurrentGroup()) return;
  let number = approvalGroups.value.length + 1;
  while (approvalGroups.value.some(group => group.groupKey === `group_${number}`)) number++;
  approvalGroups.value.push({ groupKey: `group_${number}`, groupName: t('workflowDesigner.groups.defaultName', { number }),
    assigneePolicy: { sources: [{ resolverKindKey: 'initiator' }] } });
  approvalGroupIndex.value = approvalGroups.value.length - 1;
  loadMemberConfiguration(approvalGroups.value.at(-1));
}

function removeApprovalGroup(): void {
  if (approvalGroups.value.length <= 2) return;
  approvalGroups.value.splice(approvalGroupIndex.value, 1);
  approvalGroupIndex.value = Math.min(approvalGroupIndex.value, approvalGroups.value.length - 1);
  loadMemberConfiguration(approvalGroups.value[approvalGroupIndex.value]);
}

watch(() => store.conditionDrawer, visible => {
  if (!visible) return;
  const envelope = store.conditionsConfig1 as { value?: WorkflowVue3Node; priorityLevel?: number };
  const selected = envelope.value?.conditionNodes?.find(item => item.priorityLevel === envelope.priorityLevel) ?? envelope.value;
  gatewayCondition.value = selected;
  gatewayAdvanced.value = selected?.condition !== undefined || Array.isArray(selected?.value);
  gatewayExpression.value = (selected?.condition as WorkflowConditionConfig | undefined)
    ?? { fieldKey: typeof selected?.fieldKey === 'string' ? selected.fieldKey : props.gatewayFields[0]?.fieldKey ?? '',
      operator: typeof selected?.operator === 'string' ? selected.operator : 'isNotEmpty',
      ...(selected?.value === undefined ? {} : { value: selected.value }) };
  gatewayFieldKey.value = typeof selected?.fieldKey === 'string'
    ? selected.fieldKey
    : '';
  gatewayOperator.value = typeof selected?.operator === 'string'
    ? selected.operator
    : 'equals';
  const value = selected?.value;
  gatewayValue.value = typeof value === 'string' || typeof value === 'number' || typeof value === 'boolean'
    ? value
    : '';
});

/** 按需逐页追加目录，保留已选项；同页失败允许重试，关闭设计器后丢弃响应。 */
const directoryAbort = new AbortController();
onBeforeUnmount(() => { directoryAbort.abort(); store.setPromoter(false); });
function candidateDirectory<T extends { id: string }>(
  request: (page: number, size: number, signal: AbortSignal) => Promise<{ items: readonly T[]; total: number; page: number; pageSize: number }>,
  items: { value: T[] }, loading: { value: boolean }, failed = ref(false)
) {
  const more = ref(false);
  let page = 1;
  async function load(append = false): Promise<void> {
    if (loading.value || page > 1 && (!append || !more.value)) return;
    loading.value = true;
    failed.value = false;
    try {
      const result = await request(page, 100, directoryAbort.signal);
      if (directoryAbort.signal.aborted) return;
      if (result.page !== page || result.pageSize < 1) throw new Error('client.invalid_workflow_candidate_page');
      const known = new Set(items.value.map(item => item.id));
      items.value = [...items.value, ...result.items.filter(item => !known.has(item.id))];
      more.value = result.page * result.pageSize < result.total;
      page++;
    } catch { failed.value = !directoryAbort.signal.aborted; }
    finally { loading.value = false; }
  }
  return { load, more, failed };
}
const { load: loadCcCandidates, more: ccMore, failed: ccFailed } = candidateDirectory(listWorkflowRecipientCandidates, ccCandidates, ccCandidatesLoading);
const { load: loadRoleCandidates, more: roleMore, failed: roleFailed } = candidateDirectory(listWorkflowRoleCandidates, roleCandidates, roleCandidatesLoading);
const { load: loadOrganizationUnitCandidates, more: organizationUnitMore, failed: organizationUnitFailed } = candidateDirectory(listWorkflowOrganizationUnitCandidates, organizationUnitCandidates, organizationUnitCandidatesLoading);
const { load: loadPositionCandidates, more: positionMore } = candidateDirectory(listWorkflowPositionCandidates, positionCandidates, positionCandidatesLoading, positionCandidatesError);

/** 保存闭合用户标识，同时维护 Workflow-Vue3 仅用于展示的用户列表。 */
function commitCcConfiguration(update: Record<string, unknown>): void {
  if (props.disabled) return;
  const envelope = store.copyerConfig1 as { value?: WorkflowVue3Node; id?: number | string };
  const value = { ...envelope.value, ...update };
  if (hasStaleAccess(ccAccess.value, ccDefaults.value, true)) { emit('validation-error', 'client.invalid_workflow_cc_recipients'); return; }
  if (Object.keys(ccAccess.value).length) value.fieldPolicies = readCcFieldPolicies(ccAccess.value);
  else delete value.fieldPolicies;
  delete value.listeners;
  delete value[ccRecipientMode.value === 'users' ? 'recipientPolicy' : 'recipientUserIds'];
  try {
    const listeners = readWorkflowActivityListeners(ccListeners.value, true, ccEffective.value);
    if (listeners.length) value.listeners = listeners;
  } catch {
    emit('validation-error', 'client.invalid_workflow_activity_listeners');
    return;
  }
  if (ccNextConnector.value) value.childNode = ccNextConnector.value;
  commitFieldDefaults('ccFieldDefaults', ccDefaults.value);
  store.setCopyerConfig({ ...envelope, flag: true, value });
  store.setCopyer(false);
}

function saveCcRecipients(): void {
  const ids = [...new Set(ccRecipientUserIds.value)];
  if (ids.length < 1 || ids.length > 20) {
    emit('validation-error', 'client.invalid_workflow_cc_recipients');
    return;
  }
  const labels = new Map(ccCandidates.value.map(candidate => [candidate.id, candidate]));
  commitCcConfiguration({
    recipientUserIds: ids,
    nodeUserList: ids.map(userId => ({ id: userId, name: labels.get(userId)?.displayName ?? userId, type: 'user' }))
  });
}

function saveCcPolicy(policy: { sources: Record<string, unknown>[] }): void {
  if (props.disabled) return;
  commitCcConfiguration({ recipientPolicy: readCcRecipientPolicy(policy), nodeUserList: [] });
}
function ccPresentation(node: WorkflowVue3Node): { text: string; error: boolean; tip: string } | undefined {
  if (node.recipientPolicy === undefined) return undefined;
  try { const policy = readCcRecipientPolicy(node.recipientPolicy); return { text: t('workflowDesigner.cc.summary', { count: policy.sources.length }), error: false, tip: '' }; }
  catch { return { text: t('workflowDesigner.cc.invalid'), error: true, tip: t('workflowDesigner.cc.invalid') }; }
}

function delayPresentation(node: WorkflowVue3Node): { text: string; error: boolean; tip: string } {
  try {
    const policy = readWorkflowDelayPolicy(node.delayPolicy);
    return { text: policy.modeKey === 'relative' || policy.modeKey === 'working' ? `${policy.modeKey === 'working' ? `${t('workflowDesigner.delay.working')} · ` : ''}${policy.duration} ${t(`workflowDesigner.delay.${policy.unitKey}`)}` : policy.at ?? policy.fieldKey,
      error: false, tip: '' };
  } catch { return { text: t('workflowDesigner.delay.invalid'), error: true, tip: t('workflowDesigner.delay.invalid') }; }
}
function saveDelay(policy: WorkflowDelayPolicy): void {
  if (props.disabled) return;
  const envelope = store.delayConfig1 as { value?: WorkflowVue3Node; id?: number | string };
  store.setDelayConfig({ ...envelope, flag: true, value: { ...envelope.value, delayPolicy: readWorkflowDelayPolicy(policy) } });
  store.setDelay(false);
}

function fieldPresentation(node: WorkflowVue3Node): { text: string; error: boolean; tip: string } {
  try {
    const value = readWorkflowFieldMutation(node.type === 16 ? 'data.clear' : 'data.modify', node);
    return { text: (value.mutationPolicy.fieldKeys ?? value.mutationPolicy.assignments!.map(row => row.fieldKey)).join('、'), error: false, tip: '' };
  } catch { const text = t('workflowDesigner.fieldActivity.invalid'); return { text, error: true, tip: text }; }
}
function saveField(value: WorkflowFieldMutationConfiguration, clear: boolean): void {
  if (props.disabled) return;
  const envelope = (clear ? store.deleteDataConfig1 : store.modifyDataConfig1) as { value?: WorkflowVue3Node; id?: number | string };
  const next = { ...envelope, flag: true, value: { ...envelope.value, ...readWorkflowFieldMutation(clear ? 'data.clear' : 'data.modify', value) } };
  if (clear) { store.setDeleteDataConfig(next); store.setDeleteData(false); }
  else { store.setModifyDataConfig(next); store.setModifyData(false); }
}

function connectorPresentation(node: WorkflowVue3Node): { text: string; error: boolean; tip: string } {
  if (node.type === 23) {
    try { const policy = readWorkflowBusinessCommand(node).businessCommandPolicy; return { text: `${policy.actionKey}@${policy.actionVersion}`, error: false, tip: '' }; }
    catch { const text = t('workflowDesigner.businessCommand.invalid'); return { text, error: true, tip: text }; }
  }
  try { const value = readWorkflowConnector(node).connectorPolicy; return { text: `${value.connectorKey}@${value.connectorVersion}`, error: false, tip: '' }; }
  catch { const text = t('workflowDesigner.connector.invalid'); return { text, error: true, tip: text }; }
}
function subprocessPresentation(node: WorkflowVue3Node): { text: string; error: boolean; tip: string } {
  try { const config = readWorkflowSubprocess(node); return { text: config.subprocessPolicy.definitionVersionId, error: false, tip: '' }; }
  catch { const text = t('workflowDesigner.subprocess.invalid'); return { text, error: true, tip: text }; }
}
function routePresentation(node: WorkflowVue3Node): { text: string; error: boolean; tip: string } {
  try { const policy = readWorkflowRoutePolicy(node.routePolicy); return { text: `${t(policy.modeKey === 'rules' ? 'workflowDesigner.route.rules' : 'workflowDesigner.route.decisionField')} · ${policy.targets.length}`, error: false, tip: '' }; }
  catch { const text = t('workflowDesigner.route.invalid'); return { text, error: true, tip: text }; }
}
const routeTargets = computed(() => {
  const current = (store.dynamicRouteConfig1 as { value?: WorkflowVue3Node }).value?.id;
  const nodes: { key: string; label: string }[] = [];
  const visit = (node: WorkflowVue3Node): void => {
    if (node.id && node.id !== current && node.type !== undefined && ![0, 3, 4, 12, 13].includes(node.type)) nodes.push({ key: node.id, label: `${node.nodeName ?? node.id} · ${node.id}` });
    if (node.childNode) visit(node.childNode); for (const branch of node.conditionNodes ?? []) visit(branch);
  };
  visit(nodeConfig.value);
  const endKey = nodeConfig.value.endNodeKey ?? 'end';
  nodes.push({ key: endKey, label: `${t('workflowDesigner.route.endTarget')} · ${endKey}` });
  return nodes;
});
function saveRoute(value: WorkflowRoutePolicy): void {
  if (props.disabled) return;
  const envelope = store.dynamicRouteConfig1 as { value?: WorkflowVue3Node; id?: number | string };
  store.setDynamicRouteConfig({ ...envelope, flag: true, value: { ...envelope.value, routePolicy: readWorkflowRoutePolicy(value) } }); store.setDynamicRoute(false);
}
function saveSubprocess(value: WorkflowSubprocessConfiguration): void {
  if (props.disabled) return;
  const envelope = store.subProcessConfig1 as { value?: WorkflowVue3Node; id?: number | string }; const node: Record<string, unknown> = { ...envelope.value };
  delete node.boundSubprocess;
  delete node.multiInstancePolicy;
  delete node.starterPolicy;
  delete node.childTimeoutPolicy;
  delete node.resultCallbackFieldKey;
  store.setSubProcessConfig({ ...envelope, flag: true, value: { ...node, ...readWorkflowSubprocess(value) } }); store.setSubProcess(false);
}
function saveConnector(value: WorkflowConnectorConfiguration): void {
  if (props.disabled) return;
  const envelope = store.triggerConfig1 as { value?: WorkflowVue3Node; id?: number | string };
  const node = { ...envelope.value }; delete node.boundConnectorHash;
  store.setTriggerConfig({ ...envelope, flag: true, value: { ...node, ...readWorkflowConnector(value) } }); store.setTrigger(false);
}
const editingBusinessCommand = computed(() => (store.triggerConfig1 as { value?: WorkflowVue3Node }).value?.type === 23);
function saveBusinessCommand(value: WorkflowBusinessCommandConfiguration): void {
  if (props.disabled) return;
  const envelope = store.triggerConfig1 as { value?: WorkflowVue3Node; id?: number | string };
  const node = { ...envelope.value }; delete node.boundBusinessActionHash;
  store.setTriggerConfig({ ...envelope, flag: true, value: { ...node, ...readWorkflowBusinessCommand(value) } }); store.setTrigger(false);
}

/** 关闭抄送配置抽屉并丢弃本次未保存选择。 */
function closeCcRecipients(): void {
  store.setCopyer(false);
}

/** 切换来源时恢复该条独立配置，不以第一条覆盖其他来源。 */
function loadAssigneeSource(): void {
  const source = assigneeSources.value[assigneeSourceIndex.value];
  assigneeSourceKind.value = (source?.resolverKindKey ?? 'default') as typeof assigneeSourceKind.value;
  assigneeUserIds.value = Array.isArray(source?.userIds) ? [...source.userIds] as string[] : [];
  assigneeRoleIds.value = Array.isArray(source?.roleIds) ? [...source.roleIds] as string[] : [];
  assigneeTagName.value = typeof source?.tagName === 'string' ? source.tagName : '';
  assigneePositionIds.value = Array.isArray(source?.positionIds) ? [...source.positionIds] as string[] : [];
  assigneeMaximumLevels.value = readInteger(source?.maximumLevels, 3);
  assigneeUnitId.value = typeof source?.unitId === 'string' ? source.unitId : '';
  assigneeFieldKey.value = typeof source?.fieldKey === 'string' ? source.fieldKey : '';
  assigneePreviousNodeKey.value = typeof source?.nodeKey === 'string' ? source.nodeKey : '';
  if (isRecord(source?.selectionPolicy)) {
    const policy = readStarterSelectionPolicy(source.selectionPolicy);
    starterSelectionKey.value = policy.selectionKey; starterSelectionMode.value = policy.modeKey;
    starterSelectionMaximum.value = policy.maximumUsers; starterSelectionRange.value = policy.range.kindKey;
    assigneeUserIds.value = [...policy.range.userIds ?? []]; assigneeRoleIds.value = [...policy.range.roleIds ?? []];
  } else {
    starterSelectionKey.value = `selection-${crypto.randomUUID()}`; starterSelectionMode.value = 'single'; starterSelectionRange.value = 'all'; starterSelectionMaximum.value = 20;
  }
  assigneeAncestorLevel.value = readInteger(source?.ancestorLevel, 1);
  assigneePreviewUsers.value = [];
}

/** 构造正在编辑的单条来源；默认成员由服务端结合审批模式裁定。 */
function buildAssigneeSource(): Record<string, unknown> | undefined {
  if (assigneeSourceKind.value === 'default') return undefined;
  if (assigneeSourceKind.value === 'starter_selected_users') {
    try { return { resolverKindKey: 'starter_selected_users', selectionPolicy: readStarterSelectionPolicy({
      selectionKey: starterSelectionKey.value, modeKey: starterSelectionMode.value,
      maximumUsers: starterSelectionMode.value === 'single' ? 1 : starterSelectionMaximum.value,
      range: { kindKey: starterSelectionRange.value,
        ...(starterSelectionRange.value === 'specified_users' ? { userIds: assigneeUserIds.value } : {}),
        ...(starterSelectionRange.value === 'role_members' ? { roleIds: assigneeRoleIds.value } : {}) }
    }) }; } catch { return undefined; }
  }
  if (assigneeSourceKind.value === 'connector_users')
    return assigneeConnectorFields.value.some(field => field.fieldKey === assigneeFieldKey.value)
      ? { resolverKindKey: 'connector_users', fieldKey: assigneeFieldKey.value } : undefined;
  if (assigneeSourceKind.value === 'form_users' || assigneeSourceKind.value === 'form_units')
    return assigneeReferenceFields.value.some(field => field.fieldKey === assigneeFieldKey.value)
      ? { resolverKindKey: assigneeSourceKind.value, fieldKey: assigneeFieldKey.value } : undefined;
  if (isPreviousActivitySource(assigneeSourceKind.value))
    return assigneePreviousNodes.value.some(node => node.key === assigneePreviousNodeKey.value)
      ? { resolverKindKey: assigneeSourceKind.value, nodeKey: assigneePreviousNodeKey.value } : undefined;
  if (assigneeSourceKind.value === 'initiator') {
    return { resolverKindKey: 'initiator' };
  }
  if (assigneeSourceKind.value === 'specified_users') {
    const userIds = [...new Set(assigneeUserIds.value)];
    if (userIds.length < 1 || userIds.length > 20) {
      return undefined;
    }
    return { resolverKindKey: 'specified_users', userIds };
  }
  if (assigneeSourceKind.value === 'role_members') {
    const roleIds = [...new Set(assigneeRoleIds.value)];
    if (roleIds.length < 1 || roleIds.length > 5) {
      return undefined;
    }
    return { resolverKindKey: 'role_members', roleIds };
  }
  if (assigneeSourceKind.value === 'organization_unit_leader' || assigneeSourceKind.value === 'organization_unit_members') {
    if (!assigneeUnitId.value) {
      return undefined;
    }
    return { resolverKindKey: assigneeSourceKind.value, unitId: assigneeUnitId.value };
  }
  if (assigneeSourceKind.value === 'tag_members') {
    return isTenantSessionContext(session.currentUser) && isPersonnelTag(assigneeTagName.value)
      ? { resolverKindKey: 'tag_members', tagName: assigneeTagName.value } : undefined;
  }
  if (assigneeSourceKind.value === 'position_members') {
    const positionIds = [...new Set(assigneePositionIds.value)];
    return positionIds.length >= 1 && positionIds.length <= 5 ? { resolverKindKey: 'position_members', positionIds } : undefined;
  }
  if (assigneeSourceKind.value === 'initiator_leader_chain') {
    const maximumLevels = assigneeMaximumLevels.value;
    return Number.isInteger(maximumLevels) && maximumLevels >= 1 && maximumLevels <= 20
      ? { resolverKindKey: 'initiator_leader_chain', maximumLevels } : undefined;
  }
  if (assigneeSourceKind.value === 'initiator_primary_unit_leader') {
    return { resolverKindKey: 'initiator_primary_unit_leader' };
  }
  if (assigneeSourceKind.value === 'initiator_direct_manager') return { resolverKindKey: 'initiator_direct_manager' };
  if (assigneeSourceKind.value === 'flow_administrators') return { resolverKindKey: 'flow_administrators' };
  if (assigneeSourceKind.value !== 'initiator_ancestor_unit_leader') return undefined;
  const ancestorLevel = assigneeAncestorLevel.value;
  if (!Number.isInteger(ancestorLevel) || ancestorLevel < 1 || ancestorLevel > 20) {
    return undefined;
  }
  return { resolverKindKey: 'initiator_ancestor_unit_leader', ancestorLevel };
}

/** 合并每条来源的配置，缺省仅在整个策略省略时成立。 */
function buildAssigneePolicy(): { sources: Record<string, unknown>[]; handling?: WorkflowAssigneeHandling } | undefined {
  const source = buildAssigneeSource();
  if (source === undefined) {
    if (assigneeSourceKind.value !== 'default' || assigneeHandling.value === undefined) return undefined;
    const normal = !editingTask.value && !editingVote.value && !editingClaim.value && approvalModeKey.value !== 'single'
      ? { resolverKindKey: 'specified_users', userIds: [...approvalApproverUserIds.value] } : { resolverKindKey: 'initiator' };
    return { sources: [normal], handling: assigneeHandling.value };
  }
  const sources = [...assigneeSources.value];
  sources[assigneeSourceIndex.value] = source;
  return { sources, ...(assigneeHandling.value === undefined ? {} : { handling: assigneeHandling.value }) };
}

/** 先保存当前来源，再进入另一条，防止切换时丢失未保存选择。 */
function selectAssigneeSource(index: number): boolean {
  const policy = buildAssigneePolicy();
  if (!policy && (assigneeSourceKind.value !== 'default' || assigneeSources.value.length > 1)) {
    emit('validation-error', 'client.invalid_workflow_assignee_policy');
    return false;
  }
  assigneeSources.value = policy?.sources ?? [];
  assigneeSourceIndex.value = index;
  loadAssigneeSource();
  return true;
}

/** 来源总数最多八条，与服务端闭合配置保持一致。 */
function addAssigneeSource(): void {
  if (assigneeSources.value.length >= 8 || !selectAssigneeSource(assigneeSourceIndex.value)) return;
  assigneeSources.value.push({ resolverKindKey: 'initiator' });
  assigneeSourceIndex.value = assigneeSources.value.length - 1;
  loadAssigneeSource();
}

/** 显式移除当前来源，其余来源及顺序保持不变。 */
function removeAssigneeSource(): void {
  assigneeSources.value.splice(assigneeSourceIndex.value, 1);
  assigneeSourceIndex.value = Math.max(0, assigneeSourceIndex.value - 1);
  loadAssigneeSource();
}

/** 预览当前办理人策略对发起人的解析结果。 */
async function previewAssigneeScope(): Promise<void> {
  if (dynamicAssignees.value || assigneeHandling.value !== undefined) return;
  assigneePreviewLoading.value = true;
  assigneePreviewError.value = '';
  assigneePreviewUsers.value = [];
  try {
    const selectedPolicy = buildAssigneePolicy();
    if (!selectedPolicy && assigneeSourceKind.value !== 'default') throw new Error('invalid source');
    const assigneePolicy = selectedPolicy ?? (approvalModeKey.value === 'single'
      ? { sources: [{ resolverKindKey: 'initiator' }] }
      : { sources: [{ resolverKindKey: 'specified_users', userIds: approvalApproverUserIds.value }] });
    assigneePreviewUsers.value = await previewWorkflowAssignees(assigneePolicy, undefined, undefined,
      selectedPolicy && approvalModeKey.value !== 'single' ? approvalApproverUserIds.value : []);
    if (assigneePreviewUsers.value.length === 0) {
      assigneePreviewError.value = t('workflowDesigner.assignee.previewEmpty');
    }
  } catch {
    assigneePreviewError.value = t('workflowDesigner.assignee.previewFailed');
  } finally {
    assigneePreviewLoading.value = false;
  }
}

/** 保存审批参与人、收敛方式及超时策略；发布后由服务端固化为步骤快照。 */
function saveApprovalConfiguration(): void {
  if (props.disabled) return;
  try { if (assigneeHandling.value !== undefined) readAssigneeHandling(assigneeHandling.value); }
  catch { emit('validation-error', 'client.invalid_workflow_assignee_policy'); return; }
  const envelope = store.approverConfig1 as { value?: WorkflowVue3Node; id?: number | string };
  const value = { ...envelope.value };
  // 服务端定义不携带原版瞬时展示数组；授权仍由下面的闭合策略决定。
  if (!Array.isArray(value.nodeUserList)) value.nodeUserList = [];
  if (hasStaleAccess(fieldAccess.value, humanDefaults.value, false)) {
    emit('validation-error', 'client.invalid_workflow_definition_draft'); return;
  }
  if (Object.keys(fieldAccess.value).length) value.fieldPolicies = { ...fieldAccess.value };
  else delete value.fieldPolicies;
  if (approvalSignRequired.value) value.signRequired = true; else delete value.signRequired;
  if (approvalCommentRequired.value) value.commentRequired = true; else delete value.commentRequired;
  if (returnTargetNodeKey.value && approvalAllowedActions.value.includes('return')) {
    if (!returnTargets.value.some(previous => previous.id === returnTargetNodeKey.value)) {
      emit('validation-error', 'client.invalid_workflow_approval_policy'); return;
    }
    value.returnTargetNodeKey = returnTargetNodeKey.value;
  } else delete value.returnTargetNodeKey;
  try {
    const names = Object.fromEntries(Object.entries(actionLabels.value).map(([key, label]) => [key, label.trim()]).filter(([, label]) => label));
    if (Object.keys(names).length) value.actionLabels = readWorkflowActions(undefined, names, actionKind.value).actionLabels;
    else delete value.actionLabels;
  } catch { emit('validation-error', 'client.invalid_workflow_approval_policy'); return; }
  if (approvalAllowedActions.value.length === availableHumanActions.value.length) delete value.operationPermissions;
  else value.operationPermissions = Object.fromEntries(availableHumanActions.value.map(key => [key, approvalAllowedActions.value.includes(key)]));
  if (editingClaim.value) {
    const assignees = buildAssigneePolicy();
    if (assignees === undefined && assigneeSourceKind.value !== 'default') { emit('validation-error', 'client.invalid_workflow_assignee_policy'); return; }
    if (assignees === undefined) delete value.assigneePolicy; else value.assigneePolicy = assignees;
    value.claimPolicy = readClaimPolicy({ allowRelease: claimAllowRelease.value });
    delete value.approvalPolicy; delete value.taskPolicy; delete value.votePolicy;
  } else if (editingVote.value) {
    const assignees = buildAssigneePolicy();
    if (assignees === undefined && assigneeSourceKind.value !== 'default') { emit('validation-error', 'client.invalid_workflow_assignee_policy'); return; }
    if (assignees === undefined) delete value.assigneePolicy; else value.assigneePolicy = assignees;
    try { value.votePolicy = readVotePolicy(votePolicy.value); }
    catch { emit('validation-error', 'client.invalid_workflow_vote_policy'); return; }
    delete value.approvalPolicy; delete value.taskPolicy;
  } else if (editingTask.value) {
    const assignees = buildAssigneePolicy();
    if (assignees === undefined && assigneeSourceKind.value !== 'default') { emit('validation-error', 'client.invalid_workflow_assignee_policy'); return; }
    if (assignees === undefined) delete value.assigneePolicy; else value.assigneePolicy = assignees;
    value.taskPolicy = readTaskPolicy({ completionModeKey: taskCompletionMode.value });
    delete value.approvalPolicy;
  } else if (editingGroups.value) {
    if (!saveCurrentGroup()) return;
    try {
      Object.assign(value, readGroupApprovalConfiguration({ groups: approvalGroups.value,
        groupApprovalPolicy: { modeKey: groupGateMode.value,
          ...(groupGateMode.value === 'nOfM' ? { requiredApprovals: groupGateRequired.value } : {}),
          ...(groupGateMode.value === 'percent' ? { requiredPercentage: groupGatePercentage.value } : {}) } }));
    } catch { emit('validation-error', 'client.invalid_workflow_approval_policy'); return; }
    delete value.assigneePolicy; delete value.approvalPolicy;
  } else if (!writeMemberConfiguration(value)) return;
  try {
    const listeners = readWorkflowActivityListeners(activityListeners.value, false, humanEffective.value);
    if (listeners.length) value.listeners = listeners; else delete value.listeners;
  } catch { emit('validation-error', 'client.invalid_workflow_activity_listeners'); return; }
  delete value.resultCallbackOptions;
  if (!resultCallbackField.value) delete value.resultCallbackFieldKey;
  else {
    const grants = isRecord(value.fieldPolicies) ? { ...value.fieldPolicies } : {};
    const field = props.gatewayFields.find(item => item.fieldKey === resultCallbackField.value);
    if (!Object.hasOwn(humanEffective.value, resultCallbackField.value)) grants[resultCallbackField.value] = field?.required ? 'required' : 'editable';
    try {
      if (selectedResultChoices.value) value.resultCallbackOptions = { ...resultOptions.value };
      const key = readWorkflowResultCallback({ ...value, resultCallbackFieldKey: resultCallbackField.value, fieldPolicies: { ...humanDefaults.value, ...grants } },
        editingClaim.value ? 'human.claim' : editingTask.value ? 'human.task' : editingVote.value ? 'human.vote' : editingGroups.value ? 'human.group_approval' : 'human.approval', props.gatewayFields);
      value.resultCallbackFieldKey = key;
      if (Object.keys(grants).length) value.fieldPolicies = grants;
    } catch { emit('validation-error', 'client.invalid_workflow_result_callback'); return; }
  }
  if (!slaEnabled.value) delete value.slaPolicy;
  else {
    try { value.slaPolicy = readWorkflowSlaPolicy({ dueAfterMinutes: slaDueMinutes.value, pauseModeKey: slaPauseMode.value, actionKey: slaAction.value },
      editingClaim.value ? 'human.claim' : editingTask.value ? 'human.task' : editingVote.value ? 'human.vote' : editingGroups.value ? 'human.group_approval' : 'human.approval'); }
    catch { emit('validation-error', 'client.invalid_workflow_sla_policy'); return; }
  }
  if (!timeoutEnabled.value) {
    delete value.timeoutPolicy;
  } else {
    if (!timeoutValid.value) {
      emit('validation-error', 'client.invalid_workflow_timeout_policy');
      return;
    }
    value.timeoutPolicy = timeoutPolicyDraft.value;
  }
  if (activityNextConnector.value) value.childNode = activityNextConnector.value;
  commitFieldDefaults('humanFieldDefaults', humanDefaults.value);
  store.setApproverConfig({ ...envelope, flag: true, value });
  store.setApprover(false);
}

/** 普通审批与组内审批共用同一份来源、人数和比例规则。 */
function writeMemberConfiguration(value: Record<string, unknown>): boolean {
  const assigneePolicy = buildAssigneePolicy();
  if (assigneePolicy === undefined && (assigneeSourceKind.value !== 'default' || assigneeSources.value.length > 1)) {
    emit('validation-error', 'client.invalid_workflow_assignee_policy');
    return false;
  }
  if (assigneePolicy === undefined) {
    delete value.assigneePolicy;
  } else {
    value.assigneePolicy = assigneePolicy;
  }
  if (approvalModeKey.value === 'single') {
    delete value.approvalPolicy;
    if (assigneeSourceKind.value === 'initiator' || assigneeSourceKind.value === 'default') value.settype = 5;
  } else {
    const approvers = [...new Set(approvalApproverUserIds.value)];
    const required = approvalRequiredApprovals.value;
    const percentage = approvalRequiredPercentage.value;
    if (approvers.length > 20 || approvers.length < 2 && assigneePolicy === undefined ||
      (approvalModeKey.value === 'nOfM' &&
        (!Number.isInteger(required) || required <= 1 || required >= (assigneePolicy === undefined ? approvers.length : 20))) ||
      (approvalModeKey.value === 'percent' &&
        (!Number.isInteger(percentage) || percentage < 1 || percentage > 100))) {
      emit('validation-error', 'client.invalid_workflow_approval_policy');
      return false;
    }
    value.approvalPolicy = {
      modeKey: approvalModeKey.value,
      approverUserIds: approvers,
      ...(approvalModeKey.value === 'nOfM' ? { requiredApprovals: required } : {}),
      ...(approvalModeKey.value === 'percent' ? { requiredPercentage: percentage } : {})
    };
    value.nodeUserList = approvers.map(id => ({ id, type: 'user',
      name: ccCandidates.value.find(candidate => candidate.id === id)?.displayName ?? id }));
    value.settype = 1;
    value.examineMode = approvalModeKey.value === 'any' ? 3 : approvalModeKey.value === 'all' ? 2 : 1;
  }
  return true;
}

/** 关闭审批配置并丢弃未保存输入。 */
function closeApprovalConfiguration(): void {
  store.setApprover(false);
}

/** 从不可信设计器配置读取整数，非法值回落到安全默认值。 */
function readInteger(value: unknown, fallback: number): number {
  return Number.isInteger(value) ? Number(value) : fallback;
}

/** 识别普通对象，避免把数组或空值当成策略配置。 */
function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

/** 画布摘要只解释同一份闭合配置，来源人数在真实激活时决定。 */
function approvalPresentation(node: WorkflowVue3Node): { text: string; error: boolean; tip: string } {
  try {
    if (Number(node.type) === 21) {
      const config = readGroupApprovalConfiguration(node);
      return { text: t('workflowDesigner.groups.summary', { count: config.groups.length }) + ' · ' + t(`workflowDesigner.approval.${config.groupApprovalPolicy.modeKey}`), error: false, tip: '' };
    }
    const policy = node.approvalPolicy === undefined ? undefined : readApprovalPolicy(node.approvalPolicy, node.assigneePolicy);
    const sources = node.assigneePolicy === undefined ? [] : readAssigneePolicy(node.assigneePolicy).sources as Record<string, unknown>[];
    const labels: Record<string, string> = {
      initiator: t('workflowDesigner.assignee.initiator'), specified_users: t('workflowDesigner.assignee.specifiedUsers'),
      role_members: t('workflowDesigner.assignee.roleMembers'), organization_unit_leader: t('workflowDesigner.assignee.unitLeader'),
      initiator_primary_unit_leader: t('workflowDesigner.assignee.primaryUnitLeader'),
      initiator_direct_manager: t('workflowDesigner.assignee.directManager'),
      flow_administrators: t('workflowDesigner.assignee.flowAdministrators'),
      initiator_ancestor_unit_leader: t('workflowDesigner.assignee.initiatorAncestorUnitLeader'),
      connector_users: t('workflowDesigner.assignee.connectorUsers'),
      tag_members: t('workflowDesigner.assignee.tagMembers'),
      position_members: t('workflowDesigner.assignee.positionMembers'), organization_unit_members: t('workflowDesigner.assignee.unitMembers'),
      initiator_leader_chain: t('workflowDesigner.assignee.leaderChain')
    };
    const parts = sources.map(source => source.resolverKindKey === 'tag_members'
      ? labels.tag_members + ' · ' + String(source.tagName) : labels[String(source.resolverKindKey)]);
    const users = policy?.approverUserIds as string[] | undefined;
    if (users?.length) parts.push(t('workflowDesigner.assignee.specifiedCount', { count: users.length }));
    if (parts.length === 0) parts.push(labels.initiator!);
    if (Number(node.type) === 18) {
      const task = readTaskPolicy(node.taskPolicy);
      parts.push(t(`workflowDesigner.tasks.${task.completionModeKey}`));
    }
    if (Number(node.type) === 17) {
      const claim = readClaimPolicy(node.claimPolicy);
      parts.push(t(claim.allowRelease ? 'workflowDesigner.claims.releaseAllowed' : 'workflowDesigner.claims.releaseDisabled'));
    }
    if (Number(node.type) === 19) {
      const vote = readVotePolicy(node.votePolicy);
      parts.push(t('workflowDesigner.votes.thresholds', { participation: vote.participationPercentage, approval: vote.approvalPercentage }));
    }
    if (policy) {
      const modes: Record<string, string> = { all: t('workflowDesigner.approval.all'), any: t('workflowDesigner.approval.any'),
        nOfM: t('workflowDesigner.approval.nOfM'), percent: t('workflowDesigner.approval.percent'), sequential: t('workflowDesigner.approval.sequential') };
      parts.push(modes[String(policy.modeKey)]!);
      if (policy.modeKey === 'percent') parts.push(new Intl.NumberFormat(undefined, { style: 'percent' }).format(Number(policy.requiredPercentage)/100));
    }
    return { text: parts.join(' · '), error: false, tip: '' };
  } catch {
    const tip = t('workflowDesigner.assignee.configurationInvalid');
    return { text: tip, error: true, tip };
  }
}

/** 排他和包容分支共用条件抽屉。发起人条件只保存范围，结果由服务端判断。 */
function saveGatewayCondition(): void {
  const condition = gatewayCondition.value;
  const field = selectedGatewayField.value;
  if (condition?.isDefault === true) {
    store.setCondition(false);
    return;
  }
  if (condition !== undefined && gatewayAdvanced.value) {
    try {
      const expression = readWorkflowCondition(gatewayExpression.value, 0, readInitiatorScope);
      const { fieldKey: _field, operator: _operator, value: _value, ...rest } = condition;
      commitGatewayCondition({ ...rest, condition: expression });
      store.setCondition(false);
    } catch { emit('validation-error', 'client.invalid_workflow_gateway'); }
    return;
  }
  if (condition === undefined || field === undefined || gatewayOperator.value === '') {
    emit('validation-error', 'client.invalid_workflow_gateway');
    return;
  }
  const isEmptyOperator = ['isEmpty', 'isNotEmpty'].includes(gatewayOperator.value);
  let value: string | number | boolean = gatewayValue.value;
  if (field.fieldTypeKey === 'integer' && !isEmptyOperator) {
    value = Number(gatewayValue.value);
    if (String(gatewayValue.value).trim() === '' || !Number.isSafeInteger(value)) {
      emit('validation-error', 'client.invalid_workflow_gateway');
      return;
    }
  } else if (field.fieldTypeKey === 'switch' && !isEmptyOperator) {
    value = gatewayValue.value === true || gatewayValue.value === 'true';
  } else if (!isEmptyOperator) {
    value = String(gatewayValue.value);
    if (value.length === 0) {
      emit('validation-error', 'client.invalid_workflow_gateway');
      return;
    }
  }
  commitGatewayCondition({
      ...condition,
      condition: undefined,
      branchKey: typeof condition.branchKey === 'string' ? condition.branchKey : condition.id,
      fieldKey: field.fieldKey,
      operator: gatewayOperator.value,
      ...(isEmptyOperator ? { value: undefined } : { value })
  });
  store.setCondition(false);
}

/** 原组件信封保存整个网关；只替换选定条件，兄弟分支及公共后继保持原拓扑。 */
function commitGatewayCondition(condition: WorkflowVue3Node, remote?: WorkflowConnectorConfiguration): void {
  const envelope = store.conditionsConfig1 as { value?: WorkflowVue3Node; priorityLevel?: number; id?: number | string };
  const gateway = envelope.value;
  const value = gateway?.conditionNodes === undefined ? condition : {
    ...gateway, conditionNodes: gateway.conditionNodes.map(item => item.priorityLevel === envelope.priorityLevel ? condition : item)
  };
  store.setConditionsConfig({ ...envelope, flag: true, value: remote
    ? configureNextConnector(value, remote, t('workflowDesigner.connector.decision')) : value });
}

/** 首次配置在网关前插入一个同步触发器；复用时只更新选中分支。 */
function applyRemoteDecision(key: string, config?: WorkflowConnectorConfiguration): void {
  const current = gatewayCondition.value;
  if (props.disabled || !current || current.isDefault || !gatewayContainer.value?.conditionNodes ||
    !props.gatewayFields.some(field => field.fieldKey === key && field.fieldTypeKey === 'switch')) return;
  const { condition: _old, ...rest } = current;
  commitGatewayCondition({ ...rest, branchKey: current.branchKey ?? current.id, fieldKey: key, operator: 'equals', value: true }, config);
  store.setCondition(false);
}

/** 关闭条件配置抽屉并丢弃未保存修改。 */
function closeGatewayCondition(): void {
  store.setCondition(false);
}

/** Workflow-Vue3 编辑树是纯 JSON 契约，使用 JSON 克隆可安全跨越 Vue Proxy 边界。 */
function cloneWorkflowTree(value: WorkflowVue3Node): WorkflowVue3Node {
  return JSON.parse(serializeWorkflowTree(value)) as WorkflowVue3Node;
}

/** 将流程树转换为稳定 JSON，用于克隆以及阻断等价模型的重复回写。 */
function serializeWorkflowTree(value: WorkflowVue3Node): string {
  return JSON.stringify(value);
}

/** 序列化可持久化流程语义，并忽略复制设计器挂载时自动补充的瞬时界面状态。 */
function serializeComparableWorkflowTree(value: WorkflowVue3Node): string {
  return JSON.stringify(value, (key, child) => transientDesignerKeys.has(key) ? undefined : child);
}

function openWithdrawalPolicy(): void {
  const policy = nodeConfig.value.withdrawalPolicy === undefined ? { modeKey: 'disabled' as const } : readWithdrawalPolicy(nodeConfig.value.withdrawalPolicy);
  withdrawalMode.value = policy.modeKey; withdrawalNodeKeys.value = policy.modeKey === 'at_active_nodes' ? [...policy.nodeKeys] : [];
  withdrawalDrawer.value = true;
}
function openAdministrators(): void {
  try { administratorUserIds.value = readFlowAdministratorUserIds(nodeConfig.value.administratorUserIds ?? []); administratorDrawer.value = true; }
  catch { emit('validation-error', 'client.invalid_workflow_administrators'); }
}
function saveAdministrators(ids: string[]): void {
  if (props.disabled) return;
  const next = { ...nodeConfig.value }; const selected = readFlowAdministratorUserIds(ids);
  if (selected.length) next.administratorUserIds = selected; else delete next.administratorUserIds;
  nodeConfig.value = next; administratorDrawer.value = false;
}
function saveWithdrawalPolicy(): void {
  try {
    const policy = readWithdrawalPolicy({ modeKey: withdrawalMode.value, ...(withdrawalMode.value === 'at_active_nodes' ? { nodeKeys: withdrawalNodeKeys.value } : {}) });
    if (policy.modeKey === 'at_active_nodes' && policy.nodeKeys.some(key => !withdrawalNodes.value.some(node => node.key === key))) throw new Error('client.invalid_workflow_withdrawal_policy');
    const next = { ...nodeConfig.value };
    if (policy.modeKey === 'disabled') delete next.withdrawalPolicy; else next.withdrawalPolicy = policy;
    nodeConfig.value = next; withdrawalDrawer.value = false;
  } catch { emit('validation-error', 'client.invalid_workflow_withdrawal_policy'); }
}

function setWorkflowKind(value: unknown): void {
  if (!props.disabled && (value === 'approval' || value === 'automation'))
    nodeConfig.value = { ...nodeConfig.value, workflowKindKey: value };
}

function readDraft(): WorkflowDefinitionDraft {
  try {
    const draft = fromWorkflowVue3Tree(nodeConfig.value);
    emit('update:draft', draft);
    return draft;
  } catch (error: unknown) {
    emit('validation-error', error instanceof Error
      ? error.message
      : 'client.invalid_workflow_definition_draft');
    throw error;
  }
}

defineExpose({ readDraft });
</script>

<template>
  <section class="workflow-vue3-adapter dingflow-design" data-testid="workflow-vue3-designer">
    <label>
      {{ t('workflowDesigner.kind.label') }}
      <el-select :model-value="nodeConfig.workflowKindKey ?? 'approval'" :disabled="disabled"
        :aria-label="t('workflowDesigner.kind.label')" style="width: 180px" @update:model-value="setWorkflowKind">
        <el-option value="approval" :label="t('workflowDesigner.kind.approval')" />
        <el-option value="automation" :label="t('workflowDesigner.kind.automation')" />
      </el-select>
    </label>
    <el-button :disabled="disabled" data-testid="workflow-withdrawal-open" @click="openWithdrawalPolicy">{{ t('workflowDesigner.withdrawal.title') }}</el-button>
    <el-button :disabled="disabled" data-testid="workflow-administrators-open" @click="openAdministrators">{{ t('workflowDesigner.administrators.title') }}</el-button>
    <div v-if="removalBlockers.length" ref="removalNotice" data-testid="workflow-removal-blocked">
      <ElAlert :title="t('workflowDesigner.removal.blocked')" type="warning" @close="removalBlockers = []">
        <ul>
          <li v-for="(blocker, index) in removalBlockers" :key="index">
            {{ t(`workflowDesigner.removal.${blocker.kind}`, { source: blocker.source, target: blocker.target }) }}
          </li>
        </ul>
      </ElAlert>
    </div>
    <div class="workflow-vue3-adapter__canvas" :class="{ 'is-disabled': disabled }">
      <node-wrap v-model:node-config="nodeConfig" />
      <div class="end-node">
        <div class="end-node-circle" />
        <div class="end-node-text">流程结束</div>
      </div>
    </div>
  </section>
  <ElDrawer :model-value="Boolean(dependencyNodeKey)" :title="t('workflowDesigner.dependencies.title')" size="min(560px, 94vw)" @update:model-value="dependencyNodeKey = ''">
    <p>{{ t('workflowDesigner.dependencies.help') }}</p>
    <ElSelect v-if="dependencyNodeKey" data-testid="workflow-dependency-selection" v-model="dependencyKeys" multiple :multiple-limit="16" :disabled="disabled" :aria-label="t('workflowDesigner.dependencies.title')" :no-data-text="t('workflowDesigner.dependencies.none')" style="width: 100%">
      <ElOption v-for="node in dependencyNodes" :key="node.id" :value="node.id!" :label="`${node.nodeName ?? node.id} (${node.id})`" />
      <ElOption v-for="key in unavailableDependencyKeys" :key="key" :value="key" :label="t('workflowDesigner.dependencies.unavailable', { key })" />
    </ElSelect>
    <p v-if="dependencyError" role="alert">{{ t('workflowDesigner.dependencies.invalid') }}</p>
    <ElButton :disabled="disabled" data-testid="workflow-save-dependencies" @click="saveDependencies">{{ t('workflowDesigner.timeout.confirm') }}</ElButton>
  </ElDrawer>
  <ElDrawer :model-value="store.triggerDrawer" :title="t(editingBusinessCommand ? 'workflowDesigner.businessCommand.title' : 'workflowDesigner.connector.title')" size="min(760px, 94vw)" @update:model-value="store.setTrigger($event)">
    <WorkflowBusinessCommandEditor v-if="store.triggerDrawer && editingBusinessCommand" :model-value="(store.triggerConfig1 as { value?: WorkflowVue3Node }).value" :disabled="disabled" @save="saveBusinessCommand" @cancel="store.setTrigger(false)" />
    <WorkflowConnectorEditor v-else-if="store.triggerDrawer" :asynchronous="Number(triggerNode?.type) === 11" :model-value="triggerNode" :route-start="triggerNode?.childNode" :end-key="connectorEndKey(triggerNode?.id)" :fields="gatewayFields" :disabled="disabled" @save="saveConnector" @cancel="store.setTrigger(false)" />
  </ElDrawer>
  <ElDrawer :model-value="store.dynamicRouteDrawer" :title="t('workflowDesigner.route.title')" size="min(760px, 94vw)" @update:model-value="store.setDynamicRoute($event)">
    <WorkflowRouteEditor v-if="store.dynamicRouteDrawer" :model-value="(store.dynamicRouteConfig1 as { value?: WorkflowVue3Node }).value?.routePolicy"
      :fields="gatewayFields" :nodes="routeTargets" :disabled="disabled" @save="saveRoute" @cancel="store.setDynamicRoute(false)" />
  </ElDrawer>
  <ElDrawer v-if="collaborationNode" :key="collaborationNode.id" :model-value="true" :title="t('workflowDesigner.collaboration.title')" size="min(680px, 94vw)" @close="collaborationNode = undefined">
    <WorkflowCollaborationEditor v-if="collaborationNode" :model-value="collaborationNode" :definition-id="definitionId" :form-version-id="formVersionId"
      :can-read="canReadCollaboration" :disabled="disabled" @save="saveCollaboration" @cancel="collaborationNode = undefined" />
  </ElDrawer>
  <ElDrawer :model-value="store.subProcessDrawer" :title="t('workflowDesigner.subprocess.title')" size="min(760px, 94vw)" @update:model-value="store.setSubProcess($event)">
    <WorkflowSubprocessEditor v-if="store.subProcessDrawer" :model-value="(store.subProcessConfig1 as { value?: WorkflowVue3Node }).value" :parent-definition-id="definitionId" :fields="gatewayFields" :targets="subprocessTimeoutTargets" :disabled="disabled" @save="saveSubprocess" @cancel="store.setSubProcess(false)" />
  </ElDrawer>
  <ElDrawer :model-value="store.delayDrawer" :title="t('workflowDesigner.delay.title')" size="min(560px, 94vw)" @update:model-value="store.setDelay($event)">
    <WorkflowDelayPolicyEditor v-if="store.delayDrawer" :model-value="(store.delayConfig1 as { value?: WorkflowVue3Node }).value?.delayPolicy"
      :fields="gatewayFields" :disabled="disabled" @save="saveDelay" @cancel="store.setDelay(false)" />
  </ElDrawer>
  <ElDrawer :model-value="store.modifyDataDrawer" :title="t('workflowDesigner.fieldActivity.modify')" size="min(760px, 94vw)" @update:model-value="store.setModifyData($event)">
    <WorkflowFieldMutationEditor v-if="store.modifyDataDrawer" :model-value="(store.modifyDataConfig1 as { value?: WorkflowVue3Node }).value" kind="data.modify" :fields="gatewayFields" :disabled="disabled" @save="saveField($event, false)" @cancel="store.setModifyData(false)" />
  </ElDrawer>
  <ElDrawer :model-value="store.deleteDataDrawer" :title="t('workflowDesigner.fieldActivity.clear')" size="min(760px, 94vw)" @update:model-value="store.setDeleteData($event)">
    <WorkflowFieldMutationEditor v-if="store.deleteDataDrawer" :model-value="(store.deleteDataConfig1 as { value?: WorkflowVue3Node }).value" kind="data.clear" :fields="gatewayFields" :disabled="disabled" @save="saveField($event, true)" @cancel="store.setDeleteData(false)" />
  </ElDrawer>
  <ElDrawer :model-value="store.promoterDrawer" :title="t('workflowDesigner.access.title')" size="min(560px, 94vw)" @close="store.setPromoter(false)">
    <label>{{ t('workflowDesigner.access.limited') }} <ElSwitch v-model="restrictStart" :disabled="disabled" data-testid="workflow-restrict-start" /></label>
    <WorkflowCcRecipientPolicyEditor v-if="store.promoterDrawer && restrictStart" start-access :model-value="startAccess" :fields="[]" :previous-nodes="[]"
      :disabled="disabled" @save="saveStartAccess" @cancel="store.setPromoter(false)" />
    <div v-else>
      <p>{{ t('workflowDesigner.assignee.selectionAll') }}</p>
      <ElButton type="primary" :disabled="disabled" @click="saveStartAccess()">{{ t('workflowDesigner.businessCommand.save') }}</ElButton>
    </div>
  </ElDrawer>
  <el-drawer v-model="administratorDrawer" :title="t('workflowDesigner.administrators.title')" size="min(560px, 94vw)">
    <WorkflowFlowAdministratorEditor v-if="administratorDrawer" :user-ids="administratorUserIds" :disabled="disabled"
      @save="saveAdministrators" @cancel="administratorDrawer = false" />
  </el-drawer>
  <el-drawer v-model="withdrawalDrawer" :title="t('workflowDesigner.withdrawal.title')" size="min(560px, 94vw)">
    <div class="workflow-timeout-form">
      <p>{{ t('workflowDesigner.withdrawal.help') }}</p>
      <el-select v-model="withdrawalMode" data-testid="workflow-withdrawal-mode">
        <el-option v-for="mode in (['disabled', 'before_any_human_action', 'at_active_nodes'] as const)" :key="mode" :value="mode" :label="t(`workflowDesigner.withdrawal.${mode}`)" />
      </el-select>
      <el-select v-if="withdrawalMode === 'at_active_nodes'" v-model="withdrawalNodeKeys" multiple :multiple-limit="16" data-testid="workflow-withdrawal-nodes">
        <el-option v-for="node in withdrawalNodes" :key="node.key" :value="node.key" :label="node.label" />
      </el-select>
    </div>
    <template #footer><el-button type="primary" data-testid="workflow-withdrawal-save" @click="saveWithdrawalPolicy">{{ t('workflowDesigner.withdrawal.save') }}</el-button></template>
  </el-drawer>
  <el-drawer
    :model-value="store.copyerDrawer"
    title="选择抄送人"
    size="min(520px, 94vw)"
    @close="closeCcRecipients"
  >
    <el-select v-model="ccRecipientMode" :disabled="disabled" :aria-label="t('workflowDesigner.cc.mode')" data-testid="workflow-cc-mode">
      <el-option value="users" :label="t('workflowDesigner.cc.users')" /><el-option value="policy" :label="t('workflowDesigner.cc.policy')" />
    </el-select>
    <WorkflowFieldAccessEditor v-if="store.copyerDrawer" v-model="ccAccess" v-model:defaults="ccDefaults"
      :fields="gatewayFields" :disabled="disabled" cc />
    <WorkflowActivityListenerEditor v-if="store.copyerDrawer" v-model="ccListeners" :owner-access="ccEffective" :fields="gatewayFields" :route-start="ccNextConnector ?? copyNode?.childNode" :end-key="connectorEndKey(copyNode?.id)" :allow-sync="enabledNodeTypes.includes('integration.trigger')" copy-node :disabled="disabled" />
    <WorkflowNextConnector v-if="store.copyerDrawer && enabledNodeTypes.includes('integration.trigger')"
      :end-key="connectorEndKey(copyNode?.id)" :child="ccNextConnector ?? (store.copyerConfig1 as { value?: WorkflowVue3Node }).value?.childNode"
      :fields="gatewayFields" :disabled="disabled" @change="ccNextConnector = $event" />
    <WorkflowCcRecipientPolicyEditor v-if="store.copyerDrawer && ccRecipientMode === 'policy'" :model-value="ccRecipientPolicy" :disabled="disabled"
      :connector-fields="ccConnectorFields"
      :fields="assigneeReferenceFields" :previous-nodes="ccPreviousNodes" @save="saveCcPolicy" @cancel="closeCcRecipients" />
    <el-select v-if="ccRecipientMode === 'users'"
      v-model="ccRecipientUserIds"
      data-testid="workflow-cc-recipient-select"
      multiple
      filterable
      :multiple-limit="20"
      :loading="ccCandidatesLoading"
      placeholder="请选择 1–20 名抄送人"
      style="width: 100%"
    >
      <el-option
        v-for="candidate in ccCandidates"
        :key="candidate.id"
        :label="`${candidate.displayName} (${candidate.username})`"
        :value="candidate.id"
      />
    </el-select>
    <template v-if="ccRecipientMode === 'users'">
      <ElButton v-if="ccMore || ccFailed" text :disabled="ccCandidatesLoading || disabled" data-testid="workflow-more-cc" @click="loadCcCandidates(true)">
        {{ t('workflowDesigner.assignee.more', { kind: t('workflowDesigner.assignee.specifiedUsers') }) }}
      </ElButton>
      <span v-if="ccFailed" role="alert">{{ t('workflowDesigner.assignee.candidatesUnavailable') }}</span>
    </template>
    <template #footer>
      <el-button @click="closeCcRecipients">取消</el-button>
      <el-button v-if="ccRecipientMode === 'users'" type="primary" :disabled="ccRecipientUserIds.length === 0" @click="saveCcRecipients">
        确定
      </el-button>
    </template>
  </el-drawer>
  <el-drawer
    :model-value="store.approverDrawer"
    :title="t('workflowDesigner.approval.title')"
    size="min(560px, 94vw)"
    @close="closeApprovalConfiguration"
  >
    <div class="workflow-timeout-form">
      <section v-if="editingGroups" class="workflow-group-editor">
        <label><span>{{ t('workflowDesigner.groups.current') }}</span>
          <el-select :model-value="approvalGroupIndex" data-testid="workflow-group-select" @update:model-value="selectApprovalGroup">
            <el-option v-for="(group, index) in approvalGroups" :key="String(group.groupKey)" :value="index" :label="String(group.groupName ?? group.groupKey)" />
          </el-select>
        </label>
        <label><span>{{ t('workflowDesigner.groups.key') }}</span><el-input v-if="approvalGroups[approvalGroupIndex]" :model-value="String(approvalGroups[approvalGroupIndex]!.groupKey ?? '')" @update:model-value="approvalGroups[approvalGroupIndex]!.groupKey = $event" data-testid="workflow-group-key" /></label>
        <label><span>{{ t('workflowDesigner.groups.name') }}</span><el-input v-if="approvalGroups[approvalGroupIndex]" :model-value="String(approvalGroups[approvalGroupIndex]!.groupName ?? '')" @update:model-value="approvalGroups[approvalGroupIndex]!.groupName = $event" data-testid="workflow-group-name" /></label>
        <el-button :disabled="approvalGroups.length >= 8" data-testid="workflow-group-add" @click="addApprovalGroup">{{ t('workflowDesigner.groups.add') }}</el-button>
        <el-button :disabled="approvalGroups.length <= 2" @click="removeApprovalGroup">{{ t('workflowDesigner.groups.remove') }}</el-button>
        <label><span>{{ t('workflowDesigner.groups.gate') }}</span>
          <el-select v-model="groupGateMode" data-testid="workflow-group-gate">
            <el-option v-for="mode in (['all', 'any', 'nOfM', 'percent'] as const)" :key="mode" :value="mode" :label="t(`workflowDesigner.approval.${mode}`)" />
          </el-select>
        </label>
        <label v-if="groupGateMode === 'nOfM'"><span>{{ t('workflowDesigner.groups.required') }}</span><el-input-number v-model="groupGateRequired" :min="2" :max="Math.max(2, approvalGroups.length - 1)" /></label>
        <label v-if="groupGateMode === 'percent'"><span>{{ t('workflowDesigner.approval.percentage') }}</span><el-input-number v-model="groupGatePercentage" :min="1" :max="100" /></label>
        <p>{{ t('workflowDesigner.groups.help') }}</p>
      </section>
      <div class="workflow-assignee-sources" :aria-label="t('workflowDesigner.assignee.sources')">
        <el-button v-for="(_, index) in assigneeSources" :key="index"
          :type="index === assigneeSourceIndex ? 'primary' : 'default'"
          :data-testid="`workflow-assignee-source-${index}`" :aria-pressed="index === assigneeSourceIndex"
          @click="selectAssigneeSource(index)">{{ t('workflowDesigner.assignee.sourceNumber', { number: index + 1 }) }}</el-button>
        <el-button data-testid="workflow-assignee-add-source" :disabled="assigneeSources.length >= 8" @click="addAssigneeSource">{{ t('workflowDesigner.assignee.addSource') }}</el-button>
        <el-button v-if="assigneeSources.length > 0" data-testid="workflow-assignee-remove-source" @click="removeAssigneeSource">{{ t('workflowDesigner.assignee.removeSource') }}</el-button>
      </div>
      <label>
        <span>办理人来源</span>
        <el-select v-model="assigneeSourceKind" data-testid="workflow-assignee-source-kind">
          <el-option :label="t('workflowDesigner.assignee.defaultMembers')" value="default" :disabled="assigneeSources.length > 1" />
          <el-option label="流程发起人" value="initiator" />
          <el-option label="指定用户" value="specified_users" />
          <el-option :label="t('workflowDesigner.assignee.flowAdministrators')" value="flow_administrators" />
          <el-option label="角色成员" value="role_members" />
          <el-option label="机构负责人" value="organization_unit_leader" />
          <el-option label="发起人主部门负责人" value="initiator_primary_unit_leader" />
          <el-option :label="t('workflowDesigner.assignee.directManager')" value="initiator_direct_manager" />
          <el-option :label="t('workflowDesigner.assignee.initiatorAncestorUnitLeader')" value="initiator_ancestor_unit_leader" />
          <el-option :label="t('workflowDesigner.assignee.tagMembers')" value="tag_members" :disabled="!isTenantSessionContext(session.currentUser)" />
          <el-option :label="t('workflowDesigner.assignee.positionMembers')" value="position_members" />
          <el-option :label="t('workflowDesigner.assignee.unitMembers')" value="organization_unit_members" />
          <el-option :label="t('workflowDesigner.assignee.leaderChain')" value="initiator_leader_chain" />
          <el-option :label="t('workflowDesigner.assignee.connectorUsers')" value="connector_users" />
          <el-option :label="t('workflowDesigner.assignee.formUsers')" value="form_users" />
          <el-option :label="t('workflowDesigner.assignee.formUnits')" value="form_units" />
          <el-option :label="t('workflowDesigner.assignee.previousActors')" value="previous_node_actors" />
          <el-option :label="t('workflowDesigner.assignee.previousParticipants')" value="previous_node_participants" />
          <el-option :label="t('workflowDesigner.assignee.starterSelected')" value="starter_selected_users" />
        </el-select>
      </label>
      <p v-if="assigneeSourceKind === 'default'">{{ t('workflowDesigner.assignee.defaultMembersHelp') }}</p>
      <template v-if="assigneeSourceKind === 'starter_selected_users'">
        <label><span>{{ t('workflowDesigner.assignee.selectionKey') }}</span><el-input v-model="starterSelectionKey" maxlength="128" data-testid="workflow-starter-selection-key" /></label>
        <label><span>{{ t('workflowDesigner.assignee.selectionMode') }}</span><el-select v-model="starterSelectionMode" data-testid="workflow-starter-selection-mode">
          <el-option :label="t('workflowDesigner.assignee.selectionSingle')" value="single" /><el-option :label="t('workflowDesigner.assignee.selectionMultiple')" value="multiple" />
        </el-select></label>
        <label v-if="starterSelectionMode === 'multiple'"><span>{{ t('workflowDesigner.assignee.selectionMaximum') }}</span><el-input-number v-model="starterSelectionMaximum" :min="1" :max="20" data-testid="workflow-starter-selection-maximum" /></label>
        <label><span>{{ t('workflowDesigner.assignee.selectionRange') }}</span><el-select v-model="starterSelectionRange" data-testid="workflow-starter-selection-range">
          <el-option :label="t('workflowDesigner.assignee.selectionAll')" value="all" /><el-option :label="t('workflowDesigner.assignee.selectionUsers')" value="specified_users" /><el-option :label="t('workflowDesigner.assignee.selectionRoles')" value="role_members" />
        </el-select></label>
      </template>
      <label v-if="assigneeSourceKind === 'connector_users' || assigneeSourceKind === 'form_users' || assigneeSourceKind === 'form_units'">
        <span>{{ t('workflowDesigner.assignee.referenceField') }}</span>
        <small v-if="assigneeSourceKind === 'connector_users'">{{ t('workflowDesigner.assignee.connectorHelp') }}</small>
        <el-select v-model="assigneeFieldKey" data-testid="workflow-assignee-field">
          <el-option v-for="field in (assigneeSourceKind === 'connector_users' ? assigneeConnectorFields : assigneeReferenceFields)" :key="field.fieldKey" :label="field.fieldKey" :value="field.fieldKey" />
        </el-select>
      </label>
      <label v-if="isPreviousActivitySource(assigneeSourceKind)">
        <span>{{ t('workflowDesigner.assignee.previousNode') }}</span>
        <el-select v-model="assigneePreviousNodeKey" data-testid="workflow-assignee-previous-node">
          <el-option v-for="node in assigneePreviousNodes" :key="node.key" :label="node.label" :value="node.key" />
        </el-select>
      </label>
      <p v-if="assigneeSourceKind === 'previous_node_participants'">{{ t('workflowDesigner.assignee.participantsHelp') }}</p>
      <label v-if="assigneeSourceKind === 'initiator_ancestor_unit_leader'">
        <span>{{ t('workflowDesigner.assignee.ancestorLevel') }}</span>
        <el-input-number
          v-model="assigneeAncestorLevel"
          data-testid="workflow-assignee-ancestor-level"
          :min="1"
          :max="20"
        />
      </label>
      <label v-if="assigneeSourceKind === 'specified_users' || assigneeSourceKind === 'starter_selected_users' && starterSelectionRange === 'specified_users'">
        <span>指定用户</span>
        <el-select v-model="assigneeUserIds" multiple filterable :multiple-limit="20" :loading="ccCandidatesLoading" data-testid="workflow-assignee-users">
          <el-option v-for="candidate in ccCandidates" :key="candidate.id" :label="`${candidate.displayName} (${candidate.username})`" :value="candidate.id" />
        </el-select>
      </label>
      <label v-if="assigneeSourceKind === 'role_members' || assigneeSourceKind === 'starter_selected_users' && starterSelectionRange === 'role_members'">
        <span>角色</span>
        <el-select v-model="assigneeRoleIds" multiple filterable :multiple-limit="5" :loading="roleCandidatesLoading" data-testid="workflow-assignee-roles">
          <el-option v-for="candidate in roleCandidates" :key="candidate.id" :label="`${candidate.name} (${candidate.code})`" :value="candidate.id" />
        </el-select>
      </label>
      <label v-if="assigneeSourceKind === 'organization_unit_leader' || assigneeSourceKind === 'organization_unit_members'">
        <span>机构单元</span>
        <el-select v-model="assigneeUnitId" filterable :loading="organizationUnitCandidatesLoading" data-testid="workflow-assignee-unit">
          <el-option v-for="candidate in organizationUnitCandidates" :key="candidate.id" :label="`${candidate.name} (${candidate.code})`" :value="candidate.id" />
        </el-select>
      </label>
      <label v-if="assigneeSourceKind === 'tag_members'">
        {{ t('workflowDesigner.assignee.tagMembers') }}
        <el-input v-model="assigneeTagName" :maxlength="32" data-testid="workflow-assignee-tag" :aria-label="t('workflowDesigner.assignee.tagMembers')" />
        <small>{{ t('workflowDesigner.assignee.tagHelp') }}</small>
      </label>
      <label v-if="assigneeSourceKind === 'position_members'">
        <span>{{ t('workflowDesigner.assignee.positions') }}</span>
        <el-select v-model="assigneePositionIds" multiple filterable :multiple-limit="5" :loading="positionCandidatesLoading" data-testid="workflow-assignee-positions">
          <el-option v-for="candidate in positionCandidates" :key="candidate.id" :label="`${candidate.name} (${candidate.code})`" :value="candidate.id" />
        </el-select>
      </label>
      <label v-if="assigneeSourceKind === 'initiator_leader_chain'">
        <span>{{ t('workflowDesigner.assignee.maximumLevels') }}</span>
        <el-input-number v-model="assigneeMaximumLevels" :min="1" :max="20" data-testid="workflow-assignee-maximum-levels" />
      </label>
      <ElButton v-if="ccMore || ccFailed" text :disabled="ccCandidatesLoading || disabled" data-testid="workflow-more-cc" @click="loadCcCandidates(true)">
        {{ t('workflowDesigner.assignee.more', { kind: t('workflowDesigner.assignee.specifiedUsers') }) }}
      </ElButton>
      <span v-if="ccFailed" role="alert">{{ t('workflowDesigner.assignee.candidatesUnavailable') }}</span>
      <ElButton v-if="roleMore || roleFailed" text :disabled="roleCandidatesLoading || disabled" data-testid="workflow-more-role" @click="loadRoleCandidates(true)">
        {{ t('workflowDesigner.assignee.more', { kind: t('workflowDesigner.assignee.roleMembers') }) }}
      </ElButton>
      <span v-if="roleFailed" role="alert">{{ t('workflowDesigner.assignee.candidatesUnavailable') }}</span>
      <ElButton v-if="organizationUnitMore || organizationUnitFailed" text :disabled="organizationUnitCandidatesLoading || disabled" data-testid="workflow-more-organizationUnit" @click="loadOrganizationUnitCandidates(true)">
        {{ t('workflowDesigner.assignee.more', { kind: t('workflowDesigner.assignee.unitMembers') }) }}
      </ElButton>
      <span v-if="organizationUnitFailed" role="alert">{{ t('workflowDesigner.assignee.candidatesUnavailable') }}</span>
      <ElButton v-if="positionMore || positionCandidatesError" text :disabled="positionCandidatesLoading || disabled" data-testid="workflow-more-position" @click="loadPositionCandidates(true)">
        {{ t('workflowDesigner.assignee.more', { kind: t('workflowDesigner.assignee.positions') }) }}
      </ElButton>
      <span v-if="positionCandidatesError" role="alert">{{ t('workflowDesigner.assignee.candidatesUnavailable') }}</span>
      <WorkflowAssigneeHandlingEditor v-model="assigneeHandling" :users="ccCandidates" :roles="roleCandidates"
        :units="organizationUnitCandidates" :positions="positionCandidates" :vote="editingVote" />
      <div class="workflow-assignee-preview">
        <div class="workflow-assignee-preview__header">
          <span>{{ t('workflowDesigner.assignee.previewTitle') }}</span>
          <el-button
            data-testid="workflow-assignee-preview"
            :loading="assigneePreviewLoading"
            :disabled="dynamicAssignees || assigneeHandling !== undefined"
            @click="previewAssigneeScope"
          >{{ t('workflowDesigner.assignee.previewAction') }}</el-button>
        </div>
        <p v-if="assigneePreviewError" class="workflow-assignee-preview__error">{{ assigneePreviewError }}</p>
        <p v-if="dynamicAssignees">{{ t('workflowDesigner.assignee.dynamicHint') }}</p>
        <p v-else-if="assigneeHandling !== undefined">{{ t('workflowDesigner.handling.previewHint') }}</p>
        <ul v-else-if="assigneePreviewUsers.length > 0" class="workflow-assignee-preview__users">
          <li v-for="user in assigneePreviewUsers" :key="user.id">
            {{ user.displayName }} ({{ user.username }})
          </li>
        </ul>
      </div>
      <label v-if="editingClaim"><span>{{ t('workflowDesigner.claims.allowRelease') }}</span>
        <ElSwitch v-model="claimAllowRelease" data-testid="workflow-claim-release" />
      </label>
      <WorkflowVotePolicyEditor v-else-if="editingVote" v-model="votePolicy" :result-fields="gatewayFields" />
      <label v-else-if="editingTask"><span>{{ t('workflowDesigner.tasks.mode') }}</span>
        <el-select v-model="taskCompletionMode" data-testid="workflow-task-mode">
          <el-option v-for="mode in (['all', 'any', 'sequential'] as const)" :key="mode" :value="mode" :label="t(`workflowDesigner.tasks.${mode}`)" />
        </el-select>
      </label>
      <template v-else>
      <label>
        <span>{{ t('workflowDesigner.approval.mode') }}</span>
        <el-select v-model="approvalModeKey" data-testid="workflow-approval-mode">
          <el-option :label="t('workflowDesigner.approval.single')" value="single" />
          <el-option :label="t('workflowDesigner.approval.all')" value="all" />
          <el-option :label="t('workflowDesigner.approval.sequential')" value="sequential" />
          <el-option :label="t('workflowDesigner.approval.any')" value="any" />
          <el-option :label="t('workflowDesigner.approval.nOfM')" value="nOfM" />
          <el-option :label="t('workflowDesigner.approval.percent')" value="percent" />
        </el-select>
      </label>
      <p v-if="approvalModeKey === 'sequential'">{{ t('workflowDesigner.approval.sequentialHelp') }}</p>
      <label v-if="approvalModeKey !== 'single'">
        <span>{{ t('workflowDesigner.approval.approvers') }}</span>
        <el-select
          v-model="approvalApproverUserIds"
          multiple
          filterable
          :multiple-limit="20"
          :loading="ccCandidatesLoading"
          data-testid="workflow-approval-approvers"
        >
          <el-option v-for="candidate in ccCandidates" :key="candidate.id" :label="`${candidate.displayName} (${candidate.username})`" :value="candidate.id" />
        </el-select>
      </label>
      <label v-if="approvalModeKey === 'nOfM'">
        <span>{{ t('workflowDesigner.approval.required') }}</span>
        <el-input-number
          v-model="approvalRequiredApprovals"
          :min="2"
          :max="assigneeSourceKind === 'default' ? Math.max(2, approvalApproverUserIds.length - 1) : 19"
          data-testid="workflow-approval-required"
        />
      </label>
      <label v-if="approvalModeKey === 'percent'">
        <span>{{ t('workflowDesigner.approval.percentage') }}</span>
        <el-input-number v-model="approvalRequiredPercentage" :min="1" :max="100" :step="1"
          data-testid="workflow-approval-percentage" />
      </label>
      </template>
      <WorkflowFieldAccessEditor v-if="store.approverDrawer" v-model="fieldAccess" v-model:defaults="humanDefaults"
        :fields="gatewayFields" :disabled="disabled" />
      <WorkflowActivityListenerEditor v-model="activityListeners" :owner-access="humanEffective" :fields="gatewayFields" :route-start="activityNextConnector ?? reviewNode?.childNode" :end-key="connectorEndKey(reviewNode?.id)" :allow-sync="enabledNodeTypes.includes('integration.trigger')" :disabled="disabled" />
    <WorkflowNextConnector v-if="store.approverDrawer && enabledNodeTypes.includes('integration.trigger')"
      :end-key="connectorEndKey(reviewNode?.id)" :child="activityNextConnector ?? (store.approverConfig1 as { value?: WorkflowVue3Node }).value?.childNode"
      :fields="gatewayFields" :disabled="disabled" @change="activityNextConnector = $event" />
      <label><span>{{ t('workflowDesigner.result.label') }}</span><el-select v-model="resultCallbackField" data-testid="workflow-result-callback-field" :disabled="disabled" @change="resultOptions = { accepted: '', rejected: '' }">
        <el-option value="" :label="t('workflowDesigner.result.none')" />
        <el-option v-for="field in resultCallbackCandidates" :key="field.fieldKey" :value="field.fieldKey" :label="field.fieldKey" :disabled="!field.writable" />
      </el-select></label>
      <template v-if="selectedResultChoices">
        <label v-for="outcome in (['accepted', 'rejected'] as const)" :key="outcome">
          <span>{{ t(outcome === 'accepted' ? 'workflowDesigner.result.accepted' : 'workflowDesigner.result.rejected') }}</span>
          <el-select v-model="resultOptions[outcome]" clearable :disabled="disabled" :data-testid="'workflow-result-' + outcome">
            <el-option v-for="option in selectedResultChoices" :key="option" :label="option" :value="option"
              :disabled="option === resultOptions[outcome === 'accepted' ? 'rejected' : 'accepted']" />
          </el-select>
        </label>
      </template>
      <p>{{ t(supportsResultOptions ? 'workflowDesigner.result.choiceHelp' : 'workflowDesigner.result.help') }}</p>
      <p v-if="!resultCallbackCandidates.length">{{ t(supportsResultOptions ? 'workflowDesigner.result.noChoices' : 'workflowDesigner.result.noFields') }}</p>
      <label><span>{{ t('workflowDesigner.sla.enabled') }}</span><el-switch v-model="slaEnabled" data-testid="workflow-sla-enabled" /></label>
      <template v-if="store.approverDrawer && slaEnabled">
        <p>{{ t('workflowDesigner.sla.help') }}</p>
        <WorkflowDurationInput v-model="slaDueMinutes" :label="t('workflowDesigner.sla.due')" test-id="workflow-sla-due" :maximum="525600" :disabled="disabled" />
        <label><span>{{ t('workflowDesigner.sla.pauseMode') }}</span><el-select v-model="slaPauseMode" data-testid="workflow-sla-pause">
          <el-option value="elapsed" :label="t('workflowDesigner.sla.elapsed')" /><el-option value="freeze" :label="t('workflowDesigner.sla.freeze')" />
        </el-select></label>
        <label><span>{{ t('workflowDesigner.sla.action') }}</span><el-select v-model="slaAction" data-testid="workflow-sla-action">
          <el-option value="suspend" :label="t('workflowDesigner.sla.suspend')" /><el-option value="auto_reject" :label="t('workflowDesigner.sla.autoReject')" />
          <el-option v-if="!editingTask && !editingVote && !editingClaim" value="auto_pass" :label="t('workflowDesigner.sla.autoPass')" />
        </el-select></label>
      </template>
      <label><span>{{ t('workflowDesigner.timeout.enabled') }}</span><el-switch v-model="timeoutEnabled" :disabled="disabled" data-testid="workflow-timeout-enabled" /></label>
      <template v-if="store.approverDrawer && timeoutEnabled">
        <p v-if="editingClaim">{{ t('workflowDesigner.timeout.claimHelp') }}</p>
        <WorkflowDurationInput v-model="timeoutDueMinutes" :label="t(editingClaim ? 'workflowDesigner.timeout.claimDue' : 'workflowDesigner.timeout.due')" test-id="workflow-timeout-due" :maximum="525600" :disabled="disabled" />
        <label><span>{{ t('workflowDesigner.timeout.mode') }}</span>
          <el-select v-model="timeoutMode" :disabled="disabled" data-testid="workflow-timeout-mode">
            <el-option v-for="mode in (['once', 'repeat', 'escalation'] as const)" :key="mode" :value="mode" :label="t(`workflowDesigner.timeout.${mode}`)" />
          </el-select>
        </label>
        <template v-if="timeoutMode === 'repeat'">
          <label><span>{{ t('workflowDesigner.timeout.maxReminderCount') }}</span>
            <el-input-number v-model="timeoutMaxReminderCount" :min="2" :max="100" :disabled="disabled" data-testid="workflow-timeout-reminder-count" />
          </label>
          <WorkflowDurationInput v-model="timeoutReminderIntervalMinutes" :label="t('workflowDesigner.timeout.interval')" test-id="workflow-timeout-interval" :maximum="43200" :disabled="disabled" />
        </template>
        <template v-if="timeoutMode !== 'escalation'">
          <p v-if="!editingClaim">{{ t('workflowDesigner.timeout.first') }}</p>
          <WorkflowListenerRouteCheck timeout="reminder" :disabled="disabled" />
          <label><span>{{ t('workflowDesigner.timeout.escalationEnabled') }}</span><el-switch v-model="timeoutEscalationEnabled" :disabled="disabled" data-testid="workflow-timeout-escalation-enabled" /></label>
        </template>
        <template v-if="withEscalation">
          <WorkflowDurationInput v-model="timeoutEscalationMinutes" :label="t(editingClaim ? 'workflowDesigner.timeout.claimEscalation' : 'workflowDesigner.timeout.escalationAfter')" test-id="workflow-timeout-escalation" :maximum="525600" :disabled="disabled" />
          <p v-if="timeoutEscalationMinutes < timeoutDueMinutes" role="alert">{{ t('workflowDesigner.timeout.early') }}</p>
          <p v-else-if="timeoutMode !== 'escalation' && timeoutEscalationMinutes === timeoutDueMinutes" role="status">{{ t('workflowDesigner.timeout.simultaneous') }}</p>
          <label>
            <span>{{ t('workflowDesigner.timeout.escalationRecipient') }}</span>
            <el-select v-model="timeoutEscalationRecipientUserId" :disabled="disabled" filterable data-testid="workflow-timeout-escalation-recipient">
              <el-option v-for="candidate in ccCandidates" :key="candidate.id" :label="`${candidate.displayName} (${candidate.username})`" :value="candidate.id" />
            </el-select>
          </label>
          <p>{{ t('workflowDesigner.timeout.escalationHelp') }}</p>
          <WorkflowListenerRouteCheck timeout="escalation" :disabled="disabled" />
        </template>
      </template>
    </div>
    <div class="workflow-gateway-form">
      <label><span>{{ t('workflowDesigner.actions.allowed') }}</span>
        <el-select v-model="approvalAllowedActions" :disabled="disabled" multiple :aria-label="t('workflowDesigner.actions.allowed')">
          <el-option v-for="action in availableHumanActions" :key="action" :value="action" :label="t(`workflowDesigner.actions.${action}`)" />
        </el-select>
      </label>
      <details class="action-names" data-testid="workflow-action-names">
        <summary>{{ t('workflowDesigner.actions.names') }}</summary>
        <small>{{ t('workflowDesigner.actions.namesHelp') }}</small>
        <label v-for="key in availableHumanActions" :key="key">
          <span>{{ t(`workflowDesigner.actions.${key}`) }}</span>
          <ElInput v-model="actionLabels[key]" :data-testid="'workflow-action-name-' + key" :disabled="disabled"
            :placeholder="t(`workflowDesigner.actions.${key}`)" :maxlength="128" clearable />
        </label>
        <label v-if="editingVote">
          <span>{{ t('workflowTodos.voteChoice.abstain') }}</span>
          <ElInput v-model="actionLabels.abstain" data-testid="workflow-action-name-abstain" :disabled="disabled"
            :placeholder="t('workflowTodos.voteChoice.abstain')" :maxlength="128" clearable />
        </label>
      </details>
      <label v-if="approvalAllowedActions.includes('return') && (returnTargets.length || returnTargetNodeKey)">
        <span>{{ t('workflowDesigner.actions.returnTarget') }}</span>
        <el-select v-model="returnTargetNodeKey" data-testid="workflow-return-target" clearable filterable
          :aria-label="t('workflowDesigner.actions.returnTarget')" :placeholder="t('workflowDesigner.actions.returnAny')">
          <el-option v-for="node in returnTargets" :key="node.id" :value="node.id!" :label="node.nodeName ? node.nodeName + ' (' + node.id + ')' : node.id" />
        </el-select>
        <small>{{ t('workflowDesigner.actions.returnHelp') }}</small>
      </label>
      <el-switch v-model="approvalCommentRequired" :active-text="t('workflowDesigner.actions.commentRequired')" :aria-label="t('workflowDesigner.actions.commentRequired')" />
      <el-switch v-model="approvalSignRequired" :active-text="t('workflowDesigner.actions.signRequired')" :aria-label="t('workflowDesigner.actions.signRequired')" />
    </div>
    <template #footer>
      <el-button @click="closeApprovalConfiguration">{{ t('workflowDesigner.timeout.cancel') }}</el-button>
      <el-button type="primary" :disabled="disabled || !timeoutValid || slaEnabled && !(slaDueMinutes >= 1 && slaDueMinutes <= 525600)" data-testid="workflow-timeout-save" @click="saveApprovalConfiguration">{{ t('workflowDesigner.timeout.confirm') }}</el-button>
    </template>
  </el-drawer>
  <el-drawer
    :model-value="store.conditionDrawer"
    title="配置分支条件"
    size="min(520px, 94vw)"
    @close="closeGatewayCondition"
  >
    <p v-if="gatewayCondition?.isDefault === true">默认分支会在其他条件均不成立时执行，无需配置条件。</p>
    <div v-else class="workflow-gateway-form">
      <el-switch v-model="gatewayAdvanced" :active-text="t('workflowDesigner.conditions.advanced')" :aria-label="t('workflowDesigner.conditions.advanced')" />
      <WorkflowConditionEditor v-if="gatewayAdvanced" allow-initiator v-model="gatewayExpression" :fields="gatewayFields" />
      <template v-else>
      <label>
        <span>表单字段</span>
        <el-select v-model="gatewayFieldKey" data-testid="workflow-gateway-field" placeholder="请选择已发布表单字段">
          <el-option v-for="field in gatewayFields" :key="field.fieldKey" :label="field.fieldKey" :value="field.fieldKey" />
        </el-select>
      </label>
      <label>
        <span>比较方式</span>
        <el-select v-model="gatewayOperator" data-testid="workflow-gateway-operator">
          <el-option v-for="item in gatewayOperators" :key="item.value" :label="item.label" :value="item.value" />
        </el-select>
      </label>
      <label v-if="!['isEmpty', 'isNotEmpty'].includes(gatewayOperator)">
        <span>比较值</span>
        <el-select v-if="selectedGatewayField?.fieldTypeKey === 'switch'" v-model="gatewayValue" data-testid="workflow-gateway-value">
          <el-option label="是" :value="true" />
          <el-option label="否" :value="false" />
        </el-select>
        <el-input
          v-else
          :model-value="typeof gatewayValue === 'boolean' ? String(gatewayValue) : gatewayValue"
          data-testid="workflow-gateway-value"
          @update:model-value="gatewayValue = $event"
        />
      </label>
      </template>
    </div>
    <WorkflowGatewayConnector v-if="store.conditionDrawer && gatewayContainer?.conditionNodes && gatewayCondition && !gatewayCondition.isDefault &&
      (gatewayContainer.type === 10 || gatewayContainer.type === 13) && enabledNodeTypes.includes('integration.trigger')"
      :root="nodeConfig" :gateway="gatewayContainer" :fields="gatewayFields" :disabled="disabled" @apply="applyRemoteDecision" />
    <template #footer>
      <el-button @click="closeGatewayCondition">取消</el-button>
      <el-button type="primary" data-testid="workflow-gateway-save" @click="saveGatewayCondition">确定</el-button>
    </template>
  </el-drawer>
</template>

<style scoped>
.workflow-vue3-adapter { position: relative; inset: auto; min-height: 620px; overflow: auto; background: var(--el-fill-color-light); }
.workflow-vue3-adapter__canvas { min-width: 960px; min-height: 620px; padding: 48px 24px 96px; transform-origin: 50% 0; }
.workflow-vue3-adapter__canvas.is-disabled { pointer-events: none; opacity: 0.72; }
.workflow-gateway-form { display: grid; gap: 18px; }
.workflow-gateway-form label { display: grid; gap: 8px; }
.workflow-timeout-form { display: grid; gap: 18px; }
.workflow-timeout-form label { display: grid; gap: 8px; }
.workflow-group-editor { display: grid; gap: 12px; padding-bottom: 18px; border-bottom: 1px solid var(--el-border-color-light); }
.workflow-assignee-sources { display: flex; flex-wrap: wrap; gap: 8px; }
.workflow-assignee-sources :deep(.el-button + .el-button) { margin-left: 0; }
.workflow-assignee-preview { display: grid; gap: 0.75rem; padding: 0.75rem; border: 1px solid var(--el-border-color-lighter); border-radius: 8px; }
.workflow-assignee-preview__header { display: flex; align-items: center; justify-content: space-between; gap: 0.75rem; }
.workflow-assignee-preview__error { margin: 0; color: var(--el-color-danger); }
.workflow-assignee-preview__users { margin: 0; padding-left: 1.1rem; }
</style>
