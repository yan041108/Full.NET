import { isRecord, isInteger, type PagedResult, type ReportingDefinitionSummary, type ReportingDefinitionVersionSummary, isReportingDefinitionSummary, isReportingDefinitionVersionSummary } from '@fullnet/client-contracts';
import {
  reportingListPublishedDefinitionVersions,
  reportingListTenantVersionGrants,
  isReportingTenantVersionGrantPage,
  reportingGrantTenantVersion,
  reportingRevokeTenantVersion,
  isReportingDefinition,
  isReportingPublishedVersionList,
  type ReportingPublishedVersion,
  isReportingDefinitionList,
  isReportingDefinitionVersion,
  isReportingDefinitionVersionList,
  isReportingGroup,
  isReportingGroupList,
  isReportingQueryPortDefinition,
  isReportingQueryPortList,
  type CreateReportingDefinitionRequest,
  type CreateReportingGroupRequest,
  type PublishReportingDefinitionRequest,
  type ReportingDefinition,
  type ReportingDefinitionListQuery,
  type ReportingDefinitionVersion,
  type ReportingGroup,
  type ReportingQueryPortDefinition,
  type UpdateReportingDefinitionRequest,
  type UpdateReportingGroupRequest
} from '@fullnet/client-contracts';
import { http, request } from './http';
import { matchesReportingDraft, sameReportingId, validReportingDefinition, validReportingGroup, validReportingPort, validReportingVersion, reportingId } from '../guards/reporting-management-guards';

function buildDefinitionListQuery(query: ReportingDefinitionListQuery): string {
  const params = new URLSearchParams({ page: String(query.page ?? 1), pageSize: String(query.pageSize ?? 20) });
  if (query.groupId?.trim()) {
    params.set('groupId', query.groupId.trim());
  }
  if (query.nameContains?.trim()) {
    params.set('nameContains', query.nameContains.trim());
  }
  const serialized = params.toString();
  return serialized ? `?${serialized}` : '';
}

export async function listReportingGroups(signal?: AbortSignal): Promise<ReportingGroup[]> {
  const value = await request<unknown>('/api/v1/reporting/groups', { method: 'GET' }, signal);
  if (!isReportingGroupList(value) || !value.every(validReportingGroup) || new Set(value.map(row => row.id.toLowerCase())).size !== value.length) {
    throw new Error('client.invalid_reporting_group_list');
  }
  return value;
}

export async function createReportingGroup(
  body: CreateReportingGroupRequest,
  signal?: AbortSignal
): Promise<ReportingGroup> {
  const input = { ...body };
  const value = await request<unknown>('/api/v1/reporting/groups', { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(input) }, signal);
  if (!isReportingGroup(value) || !validReportingGroup(value) || value.version !== 1 || !sameReportingId(value.parentId, input.parentId)
    || value.name !== input.name.trim() || value.sortOrder !== input.sortOrder || value.isEnabled !== input.isEnabled) {
    throw new Error('client.invalid_reporting_group');
  }
  return value;
}

export async function updateReportingGroup(
  id: string,
  body: UpdateReportingGroupRequest,
  signal?: AbortSignal
): Promise<ReportingGroup> {
  const input = { ...body };
  const value = await request<unknown>(
    `/api/v1/reporting/groups/${encodeURIComponent(id)}`,
    { method: 'PUT', headers: { 'content-type': 'application/json' }, body: JSON.stringify(input) },
    signal
  );
  if (!isReportingGroup(value) || !validReportingGroup(value) || !sameReportingId(value.id, id) || value.version !== input.version + 1
    || !sameReportingId(value.parentId, input.parentId) || value.name !== input.name.trim() || value.sortOrder !== input.sortOrder || value.isEnabled !== input.isEnabled) {
    throw new Error('client.invalid_reporting_group');
  }
  return value;
}

export async function deleteReportingGroup(id: string, signal?: AbortSignal): Promise<boolean> {
  const value = await request<unknown>(
    `/api/v1/reporting/groups/${encodeURIComponent(id)}`,
    { method: 'DELETE' },
    signal
  );
  if (typeof value !== 'boolean') throw new Error('client.invalid_reporting_group_delete_result');
  return value;
}

export async function listReportingQueryPorts(signal?: AbortSignal): Promise<ReportingQueryPortDefinition[]> {
  const value = await request<unknown>('/api/v1/reporting/query-ports', { method: 'GET' }, signal);
  if (!isReportingQueryPortList(value) || !value.every(validReportingPort) || new Set(value.map(row => row.queryPortKey)).size !== value.length) {
    throw new Error('client.invalid_reporting_query_port_list');
  }
  return value;
}

