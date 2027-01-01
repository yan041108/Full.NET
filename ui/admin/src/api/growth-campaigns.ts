import {
  isCampaignBudget, isCampaignItem, isCampaignPage, type CampaignDraft, type CampaignItem
} from '@fullnet/client-contracts';
import { request } from './http';

const root = '/api/v1/growth/campaigns';

export async function listCampaigns(before?: number) {
  const result = await request<unknown>(root + (before ? '?before=' + before : ''), { method: 'GET' });
  if (!isCampaignPage(result)) throw new TypeError('growth.campaign.page.invalid');
  return result;
}

export async function getCampaignBudget(row: CampaignItem) {
  const result = await request<unknown>(root + '/' + row.id + '/budget', { method: 'GET' });
  if (!isCampaignBudget(result, row)) throw new TypeError('growth.campaign.budget.invalid');
  return result;
}

async function post(path: string, body: object) {
  const value = await request<unknown>(root + path, {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body)
  });
  if (!isCampaignItem(value)) throw new TypeError('growth.campaign.receipt.invalid');
  return value;
}

export function createCampaign(draft: CampaignDraft) {
  return post('', draft);
}

export type CampaignAction = 'simulate' | 'publish' | 'reject' | 'stop' | 'archive';

export function changeCampaign(row: CampaignItem, action: CampaignAction) {
  const routes = { simulate: 'simulations', publish: 'reviews', reject: 'reviews', stop: 'stops', archive: 'archives' };
  const command = { programId: row.programId, versionNo: row.versionNo };
  return post('/' + row.id + '/' + routes[action], action === 'publish' || action === 'reject'
    ? { ...command, approve: action === 'publish' } : command);
}
