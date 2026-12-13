import {
  isGuid, readNotificationBindingTargetInput,
  type NotificationBindingResponse, type NotificationBindingTargetInput
} from '@fullnet/client-contracts';

export interface BindingDraft {
  producerKey: string;
  sceneKey: string;
  channelKey: string;
  dispatchModeKey: string;
  targets: NotificationBindingTargetInput[];
}

export function stableKey(value: unknown): value is string {
  return typeof value === 'string' && /^[^\s/\\]{1,128}$/.test(value.trim());
}

export function validCondition(item: NotificationBindingTargetInput): boolean {
  const condition = item.condition;
  return !!condition && /^[A-Za-z][A-Za-z0-9_]{0,31}$/.test(condition.parameterName.trim())
    && ['equals', 'not_equals', 'exists'].includes(condition.operatorKey)
    && (condition.operatorKey === 'exists' || !!condition.expectedValue?.trim())
    && (condition.expectedValue?.trim().length ?? 0) <= 256;
}

export function validTargets(targets: NotificationBindingTargetInput[]): boolean {
  return targets.length > 0 && targets.length <= 16
    && targets.every(target => stableKey(target.profileKey) && Number.isSafeInteger(target.order)
      && target.order > 0 && target.order <= 2147483647)
    && new Set(targets.map(target => target.profileKey.trim())).size === targets.length;
}

/** 只使用显式字段。离开条件匹配时不发送隐藏条件，存在判断不发送比较值。 */
export function bindingBody(draft: BindingDraft) {
  return {
    dispatchModeKey: draft.dispatchModeKey,
    producerKey: draft.producerKey.trim(),
    sceneKey: draft.sceneKey.trim(),
    channelKey: draft.channelKey.trim(),
    targets: draft.targets.map(({ profileKey, order, condition }) => ({
      profileKey: profileKey.trim(), order,
      condition: draft.dispatchModeKey === 'match' && condition ? {
        parameterName: condition.parameterName.trim(), operatorKey: condition.operatorKey,
        expectedValue: condition.operatorKey === 'exists' ? null : condition.expectedValue?.trim()
      } : undefined
    }))
  };
}

/** 列表契约只校验外层字符串。解析失败时禁止把空白表单当作已读取的可发布草稿。 */
export function readBindingDraft(item: NotificationBindingResponse): BindingDraft | undefined {
  try {
    const data = JSON.parse(item.draftJson);
    if (!stableKey(data?.producerKey) || !stableKey(data.sceneKey) || !stableKey(data.channelKey)
      || !Array.isArray(data.targets) || !['single', 'match', 'fan_out', 'failover'].includes(item.draftDispatchModeKey)) {
      return undefined;
    }
    const targets = data.targets.map(readNotificationBindingTargetInput);
    if (!validTargets(targets)) return undefined;
    return { producerKey: data.producerKey, sceneKey: data.sceneKey, channelKey: data.channelKey,
      dispatchModeKey: item.draftDispatchModeKey, targets };
  } catch {
    return undefined;
  }
}

export function validBinding(item: NotificationBindingResponse): boolean {
  return isGuid(item.id) && stableKey(item.bindingKey) && Number.isSafeInteger(item.version) && item.version > 0
    && Number.isSafeInteger(item.draftRevision) && item.draftRevision > 0;
}

/** 发布返回已解析的不可变配置版本，按顺序对照当前草稿，不接受其他路由的成功响应。 */
export function matchesPublication(saved: NotificationBindingResponse, body: BindingDraft): boolean {
  if (!isGuid(saved.latestPublishedVersionId) || !saved.latestPublishedVersionNumber || saved.latestPublishedVersionNumber < 1
    || saved.latestProducerKey !== body.producerKey || saved.latestSceneKey !== body.sceneKey
    || saved.latestChannelKey !== body.channelKey || saved.latestDispatchModeKey !== body.dispatchModeKey) return false;
  try {
    const targets = JSON.parse(saved.latestBindingTargetsJson ?? 'null');
    if (!Array.isArray(targets) || !targets.every(target => isGuid(target?.profileVersionId))) return false;
    return JSON.stringify(bindingBody({ ...body, targets: targets.map(readNotificationBindingTargetInput) }))
      === JSON.stringify(body);
  } catch {
    return false;
  }
}
