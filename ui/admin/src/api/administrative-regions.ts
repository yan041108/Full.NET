import {
  isAdministrativeRegion,
  isAdministrativeRegionChild,
  isAdministrativeRegionDatasetManifest,
  isFullNetProblemDetails,
  isAdministrativeRegionPage,
  isAdministrativeRegionTreeNode,
  isImportAdministrativeRegionsApplyResult,
  isImportAdministrativeRegionsPreview,
  type AdministrativeRegion,
  type AdministrativeRegionChild,
  type AdministrativeRegionDatasetManifest,
  type AdministrativeRegionPage,
  type AdministrativeRegionTreeNode,
  type CreateAdministrativeRegionRequest,
  type ImportAdministrativeRegionsApplyRequest,
  type ImportAdministrativeRegionsApplyResult,
  type ImportAdministrativeRegionsPreview,
  type ImportAdministrativeRegionsRequest,
  type UpdateAdministrativeRegionRequest
} from '@fullnet/client-contracts';
import { request } from './http';

function sameParent(left?: string | null, right?: string | null) {
  return (left?.toLowerCase() ?? null) === (right?.toLowerCase() ?? null);
}

/** 编辑时服务端会替换整行。缺失原值的详情不能用于构造更新请求。 */
function completeRegion(value: unknown): value is AdministrativeRegion {
  if (!isAdministrativeRegion(value) || !Number.isSafeInteger(value.version) || value.version < 1) return false;
  return [value.shortName, value.mergerName, value.zipCode, value.cityCode, value.pinYin, value.regionType, value.remark]
    .every(field => field === null || typeof field === 'string')
    && [value.longitude, value.latitude].every(field => field === null || Number.isFinite(field));
}

export interface AdministrativeRegionListQuery {
  page?: number;
  pageSize?: number;
  parentId?: string;
  name?: string;
  code?: string;
  level?: number;
}

function buildListQuery(query: AdministrativeRegionListQuery): string {
  const params = new URLSearchParams();
  params.set('page', String(query.page ?? 1));
  params.set('pageSize', String(query.pageSize ?? 20));
  if (query.parentId) {
    params.set('parentId', query.parentId);
  }
  if (query.name?.trim()) {
    params.set('name', query.name.trim());
  }
  if (query.code?.trim()) {
    params.set('code', query.code.trim());
  }
  if (query.level !== undefined) {
    params.set('level', String(query.level));
  }
  return params.toString();
}

export async function listAdministrativeRegionChildren(
  parentId?: string,
  signal?: AbortSignal
): Promise<AdministrativeRegionChild[]> {
  const params = parentId ? `?parentId=${encodeURIComponent(parentId)}` : '';
  const value = await request<unknown>(
    `/api/v1/regions/administrative-regions/children${params}`,
    { method: 'GET' },
    signal
  );
  if (!Array.isArray(value) || !value.every(isAdministrativeRegionChild)
    || value.some(row => !sameParent(row.parentId, parentId) || sameParent(row.id, parentId))
    || new Set(value.map(row => row.id.toLowerCase())).size !== value.length) {
    throw new Error('client.invalid_administrative_region_children');
  }
  return value;
}

export async function getAdministrativeRegionTree(
  parentId?: string,
  maxDepth = 5,
  signal?: AbortSignal
): Promise<AdministrativeRegionTreeNode[]> {
  const params = new URLSearchParams({ maxDepth: String(maxDepth) });
  if (parentId) {
    params.set('parentId', parentId);
  }
  const value = await request<unknown>(
    `/api/v1/regions/administrative-regions/tree?${params.toString()}`,
    { method: 'GET' },
    signal
  );
  if (!Array.isArray(value) || !value.every(isAdministrativeRegionTreeNode)) {
    throw new Error('client.invalid_administrative_region_tree');
  }
  return value;
}

export async function listAdministrativeRegions(
  query: AdministrativeRegionListQuery = {},
  signal?: AbortSignal
): Promise<AdministrativeRegionPage> {
  const value = await request<unknown>(
    `/api/v1/regions/administrative-regions?${buildListQuery(query)}`,
    { method: 'GET' },
    signal
  );
  if (!isAdministrativeRegionPage(value)) {
    throw new Error('client.invalid_administrative_region_page');
  }
  return value;
}

export async function getAdministrativeRegion(
  id: string,
  signal?: AbortSignal
): Promise<AdministrativeRegion> {
  const value = await request<unknown>(
    `/api/v1/regions/administrative-regions/${id}`,
    { method: 'GET' },
    signal
  );
  if (!completeRegion(value) || value.id.toLowerCase() !== id.toLowerCase()) {
    throw new Error('client.invalid_administrative_region');
  }
  return value;
}

