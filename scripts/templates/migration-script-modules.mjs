/**
 * 迁移脚本与模块归属推断（F01 preset 闭包）。Shared 默认对所有预设执行，跨模块脚本还须满足声明的前置模块。
 */
import { officialModules } from './module-presets.mjs';

/** 官方模块名，长名优先匹配脚本 stem。 */
export const OFFICIAL_MODULE_NAMES = [...officialModules]
  .sort((left, right) => right.length - left.length);

/** 不绑定单一业务模块、所有预设都必须执行的脚本 stem。 */
const SHARED_STEMS = new Set([
  'Foundation',
  'AuthorizationContext',
  'LocalizationPreferences',
  'SuperAdministrator',
  'SuperAdministratorAuditActor',
  'SeedExecutionAudit',
  'UuidBinaryExpand',
  'UuidBinaryContract',
  'NamingExpand',
  'NamingContract',
  'OutboxDeadLetter',
  'MessagingOutboxInboxExpand',
  'MessagingDomainAudit',
  'MessagingLogCorrelation',
  'MessagingStreamOwnership',
  'MessagingStreamOwnershipConvergence',
  'MessagingDomainAuditRequestedOutcome',
  'PublishedModuleUuidStorage',
  'ExternalSideEffectUnknownState',
  'TaskExecutionLease',
  'HostScopedManagementNavigationPermissions',
  'HostNavigationMenuPermissionScope',
  'AuthenticationAuditContext',
  'SuperAdministratorGrantRevokePermissions',
  'OwnTaskCursorIndexes',
  'MediaBindingClaimGeneration',
]);

/** 两种本人任务索引共用一份脚本；两张权威表都存在时才能执行，不由任一模块单独带入。 */
const SHARED_MODULE_REQUIREMENTS = new Map([
  ['OwnTaskCursorIndexes', ['ImportExport', 'Reporting']],
]);