export async function getReportingQueryPort(
  queryPortKey: string,
  signal?: AbortSignal
): Promise<ReportingQueryPortDefinition> {
  const value = await request<unknown>(
    `/api/v1/reporting/query-ports/${encodeURIComponent(queryPortKey)}`,
    { method: 'GET' },
    signal
  );
  if (!isReportingQueryPortDefinition(value) || !validReportingPort(value) || value.queryPortKey !== queryPortKey) {
    throw new Error('client.invalid_reporting_query_port');
  }
  return value;
}

export async function listReportingDefinitions(
  query: ReportingDefinitionListQuery = {},
  signal?: AbortSignal
): Promise<PagedResult<ReportingDefinitionSummary>> {
  const input = { ...query };
  const page = input.page ?? 1;
  const pageSize = input.pageSize ?? 20;
  const groupId = input.groupId?.trim();
  const value = await request<unknown>(
    `/api/v1/reporting/definitions${buildDefinitionListQuery(input)}`,
    { method: 'GET' },
    signal
  );
  if (!isRecord(value) || !Array.isArray(value.items) || !value.items.every(isReportingDefinitionSummary)
    || value.page !== page || value.pageSize !== pageSize || !Number.isSafeInteger(value.total) || Number(value.total) < value.items.length
    || value.items.length > pageSize || new Set(value.items.map(row => row.id.toLowerCase())).size !== value.items.length
    || value.items.some(row => !reportingId(row.id) || !reportingId(row.groupId) || !reportingId(row.dataSourceId)
      || !Number.isSafeInteger(row.version) || row.version < 1 || !Number.isSafeInteger(row.latestPublishedVersionNumber)
      || row.latestPublishedVersionNumber < 0 || (groupId && !sameReportingId(row.groupId, groupId)))) {
    throw new Error('client.invalid_reporting_definition_list');
  }
  return value as unknown as PagedResult<ReportingDefinitionSummary>;
}

export async function getReportingDefinition(
  id: string,
  signal?: AbortSignal
): Promise<ReportingDefinition> {
  const value = await request<unknown>(
    `/api/v1/reporting/definitions/${encodeURIComponent(id)}`,
    { method: 'GET' },
    signal
  );
  if (!isReportingDefinition(value) || !validReportingDefinition(value) || !sameReportingId(value.id, id)) {
    throw new Error('client.invalid_reporting_definition');
  }
  return value;
}

export async function createReportingDefinition(
  body: CreateReportingDefinitionRequest,
  signal?: AbortSignal
): Promise<ReportingDefinition> {
  const input = { ...body, parameterSchema: body.parameterSchema.map(row => ({ ...row })) };
  const value = await request<unknown>('/api/v1/reporting/definitions', { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(input) }, signal);
  if (!isReportingDefinition(value) || !validReportingDefinition(value) || value.version !== 1 || value.latestPublishedVersionNumber !== 0
    || value.definitionKey !== input.definitionKey.trim() || !matchesReportingDraft(value, input)) {
    throw new Error('client.invalid_reporting_definition');
  }
  return value;
}

export async function updateReportingDefinition(
  id: string,
  body: UpdateReportingDefinitionRequest,
  signal?: AbortSignal
): Promise<ReportingDefinition> {
  const input = { ...body, parameterSchema: body.parameterSchema.map(row => ({ ...row })) };
  const value = await request<unknown>(
    `/api/v1/reporting/definitions/${encodeURIComponent(id)}`,
    { method: 'PUT', headers: { 'content-type': 'application/json' }, body: JSON.stringify(input) },
    signal
  );
  if (!isReportingDefinition(value) || !validReportingDefinition(value) || !sameReportingId(value.id, id) || value.version !== input.version + 1 || !matchesReportingDraft(value, input)) {
    throw new Error('client.invalid_reporting_definition');
  }
  return value;
}

export async function deleteReportingDefinition(id: string, signal?: AbortSignal): Promise<boolean> {
  const value = await request<unknown>(
    `/api/v1/reporting/definitions/${encodeURIComponent(id)}`,
    { method: 'DELETE' },
    signal
  );
  if (typeof value !== 'boolean') throw new Error('client.invalid_reporting_definition_delete_result');
  return value;
}

