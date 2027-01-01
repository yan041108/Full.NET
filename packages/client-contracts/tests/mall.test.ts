import { expect, it } from 'vitest';
import { isMallAppeal, isMallInspection, isMallInventory, isMallOffer, isMallOrder, isMallQuote } from '../src/mall.js';

const id = '019bc2b1-2a40-7cc3-8992-a80de51bf296';
const offer = { id, category: '入门', title: '示例', price: '9007199254740993', available: 1, listed: true, version: 1 };

it('保留大整数价格，单件报价不可超出余额或库存', () => {
  const q = { requestId: id, programId: id, offer, balance: offer.price, quantity: 1, eligible: true };
  expect(isMallQuote(q)).toBe(true);
  for (const patch of [{ quantity: 0 }, { quantity: 2 }, { balance: '9007199254740992' }, { offer: { ...offer, available: 0 } }])
    expect(isMallQuote({ ...q, ...patch })).toBe(false);
});

it('库存必须与核销和预占吻合，目录不含正文', () => {
  expect(isMallInventory({ offer, capacity: 3, sold: 1, reserved: 1 })).toBe(true);
  expect(isMallInventory({ offer, capacity: 2, sold: 1, reserved: 1 })).toBe(false);
  expect(isMallOffer({ ...offer, bodyText: '正文' })).toBe(false);
});

it('申诉裁决需有依据，禁止返回审核账号和付费正文', () => {
  const row = { id, orderId: id, title: '读物', price: '40', reason: '内容不完整', reviewNote: '',
    status: 'Appealed', createdAtUtc: '2026-12-30T00:00:00Z' };
  expect(isMallAppeal(row)).toBe(true);
  for (const status of ['AppealDenied', 'AppealRefunding', 'AppealRefunded']) {
    expect(isMallAppeal({ ...row, status })).toBe(false);
    expect(isMallAppeal({ ...row, status, reviewNote: '已核实' })).toBe(true);
  }
  for (const patch of [{ reviewerId: id }, { userId: id }, { bodyText: '正文' }, { reason: ' ' }])
    expect(isMallAppeal({ ...row, ...patch })).toBe(false);
});

it('核查记录按序号倒排，拒绝未知状态和终态重投', () => {
  const order = { ...offer, skuId: id, programId: id, createdAtUtc: '2026-12-30T00:00:00Z', status: 'Granted' };
  const state = { order, pointsStatus: 'Consumed', decision: 'Retry', retryAfterUtc: order.createdAtUtc, history: [] };
  const step = { actorId: id, attemptNo: 1, createdAtUtc: order.createdAtUtc, orderStatus: 'Granted', pointsStatus: 'Consumed', reason: '核对原件' };
  expect(isMallInspection(state)).toBe(true);
  expect(isMallInspection({ ...state, history: [{ ...step, attemptNo: 2 }, step] })).toBe(true);
  for (const patch of [{ history: [step, step] }, { pointsStatus: 'Unknown' }, { pointsStatus: 'Mismatch' },
    { order: { ...order, status: 'Completed' } }, { decision: 'Force' }])
    expect(isMallInspection({ ...state, ...patch })).toBe(false);
});

it('订单只接受已知状态和正确成交金额', () => {
  const order = { ...offer, skuId: id, programId: id, createdAtUtc: '2026-12-30T00:00:00Z', status: 'Completed' };
  expect(isMallOrder(order)).toBe(true);
  for (const status of ['Cancelling', 'Cancelled', 'Unread', 'Refunding', 'Refunded'])
    expect(isMallOrder({ ...order, status })).toBe(true);
  expect(isMallOrder({ ...order, status: 'Success' })).toBe(false);
  expect(isMallOrder({ ...order, price: 100 })).toBe(false);
});
