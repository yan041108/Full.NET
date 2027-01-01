import {
  isMallAppeal, isMallInventory, isMallInspection, isMallOrder, isPointsId, pointsList,
  type MallInspection, type MallInventory
} from '@fullnet/client-contracts';
import { request } from './http';

const root = '/api/v1/mall/inventory';
const appeals = '/api/v1/mall/appeals';
const operations = '/api/v1/mall/operations/orders';

export async function unsettledOrders(page: number) {
  return pointsList(await request<unknown>(operations + '?page=' + page, { method: 'GET' }), isMallOrder);
}

export async function inspectOrder(id: string) {
  if (!isPointsId(id)) throw new TypeError('mall.order.invalid');
  const result = await request<unknown>(operations + '/' + id, { method: 'GET' });
  if (!isMallInspection(result) || result.order.id.toLowerCase() !== id.toLowerCase()) throw new TypeError('mall.inspection.invalid');
  return result;
}

export async function retryOrder(state: MallInspection, reason: string) {
  const attemptNo = (state.history[0]?.attemptNo ?? 0) + 1;
  const result = await request<unknown>(operations + '/' + state.order.id + '/retries', {
    method: 'POST', headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ orderStatus: state.order.status, pointsStatus: state.pointsStatus, attemptNo, reason })
  });
  if (!result || typeof result !== 'object' || !('orderId' in result) || !('attemptNo' in result)
    || result.orderId !== state.order.id || result.attemptNo !== attemptNo) throw new TypeError('mall.retry.invalid');
}

export async function listAppeals(page: number) {
  return pointsList(await request<unknown>(appeals + '?page=' + page, { method: 'GET' }), isMallAppeal);
}

export async function reviewAppeal(id: string, outcome: 'Approve' | 'Reject', note: string) {
  const result = await request<unknown>(appeals + '/' + id + '/decisions', {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ outcome, note })
  });
  if (!isMallAppeal(result) || result.id !== id || result.reviewNote !== note
    || (outcome === 'Reject' ? result.status !== 'AppealDenied' : !['AppealRefunding', 'AppealRefunded'].includes(result.status)))
    throw new TypeError('mall.appeal.invalid');
  return result;
}

export async function inventory(page: number) {
  return pointsList(await request<unknown>(root + '?page=' + page, { method: 'GET' }), isMallInventory);
}

async function submit(path: string, body: object) {
  const result = await request<unknown>(path, {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body)
  });
  if (!isMallInventory(result)) throw new TypeError('mall.inventory.invalid');
  return result;
}

export function publishReading(input: {
  requestId: string; category: string; title: string; bodyText: string; price: string; capacity: number
}) {
  return submit(root, input);
}

export function reviseReading(row: MallInventory) {
  const { price, version, listed } = row.offer;
  return submit(root + '/' + row.offer.id + '/revisions', { price, version, listed, capacity: row.capacity });
}
