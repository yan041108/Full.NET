type InitiatorScope = { sources: Record<string, unknown>[] };
type ScopeReader = (value: unknown) => InitiatorScope;
export interface WorkflowLevelRule {
  readonly levelIds: readonly string[];
  readonly boundaryId: string;
  readonly upperId?: string;
  readonly includeLower?: boolean;
  readonly includeUpper?: boolean;
}

export interface WorkflowTitleRule {
  readonly titles: readonly string[];
  readonly boundary: string;
  readonly upper?: string;
  readonly includeLower?: boolean;
  readonly includeUpper?: boolean;
}

export interface WorkflowConditionConfig {
  readonly initiatorTitle?: WorkflowTitleRule;
  readonly initiatorLevel?: WorkflowLevelRule;
  readonly initiatorScope?: InitiatorScope;
  readonly fieldKey?: string;
  readonly operator: string;
  readonly value?: unknown;
  readonly conditions?: readonly WorkflowConditionConfig[];
}

const operators = new Set(['equals', 'notEquals', 'greaterThan', 'greaterThanOrEqual', 'lessThan',
  'lessThanOrEqual', 'isEmpty', 'isNotEmpty', 'in', 'notIn', 'containsAny', 'containsAll']);
const keyPattern = /^[A-Za-z][A-Za-z0-9_.-]{0,127}$/u;
const invalid = (): never => { throw new Error('client.invalid_workflow_gateway'); };

/** 只在设计者明确排列的职称序列内比较。既不依赖语言排序，也不接受未声明的边界。 */
export function readTitleRule(operator: string, value: unknown): WorkflowTitleRule {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return invalid();
  const item = value as Record<string, unknown>;
  if (!Array.isArray(item.titles) || !item.titles.length || item.titles.length > 32) return invalid();
  const titles = item.titles.map((name: unknown) => typeof name === 'string' && name.length > 0 && name.length <= 32 &&
    name.trim() === name && !/\p{Cc}/u.test(name) ? name : invalid());
  if (new Set(titles).size !== titles.length || typeof item.boundary !== 'string') return invalid();
  const boundary = item.boundary;
  const index = titles.indexOf(boundary);
  if (index < 0) return invalid();
  if (operator === 'between') {
    if (Object.keys(item).length !== 5 || typeof item.upper !== 'string' ||
        typeof item.includeLower !== 'boolean' || typeof item.includeUpper !== 'boolean' ||
        index + (item.includeLower ? 0 : 1) > titles.indexOf(item.upper) - (item.includeUpper ? 0 : 1)) return invalid();
    return { titles, boundary, upper: item.upper, includeLower: item.includeLower, includeUpper: item.includeUpper };
  }
  if (Object.keys(item).length !== 2 || !['equals', 'greaterThan', 'greaterThanOrEqual', 'lessThan', 'lessThanOrEqual'].includes(operator)
      || operator === 'greaterThan' && index === titles.length - 1 || operator === 'lessThan' && index === 0) return invalid();
  return { titles, boundary };
}

