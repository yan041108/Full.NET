import { isPointsAmount, isPointsId } from './points.js';

export const physicalMallPath = '/api/v1/mall/physical';

export interface PhysicalWarehouse { id: string; code: string; regionCode: string; operatorId: string }
export interface PhysicalOffer {
  id: string; warehouseId: string; title: string; unitPrice: string; version: number;
  available: number; maxQuantity: number; listed: boolean;
}
export interface PhysicalQuote {
  requestId: string; offer: PhysicalOffer; programId: string; quantity: number; total: string; balance: string; eligible: boolean;
}
export interface PhysicalAddress { regionCode: string; recipient: string; phone: string; detail: string }
const orderStates = ['Pending', 'Charging', 'Ready', 'Cancelling', 'Cancelled', 'Declined', 'Completed'] as const;
export interface PhysicalOrder {
  id: string; skuId: string; warehouseId: string; programId: string; unitPrice: string; total: string;
  quantity: number; status: typeof orderStates[number]; createdAtUtc: string;
}
export interface PhysicalShipment {
  id: string; carrier: string; trackingNumber: string; status: 'Shipped' | 'Delivered'; units: number[]; shippedAtUtc: string;
}
export interface PhysicalSale {
  id: string; orderId: string; unitNumber: number; kind: 'Cancel' | 'Return'; status: 'Pending' | 'Approved' | 'Rejected' | 'Settled';
  disposition: 'Intercepted' | 'Resellable' | 'Damaged' | 'Rejected' | null; createdAtUtc: string;
}
export interface PhysicalStockAudit {
  skuId: string; capacity: number; reserved: number; sold: number; damaged: number; balanced: boolean;
  reservedFromOrders: number; soldFromOrders: number; damagedFromOrders: number;
}

const record = (v: unknown): v is Record<string, unknown> => v !== null && typeof v === 'object' && !Array.isArray(v);
const text = (v: unknown, length: number): v is string =>
  typeof v === 'string' && v.length > 0 && v.length <= length && v.trim() === v;
const count = (v: unknown, low: number, high: number): v is number =>
  typeof v === 'number' && Number.isSafeInteger(v) && v >= low && v <= high;
const date = (v: unknown) => typeof v === 'string' && Number.isFinite(Date.parse(v));
const price = (v: unknown) => isPointsAmount(v) && v !== '0';
const privateFields = ['address', 'ciphertext', 'recipient', 'detail', 'phone'];
const noAddress = (v: Record<string, unknown>) => privateFields.every(key => !(key in v));

export const isPhysicalRegion = (value: unknown): value is string =>
  typeof value === 'string' && /^[A-Z0-9-]{1,24}$/.test(value);
export const isPhysicalWarehouse = (v: unknown): v is PhysicalWarehouse =>
  record(v) && isPointsId(v.id) && isPhysicalRegion(v.code) && isPhysicalRegion(v.regionCode) && isPointsId(v.operatorId);
export const isPhysicalOffer = (v: unknown): v is PhysicalOffer =>
  record(v) && isPointsId(v.id) && isPointsId(v.warehouseId) && text(v.title, 100) && price(v.unitPrice)
  && count(v.version, 1, 2147483647) && count(v.available, 0, 1000000000) && count(v.maxQuantity, 1, 20)
  && typeof v.listed === 'boolean' && noAddress(v);
export const isPhysicalQuote = (v: unknown): v is PhysicalQuote =>
  record(v) && isPointsId(v.requestId) && isPointsId(v.programId) && isPhysicalOffer(v.offer) && v.offer.listed
  && count(v.quantity, 1, v.offer.maxQuantity) && price(v.total) && isPointsAmount(v.balance) && typeof v.eligible === 'boolean'
  && (!v.eligible || (v.offer.available >= v.quantity && typeof v.total === 'string'
    && (v.balance.length > v.total.length || v.balance.length === v.total.length && v.balance >= v.total))) && noAddress(v);
export const isPhysicalAddress = (v: unknown): v is PhysicalAddress =>
  record(v) && isPhysicalRegion(v.regionCode) && text(v.recipient, 60) && text(v.phone, 24) && text(v.detail, 220);
export const isPhysicalOrder = (v: unknown): v is PhysicalOrder =>
  record(v) && isPointsId(v.id) && isPointsId(v.skuId) && isPointsId(v.warehouseId) && isPointsId(v.programId)
  && count(v.quantity, 1, 20) && price(v.unitPrice) && price(v.total) && date(v.createdAtUtc)
  && orderStates.some(state => state === v.status) && noAddress(v);
export const isPhysicalShipment = (v: unknown): v is PhysicalShipment =>
  record(v) && isPointsId(v.id) && isPhysicalRegion(v.carrier) && text(v.trackingNumber, 64)
  && Array.isArray(v.units) && v.units.length >= 1 && v.units.length <= 20
  && v.units.every((unit, index, all) => count(unit, 1, 20) && (index === 0 || all[index - 1] < unit))
  && (v.status === 'Shipped' || v.status === 'Delivered') && date(v.shippedAtUtc) && noAddress(v);
export const isPhysicalSale = (v: unknown): v is PhysicalSale =>
  record(v) && isPointsId(v.id) && isPointsId(v.orderId) && count(v.unitNumber, 1, 20)
  && (v.kind === 'Cancel' || v.kind === 'Return') && date(v.createdAtUtc) && noAddress(v)
  && (v.status === 'Pending' ? v.disposition === null : v.status === 'Rejected' ? v.disposition === 'Rejected'
    : (v.status === 'Approved' || v.status === 'Settled')
      && (v.kind === 'Cancel' ? v.disposition === 'Intercepted' : v.disposition === 'Resellable' || v.disposition === 'Damaged'));
export const isPhysicalStockAudit = (v: unknown): v is PhysicalStockAudit =>
  record(v) && isPointsId(v.skuId) && count(v.capacity, 0, 1000000000) && count(v.reserved, 0, v.capacity)
  && count(v.sold, 0, v.capacity) && count(v.damaged, 0, v.capacity)
  && count(v.reservedFromOrders, 0, Number.MAX_SAFE_INTEGER) && count(v.soldFromOrders, 0, Number.MAX_SAFE_INTEGER)
  && count(v.damagedFromOrders, 0, Number.MAX_SAFE_INTEGER) && typeof v.balanced === 'boolean'
  && v.balanced === (v.reserved === v.reservedFromOrders && v.sold === v.soldFromOrders && v.damaged === v.damagedFromOrders);
