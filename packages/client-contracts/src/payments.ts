export interface PaymentMerchantConfigListItem {
  id: string;
  tenantId: string | null;
  name: string;
  channelKey: string;
  maskedAppId: string;
  maskedMerchantId: string;
  maskedCertificateSerialNo: string;
  maskedNotifyUrl: string;
  maskedReturnUrl: string;
  hasApiV3Key: boolean;
  hasPrivateKey: boolean;
  isDefault: boolean;
  isEnabled: boolean;
  createdAtUtc: string;
  updatedAtUtc: string | null;
  version: number;
}

export interface PaymentMerchantConfig {
  id: string;
  tenantId: string | null;
  name: string;
  channelKey: string;
  appId: string;
  merchantId: string;
  certificateSerialNo: string;
  notifyUrl: string;
  returnUrl: string;
  hasApiV3Key: boolean;
  hasPrivateKey: boolean;
  isDefault: boolean;
  isEnabled: boolean;
  createdAtUtc: string;
  updatedAtUtc: string | null;
  version: number;
}

export interface PaymentMerchantConfigPage {
  items: PaymentMerchantConfigListItem[];
  page: number;
  pageSize: number;
  total: number;
}

export interface CreatePaymentMerchantConfigRequest {
  tenantId?: string | null;
  name: string;
  channelKey: string;
  appId: string;
  merchantId: string;
  certificateSerialNo: string;
  notifyUrl: string;
  returnUrl: string;
  apiV3Key?: string | null;
  privateKeyPem?: string | null;
  isDefault: boolean;
  isEnabled: boolean;
}

export interface UpdatePaymentMerchantConfigRequest {
  name: string;
  channelKey: string;
  appId: string;
  merchantId: string;
  certificateSerialNo: string;
  notifyUrl: string;
  returnUrl: string;
  apiV3Key?: string | null;
  clearApiV3Key: boolean;
  privateKeyPem?: string | null;
  clearPrivateKey: boolean;
  isDefault: boolean;
  isEnabled: boolean;
  version: number;
}

export interface PaymentOrderListItem {
  id: string;
  tenantId: string;
  merchantConfigId: string;
  channelKey: string;
  outTradeNo: string;
  tradeStateKey: string;
  amountMinor: string;
  currency: string;
  subject: string;
  description: string | null;
  codeUrl: string | null;
  providerTransactionId: string | null;
  failMessage: string | null;
  createdAtUtc: string;
  updatedAtUtc: string | null;
  paidAtUtc: string | null;
  version: number;
}

export interface PaymentOrder {
  id: string;
  tenantId: string;
  merchantConfigId: string;
  channelKey: string;
  outTradeNo: string;
  tradeStateKey: string;
  amountMinor: string;
  currency: string;
  subject: string;
  description: string | null;
  codeUrl: string | null;
  providerTransactionId: string | null;
  failMessage: string | null;
  createdAtUtc: string;
  updatedAtUtc: string | null;
  paidAtUtc: string | null;
  version: number;
}

export interface PaymentOrderPage {
  items: PaymentOrderListItem[];
  page: number;
  pageSize: number;
  total: number;
}

export interface CreatePaymentOrderRequest {
  /** 一次创建固定一个身份，响应丢失后的重试必须复用。 */
  idempotencyKey: string;
  tenantId: string;
  merchantConfigId?: string | null;
  channelKey?: string | null;
  amountMinor: string;
  currency: string;
  subject: string;
  description?: string | null;
}

export interface PaymentMerchantConfigListQuery {
  page?: number;
  pageSize?: number;
  tenantId?: string;
  channelKey?: string;
  nameContains?: string;
  isEnabled?: boolean;
}

export interface PaymentOrderListQuery {
  page?: number;
  pageSize?: number;
  tenantId?: string;
  tradeStateKey?: string;
  outTradeNoContains?: string;
  fromUtc?: string;
  toUtc?: string;
}

export interface PaymentRefundListItem {
  id: string;
  tenantId: string;
  orderId: string;
  outTradeNo: string;
  outRefundNo: string;
  refundStateKey: string;
  amountMinor: string;
  currency: string;
  reason: string;
  providerRefundId: string | null;
  failMessage: string | null;
  createdAtUtc: string;
  updatedAtUtc: string | null;
  completedAtUtc: string | null;
  version: number;
}

export interface PaymentRefund {
  id: string;
  tenantId: string;
  orderId: string;
  merchantConfigId: string;
  outTradeNo: string;
  outRefundNo: string;
  refundStateKey: string;
  amountMinor: string;
  currency: string;
  reason: string;
  providerRefundId: string | null;
  failMessage: string | null;
  createdAtUtc: string;
  updatedAtUtc: string | null;
  completedAtUtc: string | null;
  version: number;
}