/** 判断依据仅为显式排序的职级标识。区间在离散序列中必须至少包含一个职级。 */
export function readLevelRule(operator: string, value: unknown): WorkflowLevelRule {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return invalid();
  const item = value as Record<string, unknown>;
  const guid = (id: unknown): string => typeof id === 'string' && /^(?!00000000-0000-0000-0000-000000000000$)[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/iu.test(id) ? id.toLowerCase() : invalid();
  if (!Array.isArray(item.levelIds) || item.levelIds.length < 1 || item.levelIds.length > 32) return invalid();
  const levelIds = item.levelIds.map(guid);
  const boundaryId = guid(item.boundaryId);
  const index = levelIds.indexOf(boundaryId);
  if (new Set(levelIds).size !== levelIds.length || index < 0) return invalid();
  if (operator === 'between') {
    if (Object.keys(item).length !== 5 || typeof item.includeLower !== 'boolean' || typeof item.includeUpper !== 'boolean') return invalid();
    const upperId = guid(item.upperId);
    if (index + (item.includeLower ? 0 : 1) > levelIds.indexOf(upperId) - (item.includeUpper ? 0 : 1)) return invalid();
    return { levelIds, boundaryId, upperId, includeLower: item.includeLower, includeUpper: item.includeUpper };
  }
  if (Object.keys(item).length !== 2 || !['equals', 'greaterThan', 'greaterThanOrEqual', 'lessThan', 'lessThanOrEqual'].includes(operator)
      || operator === 'greaterThan' && index === levelIds.length - 1 || operator === 'lessThan' && index === 0) return invalid();
  return { levelIds, boundaryId };
}

/** 与服务端共享同一有界形状；字段类型和实际候选值仍由发布版本绑定校验。 */
export function readWorkflowCondition(value: unknown, initialDepth = 0, readScope?: ScopeReader): WorkflowConditionConfig {
  let remaining = 64;
  function read(candidate: unknown, depth: number): WorkflowConditionConfig {
    if (depth >= 8 || --remaining < 0 || typeof candidate !== 'object' || candidate === null || Array.isArray(candidate)) return invalid();
    const item = candidate as Record<string, unknown>;
    if (item.operator === 'and' || item.operator === 'or') {
      if (Object.keys(item).some(key => !['operator', 'conditions'].includes(key)) || !Array.isArray(item.conditions)
        || item.conditions.length < 2 || item.conditions.length > 16) return invalid();
      return { operator: item.operator, conditions: item.conditions.map(child => read(child, depth + 1)) };
    }
    if ('initiatorTitle' in item) {
      if (!readScope || Object.keys(item).length !== 2 || typeof item.operator !== 'string') return invalid();
      return { operator: item.operator, initiatorTitle: readTitleRule(item.operator, item.initiatorTitle) };
    }
    if ('initiatorLevel' in item) {
      if (!readScope || Object.keys(item).length !== 2 || typeof item.operator !== 'string') return invalid();
      return { operator: item.operator, initiatorLevel: readLevelRule(item.operator, item.initiatorLevel) };
    }
    if ('initiatorScope' in item) {
      if (!readScope || Object.keys(item).length !== 2 || (item.operator !== 'in' && item.operator !== 'notIn')) return invalid();
      return { operator: item.operator, initiatorScope: readScope(item.initiatorScope) };
    }
    if (typeof item.fieldKey !== 'string' || !keyPattern.test(item.fieldKey)
      || typeof item.operator !== 'string' || !operators.has(item.operator)) return invalid();
    const empty = ['isEmpty', 'isNotEmpty'].includes(item.operator);
    if (Object.keys(item).some(key => !['fieldKey', 'operator', ...(empty ? [] : ['value'])].includes(key))
      || (empty ? 'value' in item : item.value === undefined)) return invalid();
    if (['in', 'notIn', 'containsAny', 'containsAll'].includes(item.operator)) {
      if (!Array.isArray(item.value) || item.value.length < 1 || item.value.length > 32
        || item.value.some(entry => !['string', 'number', 'boolean'].includes(typeof entry) || typeof entry === 'number' && !Number.isFinite(entry))
        || new Set(item.value.map(entry => JSON.stringify(entry))).size !== item.value.length) return invalid();
    }
    return { fieldKey: item.fieldKey, operator: item.operator,
      ...(empty ? {} : { value: JSON.parse(JSON.stringify(item.value)) as unknown }) };
  }
  return read(value, initialDepth);
}

/** 编号只引用当前层已有的子条件。每项恰好出现一次，防止套用表达式时丢失或复制规则。 */
export function groupWorkflowConditions(expression: string, items: readonly WorkflowConditionConfig[], depth = 0, readScope?: ScopeReader): WorkflowConditionConfig {
  if (expression.length > 256 || items.length < 2 || items.length > 16 || depth < 0 || depth >= 7) return invalid();
  const tokens = expression.toLowerCase().match(/[a-z]+|[0-9]+|\S/gu) ?? [];
  let cursor = 0;
  const seen = new Set<number>();
  function atom(level: number): WorkflowConditionConfig {
    if (level >= 8) return invalid();
    const token = tokens[cursor++];
    if (token === '(') {
      const nested = combine('or', level + 1);
      if (tokens[cursor++] !== ')') return invalid();
      return nested;
    }
    if (!token || !/^[1-9]\d?$/u.test(token)) return invalid();
    const index = Number(token) - 1;
    if (!items[index] || seen.has(index)) return invalid();
    seen.add(index);
    return items[index];
  }
  function combine(operator: 'and' | 'or', level: number): WorkflowConditionConfig {
    const next = () => operator === 'or' ? combine('and', level) : atom(level);
    const conditions = [next()];
    while (tokens[cursor] === operator) { cursor++; conditions.push(next()); }
    return conditions.length === 1 ? conditions[0]! : { operator, conditions };
  }
  const grouped = combine('or', 0);
  if (cursor !== tokens.length || seen.size !== items.length) return invalid();
  return readWorkflowCondition(grouped, depth, readScope);
}

/** 区间仍使用两条标准比较，展开后可继续组合其他条件。 */
export function workflowRange(value: WorkflowConditionConfig) {
  const [lower, upper] = value.conditions ?? [];
  if (value.operator !== 'and' || value.conditions?.length !== 2 || !lower?.fieldKey || lower.fieldKey !== upper?.fieldKey ||
    !['greaterThan', 'greaterThanOrEqual'].includes(lower.operator) || !['lessThan', 'lessThanOrEqual'].includes(upper.operator)) return undefined;
  return { fieldKey: lower.fieldKey, lower, upper };
}

/** 树形设计器保留旧叶子卡片，并为组合树保存完整表达式。 */
export function projectWorkflowCondition(condition: WorkflowConditionConfig): Record<string, unknown> {
  return !condition.initiatorTitle && !condition.initiatorLevel && !condition.initiatorScope && condition.conditions === undefined && !Array.isArray(condition.value) ? { ...condition } : { condition };
}
