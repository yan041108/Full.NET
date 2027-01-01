import {
  isMergeCaseDetail, isMergeCasePage, isMergeCaseRow, type MergeCaseCommand,
  type MergeCaseDetail, type MergeCaseStatus
} from '@fullnet/client-contracts';
import { request } from './http';

const root = '/api/v1/growth/merge-cases';

export async function listMergeCases(status: MergeCaseStatus, after?: string) {
  const query = new URLSearchParams({ status });
  if (after) query.set('after', after);
  const result = await request<unknown>(root + '?' + query, { method: 'GET' });
  if (!isMergeCasePage(result) || result.status !== status || (after && result.items.some(row => row.id === after)))
    throw new TypeError('growth.cases.invalid');
  return result;
}

export async function getMergeCase(id: string, product: string) {
  const result = await request<unknown>(root + '/' + id, { method: 'GET' });
  if (!isMergeCaseDetail(result) || result.item.id !== id || result.productCode !== product)
    throw new TypeError('growth.cases.invalid');
  return result;
}

export async function reviewMergeCase(detail: MergeCaseDetail) {
  if (!isMergeCaseDetail(detail) || detail.action === 'Wait') throw new TypeError('growth.cases.invalid');
  const body: MergeCaseCommand = { action: detail.action };
  const result = await request<unknown>(root + '/' + detail.item.id + '/reviews', {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body)
  });
  if (!isMergeCaseRow(result) || result.id !== detail.item.id || result.claimCount !== detail.item.claimCount
    || result.status !== (detail.action === 'Retain' ? 'Retained' : 'Escalated'))
    throw new TypeError('growth.cases.invalid');
  return result;
}