export async function publishReportingDefinition(
  id: string,
  body: PublishReportingDefinitionRequest,
  signal?: AbortSignal
): Promise<ReportingDefinitionVersion> {
  const input = { ...body };
  const value = await request<unknown>(
    `/api/v1/reporting/definitions/${encodeURIComponent(id)}/publish`,
    { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(input) },
    signal
  );
  if (!isReportingDefinitionVersion(value) || !validReportingVersion(value) || !sameReportingId(value.definitionId, id) || value.changeNote !== (input.changeNote?.trim() || null)) {
    throw new Error('client.invalid_reporting_definition_version');
  }
  return value;
}

export async function listReportingDefinitionVersions(
  id: string,
  signal?: AbortSignal, page = 1, pageSize = 20
): Promise<PagedResult<ReportingDefinitionVersionSummary>> {
  if (!reportingId(id) || !Number.isSafeInteger(page) || page < 1 || !Number.isSafeInteger(pageSize) || pageSize < 1 || pageSize > 100
    || !Number.isSafeInteger((page - 1) * pageSize)) throw new Error('client.invalid_reporting_definition_version_query');
  const value = await request<unknown>(
    `/api/v1/reporting/definitions/${encodeURIComponent(id)}/versions?page=${page}&pageSize=${pageSize}`,
    { method: 'GET' },
    signal
  );
  if (!isRecord(value) || !Array.isArray(value.items) || !value.items.every(row => isReportingDefinitionVersionSummary(row) && Number.isSafeInteger(row.versionNumber) && row.versionNumber > 0) || !isInteger(value.page) || !isInteger(value.pageSize) || typeof value.total !== 'number') {
    throw new Error('client.invalid_reporting_definition_version_list');
  }
  // 发布号从一连续递增且不可单独删除，倒序页和总数必须来自可接受的同一快照。
  const total = value.total;
  if (value.page !== page || value.pageSize !== pageSize || !Number.isSafeInteger(total) || total < 0
    || value.items.length !== Math.min(pageSize, Math.max(0, total - (page - 1) * pageSize))
    || value.items.some((row, index) => !reportingId(row.id) || !reportingId(row.dataSourceId) || !reportingId(row.publishedByUserId)
      || row.versionNumber !== total - (page - 1) * pageSize - index || 'parameterSchema' in row || 'layoutConfigJson' in row)
    || value.items.some(row => row.definitionId.toLowerCase() !== id.toLowerCase())
    || new Set(value.items.map(row => row.versionNumber)).size !== value.items.length
    || new Set(value.items.map(row => row.id.toLowerCase())).size !== value.items.length) throw new Error('client.invalid_reporting_definition_version');
  return value as unknown as PagedResult<ReportingDefinitionVersionSummary>;
}

/** 只读取当前作用域可以执行的不可变版本目录。 */
export async function listReportingPublishedVersions(signal?: AbortSignal): Promise<ReportingPublishedVersion[]> {
  const value = await reportingListPublishedDefinitionVersions(http, {}, signal);
  if (!isReportingPublishedVersionList(value)) throw new Error('client.invalid_reporting_definition_list');
  return value;
}

/** Host 按租户与版本进行显式授权，参数不会改变当前请求租户。 */
export async function setReportingTenantVersionGrant(definitionId: string, versionNumber: number,
  tenantId: string, grant: boolean, signal?: AbortSignal): Promise<boolean> {
  const parameters = { definitionId, versionNumber, tenantId };
  const value = grant
    ? await reportingGrantTenantVersion(http, parameters, signal)
    : await reportingRevokeTenantVersion(http, parameters, signal);
  if (value !== true) throw new Error('client.invalid_reporting_definition');
  return value;
}

/** 仅供 Host 按精确发布版本分页读取已授权租户。 */
export async function listReportingTenantVersionGrants(definitionId: string, versionNumber: number,
  page = 1, pageSize = 20, signal?: AbortSignal): Promise<import('@fullnet/client-contracts').ReportingTenantVersionGrantPage> {
  const value = await reportingListTenantVersionGrants(http, {definitionId, versionNumber, page, pageSize}, signal);
  if (!isReportingTenantVersionGrantPage(value) || value.page !== page || value.pageSize !== pageSize
    || new Set(value.items.map(id => id.toLowerCase())).size !== value.items.length || value.items.includes('00000000-0000-0000-0000-000000000000')) throw new Error('client.invalid_reporting_tenant_grants');
  return value;
}