const STEM_MODULE_OVERRIDES = new Map([
  ['SubscriptionRenewalSource', 'Tenancy'],
  ['SubscriptionPeriodSlots', 'Tenancy'],
  ['TenantOwnerTransferReceipt', 'Identity'],
  ['HostRoleDataScope', 'Identity'],
  ['IdentityHostUserProfileAuthority', 'Identity'],
  ['CodeGenerationTemplate', 'Platform'],
  ['CodeGenerationRun', 'Platform'],
  ['CodeGenerationApply', 'Platform'],
  ['CodeGenerationRollback', 'Platform'],
  ['CodeGenerationTemplateActionPermissions', 'Platform'],
  ['DocumentHostFoundation', 'Platform'],
  ['DocumentAdminNetParity', 'Platform'],
  ['DocumentHostDownloadPermission', 'Platform'],
  ['DocumentItemActionPermissions', 'Platform'],
  ['DocumentCategoryActionPermissions', 'Platform'],
  ['DocumentTagActionPermissions', 'Platform'],
  ['DocumentHostRollbackVersionPermission', 'Platform'],
  ['DocumentVersionDeletionAudit', 'Platform'],
  ['DocumentHostDeleteVersionPermission', 'Platform'],
  ['DocumentAccessLog', 'Platform'],
  ['DocumentHostAccessLogPermission', 'Platform'],
  ['DocumentPreviewTask', 'Platform'],
  ['DocumentPreviewTaskCancellation', 'Platform'],
  ['DocumentPreviewTaskLease', 'Platform'],
  ['DocumentHostPreviewTaskPermission', 'Platform'],
  ['DocumentTagHotRecommended', 'Platform'],
  ['DocumentVersionRetentionSetting', 'Platform'],
  ['DocumentItemWriteGuard', 'Platform'],
  ['DocumentTaxonomyWriteGuard', 'Platform'],
  ['DataApprovalRequest', 'Workflow'],
  ['DataApprovalScenario', 'Workflow'],
  ['DataApprovalRequestRecovery', 'Workflow'],
  ['DataApprovalRequestApplication', 'Workflow'],
  ['SerialNumberRuleDisableApprovalPermission', 'Platform'],
  ['SerialNumberRuleActionPermissions', 'Platform'],
  ['SerialNumbers', 'Platform'],
  ['PaymentMerchantConfig', 'Payments'],
  ['PaymentOrderIdempotency', 'Payments'],
  ['CodeGenerationFailureRecovery', 'Platform'],
  ['CodeGenerationRunArchive', 'Platform'],
  ['CodeGenerationRunSource', 'Platform'],
  ['DocumentAccessLifecycle', 'Platform'],
  ['DocumentQueryGovernance', 'Platform'],
  ['DocumentPreviewLifecycle', 'Platform'],
  ['WebhookFanoutBudget', 'Webhooks'],
  ['WebhookDeliveryHistoryIndex', 'Webhooks'],
  ['WebhookDeliveryAttempts', 'Webhooks'],
  ['WebhookReplayReceipts', 'Webhooks'],
  ['WebhookSigningKeyIdentity', 'Webhooks'],
  ['WebhookSigningKeyRotations', 'Webhooks'],
  ['WebhookDeliveryRecovery', 'Webhooks'],
  ['DocumentAnonymousPreviewRequester', 'Platform'],
  ['SerialRuleApprovalCommands', 'Platform'],
  ['SerialRuleEnableApproval', 'Platform'],
  ['DataApprovalCommandReceipts', 'Workflow'],
  ['PaymentPermissions', 'Payments'],
  ['PaymentNotifyRefund', 'Payments'],
  ['PaymentRefundPermissions', 'Payments'],
  ['PaymentAlipayPagePay', 'Payments'],
  ['GoViewProject', 'Platform'],
  ['GoViewProjectPermissions', 'Platform'],
  ['K3CloudFoundation', 'Platform'],
  ['K3CloudPermissions', 'Platform'],
  ['OcrFoundation', 'Platform'],
  ['OcrPermissions', 'Platform'],
  ['DingTalkApprovalSync', 'Platform'],
  ['DingTalkApprovalSyncActionPermissions', 'Platform'],
  ['WeChatMiniProgramBinding', 'Platform'],
  ['WeChatMiniProgramBindingPermissions', 'Platform'],
  ['TenantResourceFile', 'Files'],
  ['AiModelConfig', 'Ai'],
  ['AiModelConfigPermission', 'Ai'],
  ['AiChatSession', 'Ai'],
  ['AiChatSessionPermission', 'Ai'],
  ['AiAgentToolCall', 'Ai'],
  ['AiAgentToolPermission', 'Ai'],
  ['AiQuotaReservation', 'Ai'],
  ['AiChatGenerationLease', 'Ai'],
  ['AiToolExecutionStatus', 'Ai'],
  ['AiOperationBudget', 'Ai'],
  ['AiAgentRuntime', 'Ai'],
  ['AiAgentWorkerHeartbeat', 'Ai'],
  ['AiAgentApproval', 'Ai'],
  ['AiMcpRemoteConnection', 'Ai'],
  ['AiAgentRunSessionKind', 'Ai'],
  ['PersonalScheduleCompletion', 'Calendar'],
  ['DocumentRecentSearchIndex', 'Platform'],
  ['DocumentShareCreation', 'Platform'],
  ['CoarseActionPermissionSplit', 'Identity'],
  ['ImportProfilesAndInputSnapshots', 'ImportExport'],
  ['ImportTaskCancellation', 'ImportExport'],
]);

export function migrationScriptStem(scriptName) {
  const match = /^(\d+)_(.+)\.sql$/.exec(scriptName);
  if (!match) {
    throw new Error('Unexpected migration script name: ' + scriptName);
  }
  return match[2];
}

/**
 * @returns {'Shared'|string} 模块名；Shared 表示基础设施，跨模块脚本仍受显式前置条件约束。
 */
export function inferMigrationModuleOwner(scriptName) {
  const stem = migrationScriptStem(scriptName);
  if (SHARED_STEMS.has(stem)) {
    return 'Shared';
  }
  const override = STEM_MODULE_OVERRIDES.get(stem);
  if (override) {
    return override;
  }
  for (const module of OFFICIAL_MODULE_NAMES) {
    if (stem === module || stem.startsWith(module)) {
      return module;
    }
  }
  // 历史脚本前缀与官方键不同，只有这些别名需要单独解释。
  if (stem.startsWith('Observability')) return 'ObservabilityAdmin';
  if (stem.startsWith('Host')) return 'Identity';
  throw new Error('Unable to infer migration module owner for script: ' + scriptName);
}

export function buildPresetMigrationInventory(fullInventory, preset, modules) {
  const moduleSet = new Set(modules);
  const selected = fullInventory.scripts.filter(({ name }) => {
    const owner = inferMigrationModuleOwner(name);
    if (owner === 'Shared') return (SHARED_MODULE_REQUIREMENTS.get(migrationScriptStem(name)) ?? [])
      .every(module => moduleSet.has(module));
    return moduleSet.has(owner);
  });
  if (selected.length === 0) {
    throw new Error('Preset migration inventory is empty for preset: ' + preset);
  }
  return {
    selectionStatus: `preset-${preset}`,
    preset,
    scripts: selected,
  };
}
