import { isPointsAmount, isPointsId } from './points.js';

export const promoterStates = ['Pending', 'Approved', 'Rejected', 'Paused', 'Revoked'] as const;
export type PromoterState = typeof promoterStates[number];
export interface PromoterApplication {
  id: string;
  userId: string;
  termsVersion: number;
  status: PromoterState;
  version: number;
  createdAtUtc: string;
}
interface PromoterAction {
  version: number;
  status: PromoterState;
  note: string;
  createdAtUtc: string;
}
export interface MyPromoterApplication {
  terms: { version: number; text: string } | null;
  application: PromoterApplication | null;
  history: PromoterAction[];
  requestId: string | null;
}
const record = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v);
const positive = (v: unknown) => typeof v === 'number' && Number.isInteger(v) && v > 0 && v <= 2147483647;
const date = (v: unknown): v is string => typeof v === 'string' && Number.isFinite(Date.parse(v));
const state = (v: unknown) => promoterStates.some(status => status === v);

export function isPromoterApplication(v: unknown): v is PromoterApplication {
  return record(v) && isPointsId(v.id) && isPointsId(v.userId) && positive(v.termsVersion)
    && state(v.status) && positive(v.version) && date(v.createdAtUtc);
}

export function isMyPromoterApplication(v: unknown): v is MyPromoterApplication {
  return record(v) && (v.application === null || isPromoterApplication(v.application))
    && (v.terms === null || (record(v.terms) && positive(v.terms.version) && typeof v.terms.text === 'string'))
    && (v.requestId === null || (v.terms !== null && isPointsId(v.requestId)))
    && Array.isArray(v.history) && v.history.length <= 20 && v.history.every(row => record(row)
      && positive(row.version) && state(row.status) && typeof row.note === 'string' && date(row.createdAtUtc));
}

export interface MyReferralLink {
  id: string;
  channelNo: number;
  version: number;
  status: 'Active' | 'Revoked' | 'Expired' | 'Unavailable';
  shareUrl: string | null;
  expiresAtUtc: string;
}

export interface ReferralLinkPage {
  items: MyReferralLink[];
  requestId: string | null;
}