export interface PaymentRefundPage {
  items: PaymentRefundListItem[];
  page: number;
  pageSize: number;
  total: number;
}

export interface CreatePaymentRefundRequest {
  amountMinor?: string | null;
  reason: string;
  requestId?: string;
}

export interface PaymentRefundTotals {
  orderId: string;
  orderAmountMinor: string;
  currency: string;
  version: number;
  succeededMinor: string;
  inFlightMinor: string;
}

export function isPaymentRefundTotals(value: unknown): value is PaymentRefundTotals {
  return isRecord(value) && isGuid(value.orderId) && typeof value.currency === 'string'
    && typeof value.version === 'number' && Number.isSafeInteger(value.version) && value.version > 0
    && isPaymentMinorUnits(value.orderAmountMinor) && isPaymentMinorUnits(value.succeededMinor) && isPaymentMinorUnits(value.inFlightMinor)
    && BigInt(value.succeededMinor) + BigInt(value.inFlightMinor) <= BigInt(value.orderAmountMinor);
}

export interface PaymentRefundListQuery {
  page?: number;
  pageSize?: number;
  tenantId?: string;
  orderId?: string;
  refundStateKey?: string;
}

// 金额线格式先验证规范十进制和 Int64 上界，不能把 JSON 数字或指数静默转为金额。
function isPaymentMinorUnits(value: unknown): value is string {
  return typeof value === 'string' && /^[1-9][0-9]{0,18}$/.test(value) && BigInt(value) <= 9223372036854775807n;
}

const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

function isGuid(value: unknown): value is string {
  return typeof value === 'string' && guidPattern.test(value);
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

export function isPaymentMerchantConfigListItem(value: unknown): value is PaymentMerchantConfigListItem {
  return isRecord(value)
    && isGuid(value.id)
    && (value.tenantId === null || isGuid(value.tenantId))
    && typeof value.name === 'string'
    && typeof value.channelKey === 'string'
    && typeof value.isDefault === 'boolean'
    && typeof value.isEnabled === 'boolean'
    && typeof value.version === 'number';
}

export function isPaymentMerchantConfig(value: unknown): value is PaymentMerchantConfig {
  return isRecord(value)
    && isGuid(value.id)
    && (value.tenantId === null || isGuid(value.tenantId))
    && typeof value.name === 'string'
    && typeof value.channelKey === 'string'
    && typeof value.appId === 'string'
    && typeof value.version === 'number';
}

export function isPaymentMerchantConfigPage(value: unknown): value is PaymentMerchantConfigPage {
  return isRecord(value)
    && Array.isArray(value.items)
    && value.items.every(isPaymentMerchantConfigListItem)
    && typeof value.page === 'number'
    && typeof value.pageSize === 'number'
    && typeof value.total === 'number';
}

export function isPaymentOrderListItem(value: unknown): value is PaymentOrderListItem {
  return isRecord(value)
    && isGuid(value.id)
    && isGuid(value.tenantId)
    && isGuid(value.merchantConfigId)
    && typeof value.outTradeNo === 'string'
    && typeof value.tradeStateKey === 'string'
    && isPaymentMinorUnits(value.amountMinor);
}

export function isPaymentOrder(value: unknown): value is PaymentOrder {
  return isRecord(value)
    && isGuid(value.id)
    && isGuid(value.tenantId)
    && typeof value.outTradeNo === 'string'
    && typeof value.tradeStateKey === 'string'
    && isPaymentMinorUnits(value.amountMinor);
}

export function isPaymentOrderPage(value: unknown): value is PaymentOrderPage {
  return isRecord(value)
    && Array.isArray(value.items)
    && value.items.every(isPaymentOrderListItem)
    && typeof value.page === 'number'
    && typeof value.pageSize === 'number'
    && typeof value.total === 'number';
}

export function isPaymentRefundListItem(value: unknown): value is PaymentRefundListItem {
  return isRecord(value)
    && isGuid(value.id)
    && isGuid(value.tenantId)
    && isGuid(value.orderId)
    && typeof value.outRefundNo === 'string'
    && typeof value.refundStateKey === 'string'
    && isPaymentMinorUnits(value.amountMinor);
}

export function isPaymentRefund(value: unknown): value is PaymentRefund {
  return isRecord(value)
    && isGuid(value.id)
    && isGuid(value.orderId)
    && typeof value.outRefundNo === 'string'
    && isPaymentMinorUnits(value.amountMinor);
}

export function isPaymentRefundPage(value: unknown): value is PaymentRefundPage {
  return isRecord(value)
    && Array.isArray(value.items)
    && value.items.every(isPaymentRefundListItem)
    && typeof value.page === 'number'
    && typeof value.pageSize === 'number'
    && typeof value.total === 'number';
}
