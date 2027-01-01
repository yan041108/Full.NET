import type { WorkflowDefinitionDraft, WorkflowDefinitionResponse, WorkflowDefinitionVersionResponse, WorkflowFormField, WorkflowNodeTypeCatalogResponse } from '@fullnet/client-contracts';
import { workflowFormIdValid as validId, workflowFormRevisionValid as revision, workflowFormValueKey as valueKey, workflowFormKeyValid } from './workflow-form-guards';
import { readWorkflowBusinessCommand } from '../workflow/workflow-business-command';
import { readWorkflowConnector } from '../workflow/workflow-connector';
import { readWorkflowActivityListeners } from '../workflow/workflow-activity-listeners';
import { readFieldDefaults } from '../workflow/workflow-field-defaults';
import { readWorkflowSubprocess } from '../workflow/workflow-subprocess';

export const workflowDefinitionTrim = (value: string): string => value.replace(/^\p{White_Space}+|\p{White_Space}+$/gu, '');
export const normalizeWorkflowTitleTemplate = (value?: string | null): string | null => value == null ? null : workflowDefinitionTrim(value) || null;
const record = (value: unknown): value is Record<string, unknown> => !!value && typeof value === 'object' && !Array.isArray(value);
export function validWorkflowDefinitionDraft(value: unknown): value is WorkflowDefinitionDraft { if (!record(value) || value.schemaVersion !== 1 || !Array.isArray(value.nodes)) return false; const keys = new Set<string>(); return value.nodes.every(item => { if (!record(item) || typeof item.nodeKey !== 'string' || !item.nodeKey || keys.has(item.nodeKey) || typeof item.nodeTypeKey !== 'string' || !item.nodeTypeKey || !revision(item.nodeSchemaVersion) || !record(item.config)) return false; keys.add(item.nodeKey); return true; }); }
export function workflowDefinitionDraftKey(value: WorkflowDefinitionDraft): string {
  // 服务端将省略的流程类型补为 approval，回执和请求应按同一缺省值比较。
  return valueKey({ ...value, workflowKindKey: value.workflowKindKey === undefined ? 'approval' : value.workflowKindKey,
    nodes: [...value.nodes].sort((a, b) => a.nodeKey < b.nodeKey ? -1 : a.nodeKey > b.nodeKey ? 1 : 0) });
}
export function validWorkflowDefinition(value: unknown): value is WorkflowDefinitionResponse { if (!record(value)) return false; return validId(value.id) && workflowFormKeyValid(value.definitionKey) && validWorkflowDefinitionDraft(value.draft) && revision(value.draftRevision) && revision(value.version) && typeof value.statusKey === 'string' && ['active', 'disabled', 'archived'].includes(value.statusKey) && (value.latestPublishedVersionId === null || validId(value.latestPublishedVersionId)) && (value.businessTitleTemplate === null || typeof value.businessTitleTemplate === 'string') && typeof value.createdAtUtc === 'string' && (value.updatedAtUtc === null || typeof value.updatedAtUtc === 'string'); }
export function validWorkflowDefinitionVersion(value: unknown, id?: string): value is WorkflowDefinitionVersionResponse {
  if (!record(value) || !validId(value.id) || !validId(value.definitionId) || id && value.definitionId.toLowerCase() !== id.toLowerCase() || !validId(value.formVersionId) || !revision(value.versionNumber) || value.versionNumber > 2147483647 || value.schemaVersion !== 1 || !validId(value.publishedById) || typeof value.publishedAtUtc !== 'string' || typeof value.canonicalJson !== 'string' || typeof value.contentHash !== 'string' || !/^[a-f0-9]{64}$/iu.test(value.contentHash) || value.businessTitleTemplate !== null && typeof value.businessTitleTemplate !== 'string') return false;
  try { return validWorkflowDefinitionDraft(JSON.parse(value.canonicalJson)); } catch { return false; }
}
export function validWorkflowNodeCatalog(value: unknown): value is WorkflowNodeTypeCatalogResponse { if (!record(value) || !revision(value.catalogVersion) || value.definitionSchemaVersion !== 1 || !Array.isArray(value.nodeTypes)) return false; const keys = new Set<string>(); return value.nodeTypes.every(node => { if (!record(node) || typeof node.nodeTypeKey !== 'string' || !node.nodeTypeKey || keys.has(node.nodeTypeKey) || !revision(node.nodeSchemaVersion) || !['designable', 'publishable', 'executable', 'supportsFieldPolicies'].every(key => typeof node[key] === 'boolean')) return false; keys.add(node.nodeTypeKey); return true; }); }
/** 将草稿的默认权限和同步监听转换为可逐项比对的发布结构，保留原始草稿用于继续编辑。 */
function publicationNodes(draft: WorkflowDefinitionDraft, published: ReadonlyMap<string, WorkflowDefinitionDraft['nodes'][number]>) {
  const start = draft.nodes.find(node => node.nodeTypeKey === 'start')?.config;
  const human = readFieldDefaults(record(start) ? start.humanFieldDefaults : undefined, false);
  const cc = readFieldDefaults(record(start) ? start.ccFieldDefaults : undefined, true);
  const used = new Set(draft.nodes.map(node => node.nodeKey));
  const expanded: WorkflowDefinitionDraft['nodes'][number][] = [];
  for (const node of draft.nodes) {
    const config = { ...node.config as Record<string, unknown> };
    expanded.push({ ...node, config });
    if (node.nodeTypeKey === 'start') {
      delete config.humanFieldDefaults;
      delete config.ccFieldDefaults;
      continue;
    }
    const copy = node.nodeTypeKey === 'notify.cc';
    if (!copy && !['human.approval', 'human.group_approval', 'human.task', 'human.vote', 'human.claim'].includes(node.nodeTypeKey)) continue;
    const defaults = copy ? cc : human;
    if (Object.keys(defaults).length) {
      if (config.fieldPolicies !== undefined && !record(config.fieldPolicies)) throw Error('client.invalid_workflow_definition_draft');
      config.fieldPolicies = { ...defaults, ...(record(config.fieldPolicies) ? config.fieldPolicies : {}) };
    }
    if (!Array.isArray(config.listeners) || !config.listeners.some(row => record(row) && row.actionKey === 'connector.sync')) continue;
    const listeners = readWorkflowActivityListeners(config.listeners, copy, config.fieldPolicies);
    const other = listeners.filter(row => row.actionKey !== 'connector.sync');
    const calls = listeners.filter(row => row.actionKey === 'connector.sync' && row.enabled !== false);
    if (other.length) config.listeners = other;
    else delete config.listeners;
    const original = config.nextNodeKeys;
    if (!Array.isArray(original) || original.length !== 1) throw Error('client.invalid_workflow_definition_draft');
    // 只接纳服务端生成的独占连接器标识。顺序、原后继、映射、名称及授权仍以草稿为准。
    let previous = node.nodeKey;
    let previousConfig = config;
    for (const call of calls) {
      const parent = published.get(previous)?.config;
      const successors = record(parent) ? parent.nextNodeKeys : undefined;
      const id = Array.isArray(successors) && successors.length === 1 ? successors[0] : undefined;
      if (typeof id !== 'string' || !/^sync\.[0-9a-f]{64}$/u.test(id) || used.has(id)) throw Error('client.invalid_workflow_definition_publication');
      used.add(id);
      previousConfig.nextNodeKeys = [id];
      previousConfig = { ...call.connector, nodeName: call.listenerKey, nextNodeKeys: original };
      expanded.push({ nodeKey: id, nodeTypeKey: 'integration.trigger', nodeSchemaVersion: 1, config: previousConfig });
      previous = id;
    }
  }
  return expanded;
}

