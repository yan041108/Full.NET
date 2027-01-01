import {
  createAdminNavigationCatalog,
  type NavigationNode
} from '@fullnet/client-contracts';
import type { MessageKey } from '@fullnet/admin-i18n';

export interface LocalNavigationDefinition {
  routeName: string;
  path: string;
  titleKey: MessageKey;
  captionKey: MessageKey;
}

/** 共享契约只负责稳定路由语义，本地多语言标题仍由管理端自行绑定。 */
const navigationCatalog = createAdminNavigationCatalog();

/** 组件键到本地文案键的闭合映射；缺任何一侧都按未知导航失败关闭。 */
const messageKeys = new Map<string, Pick<LocalNavigationDefinition, 'titleKey' | 'captionKey'>>([
  ['webhook-subscriptions', { titleKey: 'navigation.webhooks.title', captionKey: 'navigation.webhooks.caption' }],
  ['payments-merchant-configs', { titleKey: 'navigation.paymentMerchantConfigs.title', captionKey: 'navigation.paymentMerchantConfigs.caption' }],
  ['payments-orders', { titleKey: 'navigation.paymentOrders.title', captionKey: 'navigation.paymentOrders.caption' }],
  ['payments-refunds', { titleKey: 'navigation.paymentRefunds.title', captionKey: 'navigation.paymentRefunds.caption' }],
  ['overview', {
    titleKey: 'navigation.overview.title',
    captionKey: 'navigation.overview.caption'
  }],
  ['tenant-context', {
    titleKey: 'navigation.tenantContext.title',
    captionKey: 'navigation.tenantContext.caption'
  }],
  ['tenants', {
    titleKey: 'navigation.tenants.title',
    captionKey: 'navigation.tenants.caption'
  }],
  ['tenant-packages', {
    titleKey: 'navigation.tenantPackages.title',
    captionKey: 'navigation.tenantPackages.caption'
  }],
  ['users', {
    titleKey: 'navigation.users.title',
    captionKey: 'navigation.users.caption'
  }],
  ['online-sessions', {
    titleKey: 'navigation.onlineSessions.title',
    captionKey: 'navigation.onlineSessions.caption'
  }],
  ['api-keys', {
    titleKey: 'navigation.apiKeys.title',
    captionKey: 'navigation.apiKeys.caption'
  }],
  ['open-access-clients', {
    titleKey: 'navigation.openAccessClients.title',
    captionKey: 'navigation.openAccessClients.caption'
  }],
  ['oidc-clients', {
    titleKey: 'navigation.oidcClients.title',
    captionKey: 'navigation.oidcClients.caption'
  }],
  ['oidc-authorizations', {
    titleKey: 'navigation.oidcAuthorizations.title',
    captionKey: 'navigation.oidcAuthorizations.caption'
  }],
  ['oidc-signing-keys', {
    titleKey: 'navigation.oidcSigningKeys.title',
    captionKey: 'navigation.oidcSigningKeys.caption'
  }],
  ['registration-ways', {
    titleKey: 'navigation.registrationWays.title',
    captionKey: 'navigation.registrationWays.caption'
  }],
  ['tenant-members', {
    titleKey: 'navigation.tenantMembers.title',
    captionKey: 'navigation.tenantMembers.caption'
  }],
  ['ldap-connections', {
    titleKey: 'navigation.ldapConnections.title',
    captionKey: 'navigation.ldapConnections.caption'
  }],
  ['oauth-providers', {
    titleKey: 'navigation.oauthProviders.title',
    captionKey: 'navigation.oauthProviders.caption'
  }],
  ['modules', {
    titleKey: 'navigation.modules.title',
    captionKey: 'navigation.modules.caption'
  }],
  ['module-selection', {
    titleKey: 'navigation.moduleSelection.title',
    captionKey: 'navigation.moduleSelection.caption'
  }],
  ['roles', {
    titleKey: 'navigation.roles.title',
    captionKey: 'navigation.roles.caption'
  }],
  ['menus', {
    titleKey: 'navigation.menus.title',
    captionKey: 'navigation.menus.caption'
  }],
  ['org-units', {
    titleKey: 'navigation.orgUnits.title',
    captionKey: 'navigation.orgUnits.caption'
  }],
  ['org-user-units', {
    titleKey: 'navigation.orgUserUnits.title',
    captionKey: 'navigation.orgUserUnits.caption'
  }],
  ['org-positions', {
    titleKey: 'navigation.orgPositions.title',
    captionKey: 'navigation.orgPositions.caption'
  }],
  ['org-position-levels', {
    titleKey: 'navigation.orgPositionLevels.title',
    captionKey: 'navigation.orgPositionLevels.caption'
  }],
  ['org-user-positions', {
    titleKey: 'navigation.orgUserPositions.title',
    captionKey: 'navigation.orgUserPositions.caption'
  }],
  ['super-administrators', {
    titleKey: 'navigation.superAdministrators.title',
    captionKey: 'navigation.superAdministrators.caption'
  }],
  ['dict-types', {
    titleKey: 'navigation.dictTypes.title',
    captionKey: 'navigation.dictTypes.caption'
  }],
  ['tenant-dict-types', {
    titleKey: 'navigation.tenantDictTypes.title',
    captionKey: 'navigation.tenantDictTypes.caption'
  }],
  ['config-entries', {
    titleKey: 'navigation.configEntries.title',
    captionKey: 'navigation.configEntries.caption'
  }],
  ['diagnostic-policy', {
    titleKey: 'navigation.diagnosticPolicy.title',
    captionKey: 'navigation.diagnosticPolicy.caption'
  }],
  ['enum-catalogs', {
    titleKey: 'navigation.enumCatalogs.title',
    captionKey: 'navigation.enumCatalogs.caption'
  }],
  ['host-files', {
    titleKey: 'navigation.hostFiles.title',
    captionKey: 'navigation.hostFiles.caption'
  }],
  ['storage-providers', {
    titleKey: 'navigation.storageProviders.title',
    captionKey: 'navigation.storageProviders.caption'
  }],
  ['host-document-items', {
    titleKey: 'navigation.hostDocumentItems.title',
    captionKey: 'navigation.hostDocumentItems.caption'
  }],
  ['document-categories', {
    titleKey: 'navigation.documentCategories.title',
    captionKey: 'navigation.documentCategories.caption'
  }],
  ['document-tags', {
    titleKey: 'navigation.documentTags.title',
    captionKey: 'navigation.documentTags.caption'
  }],
  ['document-recycle-bin', {
    titleKey: 'navigation.documentRecycleBin.title',
    captionKey: 'navigation.documentRecycleBin.caption'
  }],
  ['document-shares', {
    titleKey: 'navigation.documentShares.title',
    captionKey: 'navigation.documentShares.caption'
  }],
  ['document-permissions', {
    titleKey: 'navigation.documentPermissions.title',
    captionKey: 'navigation.documentPermissions.caption'
  }],
  ['document-statistics', {
    titleKey: 'navigation.documentStatistics.title',
    captionKey: 'navigation.documentStatistics.caption'
  }],
  ['document-preview-tasks', {
    titleKey: 'navigation.documentPreviewTasks.title',
    captionKey: 'navigation.documentPreviewTasks.caption'
  }],
  ['import-export-tasks', {
    titleKey: 'navigation.importExportTasks.title',
    captionKey: 'navigation.importExportTasks.caption'
  }],
  ['reporting-data-sources', {
    titleKey: 'navigation.reportingDataSources.title',
    captionKey: 'navigation.reportingDataSources.caption'
  }],
  ['reporting-definitions', {
    titleKey: 'navigation.reportingDefinitions.title',
    captionKey: 'navigation.reportingDefinitions.caption'
  }],
  ['reporting-execute', {
    titleKey: 'navigation.reportingExecute.title',
    captionKey: 'navigation.reportingExecute.caption'
  }],
  ['reporting-export-tasks', {
    titleKey: 'navigation.reportingExportTasks.title',
    captionKey: 'navigation.reportingExportTasks.caption'
  }],
  ['printing-published-templates', {
    titleKey: 'navigation.printingPublishedTemplates.title',
    captionKey: 'navigation.printingPublishedTemplates.caption'
  }],
  ['printing-preview', {
    titleKey: 'navigation.printingPreview.title',
    captionKey: 'navigation.printingPreview.caption'
  }],
  ['host-messaging-ops', {
    titleKey: 'navigation.hostMessagingOps.title',
    captionKey: 'navigation.hostMessagingOps.caption'
  }],
  ['host-announcements', {
    titleKey: 'navigation.hostAnnouncements.title',
    captionKey: 'navigation.hostAnnouncements.caption'
  }],
  ['my-host-announcements', {
    titleKey: 'navigation.myHostAnnouncements.title',
    captionKey: 'navigation.myHostAnnouncements.caption'
  }],
  ['inbox-messages', {
    titleKey: 'navigation.inboxMessages.title',
    captionKey: 'navigation.inboxMessages.caption'
  }],
  ['notification-templates', {
    titleKey: 'navigation.notificationTemplates.title',
    captionKey: 'navigation.notificationTemplates.caption'
  }],
  ['notification-provider-profiles', {
    titleKey: 'navigation.notificationProviderProfiles.title',
    captionKey: 'navigation.notificationProviderProfiles.caption'
  }],
  ['notification-bindings', {
    titleKey: 'navigation.notificationBindings.title',
    captionKey: 'navigation.notificationBindings.caption'
  }],
  ['notification-deliveries', {
    titleKey: 'navigation.notificationDeliveries.title',
    captionKey: 'navigation.notificationDeliveries.caption'
  }],
  ['notification-producer-scenes', {
    titleKey: 'navigation.notificationProducerScenes.title',
    captionKey: 'navigation.notificationProducerScenes.caption'
  }],
  ['notification-quotas', {
    titleKey: 'navigation.notificationQuotas.title',
    captionKey: 'navigation.notificationQuotas.caption'
  }],
  ['notification-preferences', {
    titleKey: 'navigation.notificationPreferences.title',
    captionKey: 'navigation.notificationPreferences.caption'
  }],
  ['notification-recipient-endpoints', {
    titleKey: 'navigation.notificationRecipientEndpoints.title',
    captionKey: 'navigation.notificationRecipientEndpoints.caption'
  }],
  ['notification-dingtalk-approval-sync', {
    titleKey: 'navigation.dingtalkApprovalSync.title',
    captionKey: 'navigation.dingtalkApprovalSync.caption'
  }],
  ['notification-wechat-miniprogram-bindings', {
    titleKey: 'navigation.wechatMiniProgramBindings.title',
    captionKey: 'navigation.wechatMiniProgramBindings.caption'
  }],
  ['host-jobs', {
    titleKey: 'navigation.hostJobs.title',
    captionKey: 'navigation.hostJobs.caption'
  }],
  ['host-job-schedules', {
    titleKey: 'navigation.hostJobSchedules.title',
    captionKey: 'navigation.hostJobSchedules.caption'
  }],
  ['host-job-executions', {
    titleKey: 'navigation.hostJobExecutions.title',
    captionKey: 'navigation.hostJobExecutions.caption'
  }],
  ['host-job-health', {
    titleKey: 'navigation.hostJobHealth.title',
    captionKey: 'navigation.hostJobHealth.caption'
  }],
  ['personal-schedules', {
    titleKey: 'navigation.personalSchedules.title',
    captionKey: 'navigation.personalSchedules.caption'
  }],
  ['host-release-notes', {
    titleKey: 'navigation.hostReleaseNotes.title',
    captionKey: 'navigation.hostReleaseNotes.caption'
  }],
  ['backup-executor', {
    titleKey: 'navigation.backupExecutor.title',
    captionKey: 'navigation.backupExecutor.caption'
  }],
  ['my-release-notes', {
    titleKey: 'navigation.myReleaseNotes.title',
    captionKey: 'navigation.myReleaseNotes.caption'
  }],
  ['my-tasks', {
    titleKey: 'navigation.myTasks.title',
    captionKey: 'navigation.myTasks.caption'
  }],
  ['administrative-regions', {
    titleKey: 'navigation.administrativeRegions.title',
    captionKey: 'navigation.administrativeRegions.caption'
  }],
  ['code-generation-catalog', {
    titleKey: 'navigation.codeGenerationCatalog.title',
    captionKey: 'navigation.codeGenerationCatalog.caption'
  }],
  ['code-generation-templates', {
    titleKey: 'navigation.codeGenerationTemplates.title',
    captionKey: 'navigation.codeGenerationTemplates.caption'
  }],
  ['code-generation-previews', {
    titleKey: 'navigation.codeGenerationPreviews.title',
    captionKey: 'navigation.codeGenerationPreviews.caption'
  }],
  ['points-programs', {
    titleKey: 'navigation.points.title',
    captionKey: 'navigation.points.caption'
  }],
  ['serial-number-rules', {
    titleKey: 'navigation.serialNumberRules.title',
    captionKey: 'navigation.serialNumberRules.caption'
  }],
  ['data-approval-requests', {
    titleKey: 'navigation.dataApprovalRequests.title',
    captionKey: 'navigation.dataApprovalRequests.caption'
  }],
  ['data-approval-scenarios', {
    titleKey: 'navigation.dataApprovalScenarios.title',
    captionKey: 'navigation.dataApprovalScenarios.caption'
  }],
  ['access-logs', {
    titleKey: 'navigation.accessLogs.title',
    captionKey: 'navigation.accessLogs.caption'
  }],
  ['authentication-events', {
    titleKey: 'navigation.authenticationEvents.title',
    captionKey: 'navigation.authenticationEvents.caption'
  }],
  ['observability-log-files', {
    titleKey: 'navigation.observabilityLogFiles.title',
    captionKey: 'navigation.observabilityLogFiles.caption'
  }],
  ['observability-server-monitor', {
    titleKey: 'navigation.observabilityServerMonitor.title',
    captionKey: 'navigation.observabilityServerMonitor.caption'
  }],
  ['observability-cache-policies', {
    titleKey: 'navigation.observabilityCachePolicies.title',
    captionKey: 'navigation.observabilityCachePolicies.caption'
  }],
  ['observability-elasticsearch-health', {
    titleKey: 'navigation.observabilityElasticsearchHealth.title',
    captionKey: 'navigation.observabilityElasticsearchHealth.caption'
  }],
  ['mqtt-control-plane', {
    titleKey: 'navigation.mqttControlPlane.title',
    captionKey: 'navigation.mqttControlPlane.caption'
  }],
  ['cryptography-gm-keys', {
    titleKey: 'navigation.cryptographyGmKeys.title',
    captionKey: 'navigation.cryptographyGmKeys.caption'
  }],
  ['log-timeline', { titleKey: 'navigation.logTimeline.title', captionKey: 'navigation.logTimeline.caption' }],
  ['operation-logs', {
    titleKey: 'navigation.operationLogs.title',
    captionKey: 'navigation.operationLogs.caption'
  }],
  ['exception-logs', {
    titleKey: 'navigation.exceptionLogs.title',
    captionKey: 'navigation.exceptionLogs.caption'
  }],
  ['outbound-call-logs', {
    titleKey: 'navigation.outboundCallLogs.title',
    captionKey: 'navigation.outboundCallLogs.caption'
  }],
  ['workflow-todos', {
    titleKey: 'navigation.workflowTodos.title',
    captionKey: 'navigation.workflowTodos.caption'
  }],
  ['workflow-claim-pools', {
    titleKey: 'workflowTodos.claimPools',
    captionKey: 'workflowTodos.claimPools'
  }],
  ['workflow-cc', {
    titleKey: 'navigation.workflowCc.title',
    captionKey: 'navigation.workflowCc.caption'
  }],
  ['workflow-definitions', {
    titleKey: 'navigation.workflowDefinitions.title',
    captionKey: 'navigation.workflowDefinitions.caption'
  }],
  ['workflow-forms', {
    titleKey: 'navigation.workflowForms.title',
    captionKey: 'navigation.workflowForms.caption'
  }],
  ['workflow-collaboration-grants', { titleKey: 'navigation.workflowCollaboration.title', captionKey: 'navigation.workflowCollaboration.caption' }],
  ['workflow-calendars', {
    titleKey: 'navigation.workflowCalendars.title',
    captionKey: 'navigation.workflowCalendars.caption'
  }],
  ['workflow-instances', {
    titleKey: 'navigation.workflowInstances.title',
    captionKey: 'navigation.workflowInstances.caption'
  }],
  ['workflow-recovery-tasks', {
    titleKey: 'navigation.workflowRecoveryTasks.title',
    captionKey: 'navigation.workflowRecoveryTasks.caption'
  }],
  ['ai-knowledge-bases', { titleKey: 'knowledge.title', captionKey: 'knowledge.caption' }],
  ['ai-knowledge-documents', { titleKey: 'knowledge.documents', captionKey: 'knowledge.documentsCaption' }],
  ['ai-knowledge-search', { titleKey: 'knowledge.search', captionKey: 'knowledge.searchCaption' }],
  ['ai-knowledge-operations', { titleKey: 'knowledge.operations', captionKey: 'knowledge.operationsCaption' }],
  ['ai-knowledge-evaluation-sets', { titleKey: 'knowledge.evaluationSets', captionKey: 'knowledge.evaluationSetsCaption' }],
  ['ai-knowledge-finance', { titleKey: 'knowledge.finance', captionKey: 'knowledge.financeCaption' }],
  ['ai-knowledge-faqs', { titleKey: 'knowledge.faqs', captionKey: 'knowledge.faqsCaption' }],
  ['ai-agent-runs', {
    titleKey: 'navigation.aiAgentRuns.title',
    captionKey: 'navigation.aiAgentRuns.caption'
  }]
]);

/** 返回组件键对应的本地可信导航定义，未知键始终拒绝。 */
export function localNavigationFor(
  componentKey: string
): Readonly<LocalNavigationDefinition> | undefined {
  const entry = navigationCatalog.localNavigationFor(componentKey);
  const keys = messageKeys.get(componentKey);
  if (entry === undefined || keys === undefined) {
    return undefined;
  }

  return {
    routeName: entry.routeName,
    path: entry.path,
    ...keys
  };
}

/** 判断服务端导航中的每个组件键是否已由当前 Vue 版本显式发布。 */
export function isSupportedNavigationTree(
  navigation: readonly NavigationNode[]
): boolean {
  return navigationCatalog.isSupportedNavigationTree(navigation);
}

/** 按服务端树顺序生成只读平铺视图，供侧栏和路由权限检查复用。 */
export function flattenNavigation(
  navigation: readonly NavigationNode[]
): NavigationNode[] {
  return navigationCatalog.flattenNavigation(navigation);
}
