import { workflowListDefinitions, workflowListDefinitionVersions, workflowGetDefinitionVersion, workflowGetFormVersion,
  isGuid, isWorkflowFormSchema, type WorkflowDefinitionVersionResponse, type WorkflowFormField } from '@fullnet/client-contracts';
import { http } from './http';

export const listSubprocessDefinitions = async (signal?: AbortSignal) =>
  (await workflowListDefinitions(http, {}, signal)).filter(item => item.statusKey === 'active' && item.latestPublishedVersionId);
export const listSubprocessVersions = async (definitionId: string, signal?: AbortSignal) =>
  workflowListDefinitionVersions(http, { definitionId }, signal);
interface SubprocessAsset {
  definitionId: string;
  versionId: string;
  fields: WorkflowFormField[];
  referenceIssue?: 'cycle' | 'limit' | 'rootOnly';
  requiresManualStart?: boolean;
}

const invalidAsset = () => new Error('client.invalid_workflow_subprocess_asset');
const maximumVersions = 128;
// 发布预算把正在编辑的父流程计为第一层。
const maximumChildDepth = 8 - 1;

function selectsAtStart(policy: unknown): boolean {
  return !!policy && typeof policy === 'object' && 'sources' in policy && Array.isArray(policy.sources)
    && policy.sources.some(source => source?.resolverKindKey === 'starter_selected_users');
}

/** 对照发布绑定规则，只检查当前定义直接拥有的选人策略，嵌套调用由各自的发起方式处理。 */
function inspectVersion(version: WorkflowDefinitionVersionResponse) {
  const draft: unknown = JSON.parse(version.canonicalJson);
  if (!draft || typeof draft !== 'object' || !('nodes' in draft) || !Array.isArray(draft.nodes)
      || draft.nodes.length > maximumVersions) throw invalidAsset();
  const references = new Set<string>();
  let requiresManualStart = false;
  for (const node of draft.nodes) {
    if (!node || typeof node.nodeTypeKey !== 'string') throw invalidAsset();
    if (node.nodeTypeKey === 'business.command' || node.nodeTypeKey === 'process.collaboration') return 'rootOnly';
    if (node.nodeTypeKey === 'human.group_approval') {
      const groups: unknown = node.config?.groups;
      requiresManualStart ||= Array.isArray(groups) && groups.some(group => selectsAtStart(group?.assigneePolicy));
    } else if (node.nodeTypeKey === 'notify.cc') requiresManualStart ||= selectsAtStart(node.config?.recipientPolicy);
    else if (node.nodeTypeKey.startsWith('human.')) requiresManualStart ||= selectsAtStart(node.config?.assigneePolicy);
    if (node.nodeTypeKey !== 'process.subprocess') continue;
    const id: unknown = node.config?.subprocessPolicy?.definitionVersionId;
    if (!isGuid(id)) throw invalidAsset();
    references.add(id.toLowerCase());
  }
  return { references, requiresManualStart };
}

/** 仅遍历所选固定版本的引用。路径用于识别环，共享子树按高度复用，避免较深路径绕过层数限制。 */
async function checkReferences(root: WorkflowDefinitionVersionResponse, parentId: string | undefined,
  signal?: AbortSignal): Promise<Pick<SubprocessAsset, 'referenceIssue' | 'requiresManualStart'>> {
  const path = new Set<string>();
  const heights = new Map<string, number>();
  let requiresManualStart = false;
  async function visit(id: string, depth: number): Promise<number | NonNullable<SubprocessAsset['referenceIssue']>> {
    signal?.throwIfAborted();
    if (path.has(id)) return 'cycle';
    const known = heights.get(id);
    if (known !== undefined) return depth + known - 1 > maximumChildDepth ? 'limit' : known;
    if (depth > maximumChildDepth || heights.size + path.size >= maximumVersions) return 'limit';
    const version = depth === 1 ? root : await workflowGetDefinitionVersion(http, { versionId: id }, signal);
    if (version.id.toLowerCase() !== id) throw invalidAsset();
    if (version.definitionId.toLowerCase() === parentId) return 'cycle';
    path.add(id);
    let height = 1;
    const info = inspectVersion(version);
    if (info === 'rootOnly') return info;
    if (depth === 1) requiresManualStart = info.requiresManualStart;
    if (info.references.size >= maximumVersions) return 'limit';
    for (const reference of info.references) {
      const child = await visit(reference, depth + 1);
      if (typeof child !== 'number') return child;
      height = Math.max(height, child + 1);
    }
    path.delete(id);
    heights.set(id, height);
    return height;
  }
  const result = await visit(root.id.toLowerCase(), 1);
  if (typeof result !== 'number') return { referenceIssue: result };
  return requiresManualStart ? { requiresManualStart } : {};
}

/** 读取真实固定发布资产；客户端过滤仅改善选择，最终准入仍由服务端发布绑定裁定。 */
export async function getSubprocessAsset(versionId: string, signal?: AbortSignal, parentDefinitionId?: string): Promise<SubprocessAsset> {
  const version = await workflowGetDefinitionVersion(http, { versionId }, signal);
  if (version.id.toLowerCase() !== versionId.toLowerCase()) throw invalidAsset();
  const checks = await checkReferences(version, parentDefinitionId?.toLowerCase(), signal);
  signal?.throwIfAborted();
  const asset = { definitionId: version.definitionId, versionId: version.id, ...checks };
  if (checks.referenceIssue) return { ...asset, fields: [] };
  const form = await workflowGetFormVersion(http, { versionId: version.formVersionId }, signal);
  const schema: unknown = JSON.parse(form.formSchemaJson);
  if (form.id.toLowerCase() !== version.formVersionId.toLowerCase() || !isWorkflowFormSchema(schema)) throw invalidAsset();
  return { ...asset, fields: schema.sections.flatMap(section => section.fields) };
}