/** 发布编译按节点类型补齐字段权限，并只为已解析的动作、连接器和子流程附加绑定。 */
export function workflowPublicationMatches(
  version: WorkflowDefinitionVersionResponse, draft: WorkflowDefinitionDraft,
  catalog: WorkflowNodeTypeCatalogResponse, fields: readonly WorkflowFormField[]
): boolean {
  try {
    const actual: unknown = JSON.parse(version.canonicalJson);
    if (!validWorkflowDefinitionDraft(actual)) return false;
    const published = new Map(actual.nodes.map(node => [node.nodeKey, node]));
    const expected = publicationNodes(draft, published).map(node => {
      const config = { ...node.config as Record<string, unknown> };
      const type = node.nodeTypeKey;
      if (catalog.nodeTypes.find(item => item.nodeTypeKey === type)?.supportsFieldPolicies) {
        const hidden = ['notify.cc', 'data.modify', 'data.clear', 'integration.trigger', 'integration.async_trigger'].includes(type);
        const defaults = fields.map(field => [field.fieldKey, hidden ? 'hidden' : field.required ? 'required' : 'editable']);
        config.fieldPolicies = { ...Object.fromEntries(defaults), ...(record(config.fieldPolicies) ? config.fieldPolicies : {}) };
      }
      // 只接纳由服务端产生且通过对应策略校验的绑定。已有绑定和原始配置仍须逐项一致。
      const result = published.get(node.nodeKey)?.config;
      if (type === 'business.command') {
        const binding = readWorkflowBusinessCommand(result).boundBusinessActionHash;
        if (!binding) throw Error('client.invalid_workflow_definition_publication');
        config.boundBusinessActionHash ??= binding;
      } else if (type === 'integration.trigger' || type === 'integration.async_trigger') {
        const binding = readWorkflowConnector(result).boundConnectorHash;
        if (!binding) throw Error('client.invalid_workflow_definition_publication');
        config.boundConnectorHash ??= binding;
      } else if (type === 'process.subprocess') {
        const binding = readWorkflowSubprocess(result).boundSubprocess;
        if (!binding) throw Error('client.invalid_workflow_definition_publication');
        config.boundSubprocess ??= binding;
      }
      return { ...node, config };
    });
    return workflowDefinitionDraftKey(actual) === workflowDefinitionDraftKey({ ...draft, nodes: expected });
  } catch {
    return false;
  }
}
