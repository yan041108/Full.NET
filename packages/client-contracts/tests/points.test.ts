import { describe, expect, it } from 'vitest';
import { isPointsAmount, isPointsEntry, isPointsWallet, pointsList } from '../src/points.js';

describe('points contracts', () => {
  it('keeps integral values without numeric coercion', () => {
    expect(isPointsAmount('9223372036854775807')).toBe(true);
    for (const value of ['9223372036854775808', -1, '01', '1.0', null, '0x2']) expect(isPointsAmount(value)).toBe(false);
  });

  it('冻结余额和变动量使用不同的符号约束，过期额不能为负数', () => {
    const wallet = { programId: '019bc2b1-2a40-7cc3-8992-a80de51bf296', productCode: 'alpha',
      available: '1200', frozen: '600', debt: '500', pending: '0', version: 4, blocked: false };
    expect(isPointsWallet(wallet)).toBe(true);
    const row = { sequenceNo: '2', entryKind: 'Released', availableDelta: '100', frozenDelta: '-600',
      pendingDelta: '0', debtDelta: '0', expiredAmount: '500', createdAtUtc: '2026-12-30T00:00:00Z' };
    expect(isPointsEntry(row)).toBe(true);
    for (const value of [undefined, -1, '01', '-0', '9223372036854775808']) {
      expect(isPointsWallet({ ...wallet, frozen: value })).toBe(false);
      expect(isPointsEntry({ ...row, frozenDelta: value })).toBe(false);
    }
    expect(isPointsEntry({ ...row, expiredAmount: '-1' })).toBe(false);
    expect(isPointsWallet({ ...wallet, debt: '-1' })).toBe(false);
    expect(isPointsWallet({ ...wallet, debt: 500 })).toBe(false);
    expect(isPointsEntry({ ...row, debtDelta: '-300' })).toBe(true);
    expect(isPointsEntry({ ...row, debtDelta: -300 })).toBe(false);
    expect(isPointsWallet({ ...wallet, frozen: '-600' })).toBe(false);
  });

  it('rejects malformed wallets and entries before rendering', () => {
    expect(isPointsWallet({ available: '0' })).toBe(false);
    expect(() => pointsList([{ sequenceNo: 1 }], isPointsEntry)).toThrow();
    expect(isPointsEntry({ sequenceNo: '1', entryKind: 'Expire', availableDelta: '-100',
      pendingDelta: '0', frozenDelta: '0', debtDelta: '0', expiredAmount: '100', createdAtUtc: '2026-12-30T00:00:00Z' })).toBe(true);
  });
});