export function isReferralLink(v: unknown): v is MyReferralLink {
  return record(v) && isPointsId(v.id) && typeof v.channelNo === 'number' && positive(v.channelNo)
    && v.channelNo <= 10 && positive(v.version) && date(v.expiresAtUtc)
    && (v.status === 'Active'
      ? typeof v.shareUrl === 'string' && /^https:\/\/[^?#\s]+#referralCode=[a-f0-9]{32}&product=[a-z0-9-]{1,48}$/u.test(v.shareUrl)
      : (v.status === 'Revoked' || v.status === 'Expired' || v.status === 'Unavailable') && v.shareUrl === null);
}

export function isReferralLinkPage(v: unknown): v is ReferralLinkPage {
  return record(v) && (v.requestId === null || isPointsId(v.requestId))
    && Array.isArray(v.items) && v.items.length <= 10 && v.items.every(isReferralLink)
    && new Set(v.items.map(row => row.channelNo)).size === v.items.length;
}

export interface ReferralPreviewRequest {
  productCode: string;
  code: string;
}

/** 只读取框架生成的片段格式。打开页面不提交归属或修改注册状态。 */
export function readReferralFragment(fragment: string): ReferralPreviewRequest | null {
  const value = /^#referralCode=([a-f0-9]{32})&product=([a-z0-9-]{1,48})$/u.exec(fragment);
  return value ? { code: value[1]!, productCode: value[2]! } : null;
}

export function isReferralPreview(v: unknown): v is { channelNo: number } {
  return record(v) && typeof v.channelNo === 'number' && positive(v.channelNo) && v.channelNo <= 10;
}

export interface ReferralSourceReceipt {
  reference: string;
  expiresAtUtc: string;
}

export const referralBudgetStates = ['Pending', 'Reserved', 'NoQuota', 'NoBudget', 'Unavailable', 'Settled', 'Released', 'Conflict'] as const;
export type ReferralBudgetState = typeof referralBudgetStates[number];

export interface ReferralBudgetDetail {
  id: string;
  programId: string;
  campaignId: string;
  status: ReferralBudgetState;
  inviterPoints: string;
  recipientPoints: string;
  holdUntilUtc: string;
}

function referralBudgetState(v: unknown): v is ReferralBudgetState {
  return referralBudgetStates.some(status => status === v);
}

export function isReferralBudgetDetail(v: unknown): v is ReferralBudgetDetail {
  return record(v) && isPointsId(v.id) && isPointsId(v.programId) && isPointsId(v.campaignId)
    && referralBudgetState(v.status) && isPointsAmount(v.inviterPoints) && v.inviterPoints !== '0'
    && Number(v.inviterPoints) <= 100 && isPointsAmount(v.recipientPoints) && v.recipientPoints !== '0'
    && Number(v.recipientPoints) <= 30 && date(v.holdUntilUtc);
}

export type ReferralPeriod = 7 | 30;

interface ReferralChannelItem {
  channelNo: number;
  captured: string;
  attributed: string;
  requested: string;
}

export interface ReferralChannelSummary {
  fromUtc: string;
  untilUtc: string;
  items: ReferralChannelItem[];
}

export function isReferralChannelSummary(value: unknown): value is ReferralChannelSummary {
  return record(value) && typeof value.fromUtc === 'string' && typeof value.untilUtc === 'string'
    && Date.parse(value.fromUtc) < Date.parse(value.untilUtc) && Array.isArray(value.items) && value.items.length === 10
    && value.items.every((row, index) => record(row) && row.channelNo === index + 1
      && isPointsAmount(row.captured) && isPointsAmount(row.attributed) && isPointsAmount(row.requested));
}

const referralObservationStatuses = ['AwaitingEvidence', 'Observing', 'Grace', 'PendingVerification', 'Qualified', 'NotQualified'] as const;
const referralMilestones = ['FirstActivation', 'ContactVerified', 'BasicSetup', 'CoreTask', 'AdvancedTask', 'ActiveDay'] as const;

export interface ReferralObservationDetail {
  bindingId: string;
  status: typeof referralObservationStatuses[number];
  fromUtc: string;
  observeUntilUtc: string;
  graceUntilUtc: string;
  verifiedAtUtc: string | null;
  milestones: (typeof referralMilestones[number])[];
  activeDays: number;
  inviterCandidatePoints: string;
  recipientCandidatePoints: string;
  reviewStatus: "Pending" | "Approved" | "Rejected" | null;
  installments: { inviterIssued: string; recipientIssued: string } | null;
  settlement: {
    inviterIssued: string;
    recipientIssued: string;
    inviterReleased: string;
    recipientReleased: string;
    settledAtUtc: string;
  } | null;
}

export function isReferralObservationDetail(value: unknown): value is ReferralObservationDetail {
  if (!record(value) || !isPointsId(value.bindingId) || !referralObservationStatuses.some(status => status === value.status)
    || typeof value.fromUtc !== 'string' || typeof value.observeUntilUtc !== 'string' || typeof value.graceUntilUtc !== 'string')
    return false;
  const from = Date.parse(value.fromUtc);
  const observe = Date.parse(value.observeUntilUtc);
  const grace = Date.parse(value.graceUntilUtc);
  const complete = value.status === 'Qualified' || value.status === 'NotQualified';
  const installments = value.installments;
  if (installments !== null && (!record(installments)
    || !isPointsAmount(installments.inviterIssued) || Number(installments.inviterIssued) > 100
    || !isPointsAmount(installments.recipientIssued) || Number(installments.recipientIssued) > 30)) return false;
  const inviterBase = installments === null ? 0 : Number(installments.inviterIssued);
  const recipientBase = installments === null ? 0 : Number(installments.recipientIssued);
  return from < observe && observe < grace
    && (complete ? typeof value.verifiedAtUtc === 'string' && Date.parse(value.verifiedAtUtc) >= grace : value.verifiedAtUtc === null)
    && typeof value.activeDays === 'number' && Number.isInteger(value.activeDays) && value.activeDays >= 0 && value.activeDays <= 8
    && Array.isArray(value.milestones) && value.milestones.length <= referralMilestones.length
    && value.milestones.every(kind => referralMilestones.some(allowed => allowed === kind))
    && new Set(value.milestones).size === value.milestones.length
    && isPointsAmount(value.inviterCandidatePoints) && Number(value.inviterCandidatePoints) <= 100
    && isPointsAmount(value.recipientCandidatePoints) && Number(value.recipientCandidatePoints) <= 30
    && (value.reviewStatus === null || ['Pending', 'Approved', 'Rejected'].some(status => status === value.reviewStatus))
    && (value.settlement === null || (complete && value.reviewStatus !== 'Pending' && typeof value.verifiedAtUtc === 'string'
      && isReferralSettlement(value.settlement,
        String(Math.max(inviterBase, value.reviewStatus === 'Rejected' ? 0 : Number(value.inviterCandidatePoints))),
        String(Math.max(recipientBase, value.reviewStatus === 'Rejected' ? 0 : Number(value.recipientCandidatePoints))), value.verifiedAtUtc)));
}

function isReferralSettlement(value: unknown, inviter: string, recipient: string, verifiedAtUtc: string): boolean {
  if (!record(value) || value.inviterIssued !== inviter || value.recipientIssued !== recipient
    || !isPointsAmount(value.inviterReleased) || !isPointsAmount(value.recipientReleased))
    return false;
  return Number(inviter) + Number(value.inviterReleased) <= 100
    && Number(recipient) + Number(value.recipientReleased) <= 30
    && typeof value.settledAtUtc === 'string' && Date.parse(value.settledAtUtc) >= Date.parse(verifiedAtUtc);
}

export interface ReferralReviewDetail {
  bindingId: string;
  status: 'Open' | 'Pending' | 'Overdue' | 'Approved' | 'Rejected' | 'Automatic';
  reviewDueAtUtc: string;
  reason: string | null;
  flaggedAtUtc: string | null;
  note: string | null;
  reviewedAtUtc: string | null;
}

export interface ReferralAppealDetail {
  id: string;
  bindingId: string;
  status: 'Pending' | 'Approved' | 'Rejected' | 'PendingBudget' | 'Paid' | 'NoDifference';
  appealUntilUtc: string;
  reason: string;
  createdAtUtc: string;
  note: string | null;
  reviewedAtUtc: string | null;
  inviterSupplement: number;
  recipientSupplement: number;
  paidAtUtc: string | null;
}

export interface ReferralAppealFundDetail {
  programId: string;
  campaignId: string;
  budgetLimit: string;
  issued: string;
  pendingCount: string;
  balanced: boolean;
}

const optionalDate = (value: unknown) => value === null || date(value);
const note = (value: unknown) => typeof value === 'string' && value.length > 0 && value.length <= 240;
const optionalNote = (value: unknown) => value === null || note(value);
const points = (value: unknown, maximum: number) => typeof value === 'number' && Number.isInteger(value) && value >= 0 && value <= maximum;

export function isReferralReviewDetail(value: unknown): value is ReferralReviewDetail {
  return record(value) && isPointsId(value.bindingId) && date(value.reviewDueAtUtc)
    && ['Open', 'Pending', 'Overdue', 'Approved', 'Rejected', 'Automatic'].some(status => status === value.status)
    && optionalNote(value.reason) && optionalNote(value.note)
    && optionalDate(value.flaggedAtUtc) && optionalDate(value.reviewedAtUtc);
}

export function isReferralAppealDetail(value: unknown): value is ReferralAppealDetail {
  return record(value) && isPointsId(value.id) && isPointsId(value.bindingId) && date(value.appealUntilUtc)
    && ['Pending', 'Approved', 'Rejected', 'PendingBudget', 'Paid', 'NoDifference'].some(status => status === value.status)
    && date(value.createdAtUtc) && Date.parse(value.createdAtUtc) < Date.parse(value.appealUntilUtc)
    && note(value.reason) && optionalNote(value.note) && optionalDate(value.reviewedAtUtc) && optionalDate(value.paidAtUtc)
    && points(value.inviterSupplement, 100) && points(value.recipientSupplement, 30)
    && (value.status === 'Paid' ? date(value.paidAtUtc) && (Number(value.inviterSupplement) + Number(value.recipientSupplement) > 0)
      : value.inviterSupplement === 0 && value.recipientSupplement === 0);
}

export function isReferralAppealFundDetail(value: unknown): value is ReferralAppealFundDetail {
  return record(value) && isPointsId(value.programId) && isPointsId(value.campaignId)
    && isPointsAmount(value.budgetLimit) && isPointsAmount(value.issued) && isPointsAmount(value.pendingCount)
    && typeof value.balanced === 'boolean';
}

export interface MyReferralAttribution {
  status: 'Unavailable' | 'Open' | 'WindowClosed' | 'Attributed';
  confirmedSources: number;
  channelNo: number | null;
  boundAtUtc: string | null;
  budgetStatus: ReferralBudgetState | 'NotOffered';
  bindingId: string | null;
}

export function isReferralSourceReference(value: unknown): value is string {
  return typeof value === 'string' && /^[a-f0-9]{40}$/u.test(value);
}

export function isReferralSourceReceipt(v: unknown): v is ReferralSourceReceipt {
  return record(v) && isReferralSourceReference(v.reference) && date(v.expiresAtUtc);
}

export function isReferralSourceConfirmation(v: unknown): v is { receivedAtUtc: string } {
  return record(v) && date(v.receivedAtUtc);
}

export function isMyReferralAttribution(v: unknown): v is MyReferralAttribution {
  if (!record(v) || typeof v.confirmedSources !== 'number' || !Number.isInteger(v.confirmedSources)
    || v.confirmedSources < 0 || v.confirmedSources > 32) return false;
  if (v.status === 'Attributed')
    return v.confirmedSources === 0 && typeof v.channelNo === 'number' && positive(v.channelNo)
      && v.channelNo <= 10 && date(v.boundAtUtc) && isPointsId(v.bindingId)
      && (v.budgetStatus === 'NotOffered' || referralBudgetState(v.budgetStatus));
  return (v.status === 'Open' || v.status === 'Unavailable' || v.status === 'WindowClosed')
    && (v.status === 'Open' || v.confirmedSources === 0) && v.channelNo === null && v.boundAtUtc === null
    && v.bindingId === null && v.budgetStatus === 'NotOffered';
}
