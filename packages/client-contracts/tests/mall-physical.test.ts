import { describe, expect, it } from 'vitest';
import { isPhysicalOrder, isPhysicalSale, isPhysicalShipment } from '../src/mall-physical.js';

const id = '01945af8-ff96-7db5-8de9-8f33c222bb26';
const date = '2027-01-01T01:00:00Z';

describe('实物商城客户端契约', () => {
  it('保留十进制总额，拒绝在订单响应中混入收件地址', () => {
    const order = { id, skuId: id, warehouseId: id, programId: id, unitPrice: '9007199254740993',
      total: '18014398509481986', quantity: 2, status: 'Ready', createdAtUtc: date };
    expect(isPhysicalOrder(order)).toBe(true);
    expect(isPhysicalOrder({ ...order, address: { phone: 'fixture' } })).toBe(false);
    expect(isPhysicalOrder({ ...order, total: Number(order.total) })).toBe(false);
  });

  it('使用固定件序号，并校验拦截与已出库退件的不同结论', () => {
    const shipment = { id, carrier: 'POST', trackingNumber: 'EXAMPLE', status: 'Shipped', units: [1, 3], shippedAtUtc: date };
    const sale = { id, orderId: id, unitNumber: 3, kind: 'Cancel', status: 'Settled', disposition: 'Intercepted', createdAtUtc: date };
    expect(isPhysicalShipment(shipment)).toBe(true);
    expect(isPhysicalShipment({ ...shipment, units: [2, 2] })).toBe(false);
    expect(isPhysicalSale(sale)).toBe(true);
    expect(isPhysicalSale({ ...sale, disposition: 'Damaged' })).toBe(false);
    expect(isPhysicalSale({ ...sale, kind: 'Return', disposition: 'Damaged' })).toBe(true);
  });
});
