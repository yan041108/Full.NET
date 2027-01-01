import { isPointsAmount, isPointsId } from './points.js';

export interface MallOffer {
  id: string; category: string; title: string; price: string; version: number; available: number; listed: boolean;
}
export interface MallInventory { offer: MallOffer; capacity: number; reserved: number; sold: number }
export interface MallQuote { requestId: string; offer: MallOffer; programId: string; balance: string; quantity: 1; eligible: boolean }
const appealStates = ['Appealed', 'AppealDenied', 'AppealRefunding', 'AppealRefunded'] as const;
export interface MallAppeal {
  id: string; orderId: string; title: string; price: string; reason: string; createdAtUtc: string;
  status: typeof appealStates[number]; reviewNote: string;
}
export function isMallAppeal(v: unknown): v is MallAppeal {
  return record(v) && isPointsId(v.id) && isPointsId(v.orderId) && typeof v.title === 'string' && price(v.price)
    && typeof v.reason === 'string' && !!v.reason.trim() && v.reason.length <= 240
    && typeof v.reviewNote === 'string' && v.reviewNote.length <= 240
    && appealStates.some(s => s === v.status) && (v.status === 'Appealed' ? v.reviewNote === '' : !!v.reviewNote.trim())
    && typeof v.createdAtUtc === 'string' && Number.isFinite(Date.parse(v.createdAtUtc))
    && !('bodyText' in v) && !('reviewerId' in v) && !('userId' in v);
}

export interface MallOrder {
  id: string; title: string; skuId: string; programId: string; price: string; version: number;
  status: MallAppeal['status'] | 'Pending' | 'Cancelling' | 'Cancelled' | 'Granted' | 'Unread' | 'Refunding' | 'Refunded' | 'Completed' | 'Declined'; createdAtUtc: string;
}

const ledgerStates = ['Missing', 'Mismatch', 'Unavailable', 'Frozen', 'Consumed', 'Declined', 'Released', 'Refunded'] as const;
const decisions = ['Waiting', 'Retry', 'Closed', 'Conflict', 'Blocked'] as const;
const inFlight = ['Pending', 'Granted', 'Cancelling', 'Refunding', 'AppealRefunding'] as const;
interface MallRetryRecord {
  attemptNo: number; actorId: string; orderStatus: typeof inFlight[number]; pointsStatus: typeof ledgerStates[number];
  reason: string; createdAtUtc: string;
}
export interface MallInspection {
  order: MallOrder; pointsStatus: typeof ledgerStates[number]; decision: typeof decisions[number];
  retryAfterUtc: string; history: MallRetryRecord[];
}

export function isMallInspection(v: unknown): v is MallInspection {
  if (!record(v) || !isMallOrder(v.order) || !ledgerStates.some(s => s === v.pointsStatus)
    || !decisions.some(d => d === v.decision) || !Array.isArray(v.history) || v.history.length > 10
    || typeof v.retryAfterUtc !== 'string' || !Number.isFinite(Date.parse(v.retryAfterUtc))) return false;
  const status = v.order.status;
  if (v.decision === 'Retry' && (!inFlight.some(s => s === status) || ['Mismatch', 'Unavailable'].includes(String(v.pointsStatus)))) return false;
  return v.history.every((row: unknown, index: number, rows: unknown[]) => {
    const previous = rows[index - 1];
    return record(row) && isPointsId(row.actorId) && typeof row.attemptNo === 'number' && version(row.attemptNo)
      && (index === 0 || (record(previous) && previous.attemptNo === row.attemptNo + 1))
      && inFlight.some(s => s === row.orderStatus) && ledgerStates.some(s => s === row.pointsStatus)
      && typeof row.reason === 'string' && !!row.reason.trim() && row.reason.length <= 240
      && typeof row.createdAtUtc === 'string' && Number.isFinite(Date.parse(row.createdAtUtc));
  });
}

function record(value: unknown): value is Record<string, unknown> {
  return value !== null && typeof value === 'object' && !Array.isArray(value);
}
function units(value: unknown): value is number {
  return typeof value === 'number' && Number.isInteger(value) && value >= 0 && value <= 1000000000;
}
function version(value: unknown) {
  return typeof value === 'number' && Number.isSafeInteger(value) && value > 0;
}
function price(value: unknown) { return isPointsAmount(value) && value !== '0'; }

export function isMallOffer(v: unknown): v is MallOffer {
  return record(v) && isPointsId(v.id) && typeof v.category === 'string' && typeof v.title === 'string'
    && price(v.price) && version(v.version) && units(v.available) && typeof v.listed === 'boolean' && !('bodyText' in v);
}
export function isMallInventory(v: unknown): v is MallInventory {
  return record(v) && isMallOffer(v.offer) && units(v.capacity) && units(v.reserved) && units(v.sold)
    && v.offer.available + v.reserved + v.sold === v.capacity;
}
export function isMallQuote(v: unknown): v is MallQuote {
  return record(v) && isPointsId(v.requestId) && isMallOffer(v.offer) && v.offer.listed && isPointsId(v.programId)
    && isPointsAmount(v.balance) && v.quantity === 1 && typeof v.eligible === 'boolean'
    && (!v.eligible || (v.offer.available > 0 && (v.balance.length > v.offer.price.length
      || (v.balance.length === v.offer.price.length && v.balance >= v.offer.price))));
}
export function isMallOrder(v: unknown): v is MallOrder {
  return record(v) && isPointsId(v.id) && isPointsId(v.skuId) && isPointsId(v.programId) && typeof v.title === 'string'
    && price(v.price) && version(v.version) && typeof v.createdAtUtc === 'string' && Number.isFinite(Date.parse(v.createdAtUtc))
    && typeof v.status === 'string' && [...appealStates, 'Pending', 'Cancelling', 'Cancelled', 'Granted', 'Unread', 'Refunding', 'Refunded', 'Completed', 'Declined'].includes(v.status) && !('bodyText' in v);
}
