/** 积分在传输和展示期间保留十进制字符串，禁止通过浮点数中转。 */
export interface PointsProgram {
  id: string; productCode: string; status: 'Active' | 'Draft' | 'Paused' | 'Clearing' | 'Archived';
  budgetLimit: string; reserved: string; issued: string; validDays: number; version: number; createdById: string;
}

export interface PointsReview {
  id: string; requestId: string; userId: string; operationKind: 'Grant' | 'Checkin' | 'Login' | 'Workflow' | 'Learning' | 'Activation' | 'Reverse' | 'Repair';
  originalId: string | null; amount: string; reason: string; createdById: string;
}

export interface PointsWallet {
  programId: string; productCode: string; available: string; pending: string; frozen: string; debt: string; blocked: boolean; version: number;
}

export interface PointsEntry {
  sequenceNo: string; entryKind: string; availableDelta: string; pendingDelta: string; frozenDelta: string; expiredAmount: string; debtDelta: string; createdAtUtc: string;
}

export interface PointsBatch { id: string; remaining: string; expiresAtUtc: string }
export interface HistoricalWallet { programId: string; createdAtUtc: string }

export function isHistoricalWallet(v: unknown): v is HistoricalWallet {
  return record(v) && isPointsId(v.programId) && typeof v.createdAtUtc === 'string'
    && Number.isFinite(Date.parse(v.createdAtUtc));
}

export function isPointsId(value: unknown): value is string {
  return typeof value === 'string' && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value);
}

function record(value: unknown): value is Record<string, unknown> {
  return value !== null && typeof value === 'object' && !Array.isArray(value);
}

export function isPointsAmount(value: unknown): value is string {
  return typeof value === 'string' && /^(0|[1-9][0-9]{0,18})$/.test(value)
    && (value.length < 19 || value <= '9223372036854775807');
}

function delta(value: unknown): boolean {
  return typeof value === 'string' && value !== '-0' && isPointsAmount(value.startsWith('-') ? value.slice(1) : value);
}

export function isPointsProgram(v: unknown): v is PointsProgram {
  return record(v) && isPointsId(v.id) && isPointsId(v.createdById) && typeof v.productCode === 'string'
    && typeof v.status === 'string' && ['Active', 'Draft', 'Paused', 'Clearing', 'Archived'].includes(v.status)
    && isPointsAmount(v.budgetLimit) && isPointsAmount(v.reserved) && isPointsAmount(v.issued)
    && Number.isSafeInteger(v.validDays) && Number.isSafeInteger(v.version);
}

export function isPointsReview(v: unknown): v is PointsReview {
  return record(v) && isPointsId(v.id) && isPointsId(v.userId) && isPointsId(v.requestId) && isPointsId(v.createdById)
    && (v.originalId === null || isPointsId(v.originalId)) && typeof v.reason === 'string' && isPointsAmount(v.amount)
    && typeof v.operationKind === 'string' && ['Grant', 'Checkin', 'Login', 'Workflow', 'Learning', 'Activation', 'Reverse', 'Repair'].includes(v.operationKind);
}

export function isPointsWallet(v: unknown): v is PointsWallet {
  return record(v) && isPointsId(v.programId) && typeof v.productCode === 'string' && typeof v.blocked === 'boolean'
    && isPointsAmount(v.available) && isPointsAmount(v.pending) && isPointsAmount(v.frozen) && isPointsAmount(v.debt) && Number.isSafeInteger(v.version);
}

export function isPointsEntry(v: unknown): v is PointsEntry {
  return record(v) && isPointsAmount(v.sequenceNo) && typeof v.entryKind === 'string'
    && delta(v.availableDelta) && delta(v.pendingDelta) && delta(v.frozenDelta) && delta(v.debtDelta) && isPointsAmount(v.expiredAmount)
    && typeof v.createdAtUtc === 'string'
    && Number.isFinite(Date.parse(v.createdAtUtc));
}

export function isPointsBatch(v: unknown): v is PointsBatch {
  return record(v) && isPointsId(v.id) && isPointsAmount(v.remaining)
    && typeof v.expiresAtUtc === 'string' && Number.isFinite(Date.parse(v.expiresAtUtc));
}

export function pointsList<T>(value: unknown, validate: (item: unknown) => item is T): T[] {
  if (!Array.isArray(value) || !value.every(validate)) throw new TypeError('points.response.invalid');
  return value;
}
