import { isContributionItem, isPointsId, pointsList, type ContributionItem } from '@fullnet/client-contracts';
import { request } from './http';

const path = '/api/v1/growth/contributions';

export async function listContributions(page: number, signal: AbortSignal): Promise<ContributionItem[]> {
  return pointsList(await request<unknown>(path + '?page=' + page, { method: 'GET' }, signal), isContributionItem);
}

async function post(route: string, data: object, signal: AbortSignal): Promise<ContributionItem> {
  const result = await request<unknown>(route, {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(data)
  }, signal);
  if (!isContributionItem(result)) throw new TypeError('growth.contribution.invalid_response');
  return result;
}

export function recordContribution(sourceId: string, userId: string, kind: ContributionItem['kind'], signal: AbortSignal) {
  if (!isPointsId(sourceId) || !isPointsId(userId)) throw new TypeError('growth.contribution.invalid_source');
  return post(path, { sourceId, userId, kind }, signal);
}

export function decideContribution(id: string, approve: boolean, signal: AbortSignal) {
  if (!isPointsId(id)) throw new TypeError('growth.contribution.invalid_id');
  return post(path + '/' + id + '/decisions', { approve }, signal);
}