export async function getLatestAdministrativeRegionDatasetManifest(
  datasetKey = 'china.administrative',
  signal?: AbortSignal
): Promise<AdministrativeRegionDatasetManifest | null> {
  try {
    const value = await request<unknown>(
      `/api/v1/regions/administrative-regions/dataset-manifest/latest?datasetKey=${encodeURIComponent(datasetKey)}`,
      { method: 'GET' },
      signal
    );
    if (!isAdministrativeRegionDatasetManifest(value) || value.datasetKey !== datasetKey) {
      throw new Error('client.invalid_administrative_region_manifest');
    }
    return value;
  } catch (error: unknown) {
    // 只有服务端确认尚无数据集才显示空状态，代理或路由的 404 仍需反馈。
    if (isFullNetProblemDetails(error) && error.status === 404 && error.code === 'regions.administrative_region_not_found') {
      return null;
    }
    throw error;
  }
}

export async function createAdministrativeRegion(
  body: CreateAdministrativeRegionRequest,
  signal?: AbortSignal
): Promise<AdministrativeRegion> {
  const { code, parentId } = body;
  const value = await request<unknown>(
    '/api/v1/regions/administrative-regions',
    {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify(body)
    },
    signal
  );
  if (!completeRegion(value) || value.code !== code.trim() || !sameParent(value.parentId, parentId) || value.version !== 1) {
    throw new Error('client.invalid_administrative_region');
  }
  return value;
}

export async function updateAdministrativeRegion(
  id: string,
  body: UpdateAdministrativeRegionRequest,
  signal?: AbortSignal
): Promise<AdministrativeRegion> {
  const { parentId, version } = body;
  const value = await request<unknown>(
    `/api/v1/regions/administrative-regions/${id}`,
    {
      method: 'PUT',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify(body)
    },
    signal
  );
  if (!completeRegion(value) || value.id.toLowerCase() !== id.toLowerCase()
    || !sameParent(value.parentId, parentId) || value.version !== version + 1) {
    throw new Error('client.invalid_administrative_region');
  }
  return value;
}

export async function deleteAdministrativeRegion(
  id: string,
  version: number,
  signal?: AbortSignal
): Promise<void> {
  await request<unknown>(
    `/api/v1/regions/administrative-regions/${id}/delete`,
    {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ version })
    },
    signal
  );
}

/** 预览决定用户将确认哪些改动。新增、更新必须来自文件，移除只能来自替换模式。 */
function validImportDiff(diff: ImportAdministrativeRegionsPreview, body: ImportAdministrativeRegionsRequest): boolean {
  const count = body.items.length - diff.skippedCount;
  if (diff.skippedCount < 0 || count <= 0 || diff.added.length + diff.updated.length > count
    || (body.mergeMode === 'replace' ? diff.skippedCount !== 0 : diff.removed.length !== 0)) return false;
  const inputCodes = new Set(body.items.map(item => typeof item?.code === 'string' ? item.code.trim() : ''));
  const seen = new Set<string>();
  function matches(row: { code: string; name: string }, included: boolean): boolean {
    if (!row || typeof row.code !== 'string' || !/^\p{Nd}{1,12}$/u.test(row.code)
      || typeof row.name !== 'string' || !row.name.trim() || seen.has(row.code)
      || inputCodes.has(row.code) !== included) return false;
    seen.add(row.code);
    return true;
  }
  return diff.added.every(row => matches(row, true) && Number.isInteger(row.level) && row.level >= 1 && row.level <= 5)
    && diff.updated.every(row => matches(row, true) && Array.isArray(row.changedFields)
      && row.changedFields.length > 0 && new Set(row.changedFields).size === row.changedFields.length
      && row.changedFields.every(field => typeof field === 'string' && !!field.trim()))
    && diff.removed.every(row => matches(row, false));
}

export async function previewAdministrativeRegionImport(
  body: ImportAdministrativeRegionsRequest,
  signal?: AbortSignal
): Promise<ImportAdministrativeRegionsPreview> {
  const value = await request<unknown>(
    '/api/v1/regions/administrative-regions/import/preview',
    {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify(body)
    },
    signal
  );
  if (!isImportAdministrativeRegionsPreview(value) || !validImportDiff(value, body)) {
    throw new Error('client.invalid_administrative_region_import_preview');
  }
  return value;
}

export async function applyAdministrativeRegionImport(
  body: ImportAdministrativeRegionsApplyRequest,
  signal?: AbortSignal
): Promise<ImportAdministrativeRegionsApplyResult> {
  const value = await request<unknown>(
    '/api/v1/regions/administrative-regions/import/apply',
    {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify(body)
    },
    signal
  );
  if (!isImportAdministrativeRegionsApplyResult(value)) {
    throw new Error('client.invalid_administrative_region_import_apply');
  }
  return value;
}

export type {
  AdministrativeRegion,
  AdministrativeRegionChild,
  AdministrativeRegionDatasetManifest,
  AdministrativeRegionPage,
  AdministrativeRegionTreeNode,
  ImportAdministrativeRegionsApplyResult,
  ImportAdministrativeRegionsPreview,
  ImportAdministrativeRegionsRequest
};
