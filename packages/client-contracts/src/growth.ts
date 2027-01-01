import { isPointsAmount, isPointsId } from './points.js';

const states = ['Submitted', 'Pending', 'Approved', 'Rejected', 'NoBudget', 'Unavailable'] as const;
export const rewardStatuses = states;
export const rewardKinds = ['Checkin', 'Login', 'Workflow', 'Learning', 'Activation'] as const;
export type RewardKind = typeof rewardKinds[number];
export type RewardStatus = typeof states[number];
const decisions = ['Retry', 'Sync', 'Waiting', 'Aligned', 'Conflict', 'Historical'] as const;
type RecoveryAction = 'Retry' | 'Sync';

/** 本人历史只展示原活动日、原计划及核定结果。进入凭证尚未转为任务时没有原单标识和分值。 */
export interface MyRewardItem {
  rewardId?: string | null;
  programId: string;
  activityDate: number;
  amount?: string | null;
  status: RewardStatus | 'Queued' | 'ReviewRequired';
  ruleVersion?: number | null;
}

export interface MyRewardPage {
  productCode: string;
  kind: RewardKind;
  items: MyRewardItem[];
  nextBefore?: string | null;
}

function isMyReward(value: unknown, kind: RewardKind): value is MyRewardItem {
  if (!record(value) || !isPointsId(value.programId) || !dateKey(value.activityDate)) return false;
  const day = String(value.activityDate);
  const date = new Date(day.slice(0, 4) + '-' + day.slice(4, 6) + '-' + day.slice(6) + 'T00:00:00Z');
  if (!Number.isFinite(date.getTime()) || date.toISOString().slice(0, 10).replaceAll('-', '') !== day) return false;
  if (kind === 'Checkin' ? value.ruleVersion != null : !positive(value.ruleVersion)) return false;
  if (value.status === 'Queued') return kind === 'Login' && value.rewardId == null && value.amount == null;
  if (!isPointsId(value.rewardId) || !isPointsAmount(value.amount) || value.amount === '0') return false;
  if (!states.some(key => key === value.status) && !(kind === 'Activation' && value.status === 'ReviewRequired')) return false;
  if (kind === 'Learning') return value.amount === '3';
  if (kind === 'Activation') return value.amount === '50';
  return Number(value.amount) <= (kind === 'Checkin' ? 103 : 4);
}

export function isMyRewardPage(value: unknown, kind: RewardKind): value is MyRewardPage {
  if (!record(value) || value.kind !== kind || typeof value.productCode !== 'string'
    || !/^[a-z0-9-]{1,48}$/.test(value.productCode) || !Array.isArray(value.items)
    || value.items.length > (kind === 'Activation' ? 1 : 20)) return false;
  const positions = new Set<string>();
  let previous = Infinity;
  let position = '';
  for (const item of value.items) {
    if (!isMyReward(item, kind) || item.activityDate > previous) return false;
    previous = item.activityDate;
    position = item.activityDate + '.' + item.programId.toLowerCase().replaceAll('-', '');
    if (positions.has(position)) return false;
    positions.add(position);
  }
  return value.nextBefore == null || (value.items.length === 20 && value.nextBefore === position);
}

export const mergeCaseStates = ['Open', 'Retained', 'Escalated', 'Superseded'] as const;
export type MergeCaseStatus = typeof mergeCaseStates[number];

export interface MergeCaseRow {
  id: string; status: MergeCaseStatus; claimCount: number; createdAtUtc: string;
  reviewerId?: string | null; reviewedAtUtc?: string | null;
}
export interface MergeCasePage {
  productCode: string; status: MergeCaseStatus; items: MergeCaseRow[]; nextAfter?: string | null;
}
export interface CaseClaim {
  rewardId: string; programId: string; activityDate: number; status: RewardStatus;
  pointsStatus?: RewardStatus | null; aligned: boolean;
}
export interface MergeCaseCommand { action: 'Retain' | 'Escalate' }
export interface MergeCaseDetail {
  productCode: string; item: MergeCaseRow; claims: CaseClaim[]; action: MergeCaseCommand['action'] | 'Wait';
}

export function isMergeCaseRow(value: unknown): value is MergeCaseRow {
  if (!record(value) || !isPointsId(value.id) || !time(value.createdAtUtc)
    || !mergeCaseStates.some(x => x === value.status)
    || !Number.isInteger(value.claimCount) || Number(value.claimCount) < 2 || Number(value.claimCount) > 32) return false;
  return value.status === 'Open' || value.status === 'Superseded'
    ? value.reviewerId == null && value.reviewedAtUtc == null
    : isPointsId(value.reviewerId) && time(value.reviewedAtUtc);
}

function caseScope(value: unknown): value is Record<string, unknown> {
  return record(value) && typeof value.productCode === 'string' && /^[a-z0-9-]{1,48}$/.test(value.productCode);
}

export function isMergeCasePage(value: unknown): value is MergeCasePage {
  if (!caseScope(value) || !mergeCaseStates.some(x => x === value.status)
    || !Array.isArray(value.items) || value.items.length > 20
    || !value.items.every(x => isMergeCaseRow(x) && x.status === value.status)) return false;
  return new Set(value.items.map(x => x.id)).size === value.items.length
    && (value.nextAfter == null || (value.items.length === 20 && value.items[19].id === value.nextAfter));
}

function caseClaim(value: unknown): value is CaseClaim {
  return record(value) && isPointsId(value.rewardId) && isPointsId(value.programId) && dateKey(value.activityDate)
    && states.some(x => x === value.status) && typeof value.aligned === 'boolean'
    && (value.pointsStatus == null || states.some(x => x !== 'Submitted' && x === value.pointsStatus))
    && (!value.aligned || value.status === value.pointsStatus)
    && !('participantId' in value || 'userId' in value || 'sourceId' in value);
}

export function isMergeCaseDetail(value: unknown): value is MergeCaseDetail {
  if (!caseScope(value) || !isMergeCaseRow(value.item) || !Array.isArray(value.claims)
    || value.claims.length !== value.item.claimCount || !value.claims.every(caseClaim)
    || new Set(value.claims.map(x => x.rewardId)).size !== value.claims.length) return false;
  if (value.action === 'Wait') return true;
  if (value.item.status !== 'Open' || value.claims.some(x => !x.aligned || x.status === 'Pending' || x.status === 'Submitted')) return false;
  return value.action === (value.claims.filter(x => x.status === 'Approved').length > 1 ? 'Escalate' : 'Retain');
}

export interface RewardEntry {
  id: string; activityDate: number; amount: string; createdAtUtc: string;
}
export interface RecoveryRecord {
  attemptNo: number; actionCode: RecoveryAction; operatorId: string; createdAtUtc: string;
  previousStatus: RewardStatus; nextStatus: RewardStatus; grantId?: string | null;
}
export interface RewardPage {
  historical: boolean;
  programId: string; kind: RewardKind; status: RewardStatus; items: RewardEntry[]; nextAfter?: string | null;
}
export interface RewardInspection {
  programId: string; kind: RewardKind; reward: RewardEntry; status: RewardStatus;
  pointsStatus?: Exclude<RewardStatus, 'Submitted'> | null; grantId?: string | null;
  decision: typeof decisions[number]; attemptNo: number; historical: boolean;
  history: RecoveryRecord[]; nextBefore?: number | null;
}
export interface RecoveryCommand {
  programId: string; kind: RewardKind; expectedStatus: RewardStatus;
  expectedPointsStatus?: RewardInspection['pointsStatus']; attemptNo: number; action: RecoveryAction;
}
export interface RecoveryResult {
  rewardId: string; attemptNo: number; action: RecoveryAction; status: RewardStatus;
}

function rewardEntry(value: unknown): value is RewardEntry {
  return record(value) && isPointsId(value.id) && dateKey(value.activityDate)
    && isPointsAmount(value.amount) && time(value.createdAtUtc);
}
function rewardScope(value: Record<string, unknown>) {
  return typeof value.historical === 'boolean' && isPointsId(value.programId) && rewardKinds.some(kind => kind === value.kind)
    && states.some(status => status === value.status);
}
export function isRewardPage(value: unknown): value is RewardPage {
  return record(value) && rewardScope(value) && Array.isArray(value.items)
    && value.items.length <= 30 && value.items.every(rewardEntry)
    && (value.nextAfter == null || (isPointsId(value.nextAfter) && value.nextAfter === value.items.at(-1)?.id));
}

function recoveryRecord(value: unknown): value is RecoveryRecord {
  if (!record(value) || !positive(value.attemptNo) || !isPointsId(value.operatorId) || !time(value.createdAtUtc)) return false;
  if (value.actionCode === 'Retry')
    return value.previousStatus === 'Submitted' && value.nextStatus === 'Submitted' && value.grantId == null;
  return value.actionCode === 'Sync' && isPointsId(value.grantId)
    && (value.previousStatus === 'Submitted' && states.some(s => s !== 'Submitted' && s === value.nextStatus)
      || value.previousStatus === 'Pending' && (value.nextStatus === 'Approved' || value.nextStatus === 'Rejected'));
}

export function isRewardInspection(value: unknown): value is RewardInspection {
  if (!record(value) || !rewardScope(value) || !rewardEntry(value.reward)
    || !decisions.some(decision => decision === value.decision)) return false;
  if (value.pointsStatus == null ? value.grantId != null
    : (!isPointsId(value.grantId) || !states.some(s => s !== 'Submitted' && s === value.pointsStatus))) return false;
  if (value.decision === 'Sync' && !(value.pointsStatus != null && (value.status === 'Submitted'
    || (value.status === 'Pending' && ['Approved', 'Rejected'].some(s => s === value.pointsStatus))))) return false;
  if ((value.decision === 'Retry' || value.decision === 'Waiting')
    && (value.status !== 'Submitted' || value.pointsStatus != null)) return false;
  if (value.decision === 'Aligned' && value.status !== value.pointsStatus) return false;
  if (value.historical ? !['Aligned', 'Conflict', 'Historical'].some(key => key === value.decision)
    : value.decision === 'Historical') return false;
  const { history, attemptNo, nextBefore } = value;
  if ((attemptNo !== 0 && !positive(attemptNo)) || !Array.isArray(history) || history.length > 20
    || !history.every(recoveryRecord)) return false;
  return history.every((step, i) => step.attemptNo <= Number(attemptNo)
    && (i === 0 || history[i - 1].attemptNo > step.attemptNo))
    && (nextBefore == null || (history.length === 20 && nextBefore === history.at(-1)?.attemptNo));
}

export function isRecoveryResult(value: unknown): value is RecoveryResult {
  return record(value) && isPointsId(value.rewardId) && positive(value.attemptNo)
    && (value.action === 'Retry' ? value.status === 'Submitted'
      : value.action === 'Sync' && states.some(s => s !== 'Submitted' && s === value.status));
}

export interface CheckinItem {
  id: string; activityDate: number; streakDay: number; amount: string;
  status: typeof states[number]; grantId?: string | null;
}

export interface CheckinCalendar {
  programId: string; requestId: string; timeZoneId: string; today: number;
  streakDay: number; todayAmount: string; canCheckin: boolean; days: CheckinItem[];
  makeupDate?: number | null; makeupRequestId?: string | null;
}

function record(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function dateKey(value: unknown) {
  return typeof value === 'number' && Number.isInteger(value) && value >= 10000101 && value <= 99991231;
}

function streak(value: unknown, min: number) {
  return typeof value === 'number' && Number.isInteger(value) && value >= min && value <= 30;
}

export function isCheckinItem(item: unknown): item is CheckinItem {
  return record(item) && isPointsId(item.id) && dateKey(item.activityDate) && streak(item.streakDay, 1)
    && isPointsAmount(item.amount) && states.some(state => state === item.status)
    && (item.status === 'Submitted' ? item.grantId == null : isPointsId(item.grantId));
}

export function isCheckinCalendar(value: unknown): value is CheckinCalendar {
  return record(value) && isPointsId(value.programId) && isPointsId(value.requestId)
    && typeof value.timeZoneId === 'string' && dateKey(value.today) && streak(value.streakDay, 0)
    && isPointsAmount(value.todayAmount) && typeof value.canCheckin === 'boolean'
    && ((value.makeupDate == null && value.makeupRequestId == null)
      || (dateKey(value.makeupDate) && Number(value.makeupDate) < Number(value.today) && isPointsId(value.makeupRequestId)))
    && Array.isArray(value.days) && value.days.length <= 31 && value.days.every(isCheckinItem);
}

export interface GrowthProgress {
  experience: string; level: number; achievements: string[];
}

export function isGrowthProgress(value: unknown): value is GrowthProgress {
  return record(value) && isPointsAmount(value.experience) && [1, 2, 3].some(level => level === value.level)
    && Array.isArray(value.achievements) && value.achievements.length <= 3
    && value.achievements.every(code => ['first-activity', 'active-member', 'dedicated-member'].includes(code))
    && new Set(value.achievements).size === value.achievements.length;
}

export const contributionKinds = ['Correction', 'Suggestion', 'LicensedCourse'] as const;
export interface ContributionItem {
  id: string; programId: string; sourceId: string; userId: string; kind: typeof contributionKinds[number];
  amount: string; status: 'Reviewing' | typeof states[number]; authorId: string; reviewerId?: string | null;
  createdAtUtc: string; reviewedAtUtc?: string | null;
}

export function isContributionItem(value: unknown): value is ContributionItem {
  return record(value) && [value.id, value.programId, value.sourceId, value.userId, value.authorId].every(isPointsId)
    && contributionKinds.some(kind => kind === value.kind) && isPointsAmount(value.amount) && value.amount !== '0'
    && (value.status === 'Reviewing' || states.some(state => state === value.status))
    && (value.reviewerId == null || isPointsId(value.reviewerId))
    && time(value.createdAtUtc) && (value.reviewedAtUtc == null || time(value.reviewedAtUtc));
}

export interface DailyTaskResult {
  id: string; kind: 'Login' | 'Workflow' | 'Learning'; activityDate: number; amount: string;
  status: typeof states[number]; grantId?: string | null;
}

export interface LoginEntryResult { recorded: boolean }

export function isLoginEntryResult(value: unknown): value is LoginEntryResult {
  return record(value) && typeof value.recorded === 'boolean' && Object.keys(value).length === 1;
}

export const stackingModes = ['Independent', 'LoginWorkflow', 'LoginLearning', 'WorkflowLearning', 'Exclusive'] as const;
export type StackingMode = typeof stackingModes[number];

export function supportsStacking(mode: unknown, login: boolean, workflow: boolean, learning: boolean): mode is StackingMode {
  switch (mode) {
    case 'Independent': return true;
    case 'LoginWorkflow': return login && workflow;
    case 'LoginLearning': return login && learning;
    case 'WorkflowLearning': return workflow && learning;
    case 'Exclusive': return login && workflow && learning;
    default: return false;
  }
}

function regionCode(value: unknown) {
  return typeof value === 'string' && /^[A-Z][A-Z0-9-]{0,14}[A-Z0-9]$/.test(value) && !value.includes('--');
}

export interface TaskCalendar {
  stackingMode: StackingMode; groupClaimed: boolean;
  programId: string; ruleVersion: number; today: number; timeZoneId: string;
  loginEnabled: boolean; loginQueued: boolean; canConfirm: boolean; workflowEnabled: boolean; loginAmount: string; workflowAmount: string; learningAmount: '0' | '3'; days: DailyTaskResult[];
}

export function isDailyTaskResult(item: unknown): item is DailyTaskResult {
  return record(item) && isPointsId(item.id) && dateKey(item.activityDate)
    && (item.kind === 'Login' || item.kind === 'Workflow' || item.kind === 'Learning')
    && (item.kind !== 'Learning' || item.amount === '3') && typeof item.amount === 'string' && /^[1-4]$/.test(item.amount)
    && states.some(state => state === item.status)
    && (item.status === 'Submitted' ? item.grantId == null : isPointsId(item.grantId));
}

export function isTaskCalendar(value: unknown): value is TaskCalendar {
  return record(value) && isPointsId(value.programId) && dateKey(value.today)
    && typeof value.timeZoneId === 'string' && typeof value.ruleVersion === 'number'
    && Number.isSafeInteger(value.ruleVersion) && value.ruleVersion >= 0
    && dailyAmount(value.loginAmount) && dailyAmount(value.workflowAmount)
    && value.loginEnabled === (value.loginAmount !== '0') && value.workflowEnabled === (value.workflowAmount !== '0')
    && (value.learningAmount === '0' || value.learningAmount === '3')
    && typeof value.groupClaimed === 'boolean'
    && (!value.groupClaimed || value.stackingMode !== 'Independent')
    && supportsStacking(value.stackingMode, value.loginEnabled !== value.groupClaimed,
      value.workflowEnabled !== value.groupClaimed, (value.learningAmount !== '0') !== value.groupClaimed)
    && (value.ruleVersion > 0 || value.stackingMode === 'Independent')
    && (value.ruleVersion > 0 || (!value.loginEnabled && !value.workflowEnabled && value.learningAmount === '0'))
    && typeof value.loginEnabled === 'boolean' && typeof value.workflowEnabled === 'boolean'
    && typeof value.loginQueued === 'boolean' && !(value.loginQueued && value.canConfirm)
    && typeof value.canConfirm === 'boolean' && (!value.canConfirm || value.loginEnabled)
    && Array.isArray(value.days) && value.days.length <= 93 && value.days.every(isDailyTaskResult);
}

const activationStates = [...states, 'Unconfirmed', 'ReviewRequired', 'Processing', 'AlreadyUsed'] as const;

export interface ActivationStatus {
  status: typeof activationStates[number]; amount: string; activityDate?: number | null;
}

export function isActivationStatus(value: unknown): value is ActivationStatus {
  return record(value) && value.amount === '50' && activationStates.some(state => state === value.status)
    && (value.activityDate == null || dateKey(value.activityDate))
    && !('participantId' in value || 'userId' in value || 'sourceId' in value);
}

function dailyAmount(value: unknown): value is string {
  return typeof value === 'string' && /^[0-4]$/.test(value);
}

const campaignStates = ['Draft', 'Simulated', 'Rejected', 'Scheduled', 'Active', 'Stopped', 'Ended', 'Archived'] as const;

export interface CampaignDraft {
  regionCode?: string | null; stackingMode: StackingMode;
  requestId: string; programId: string; sourceVersion: number; learningCourseId?: string | null;
  startsAtUtc: string; endsAtUtc: string; loginAmount: string; workflowAmount: string; budgetLimit: string;
}

export interface CampaignBudget {
  campaignId: string; programId: string; budgetLimit: string; reserved: string; issued: string; remaining: string;
}

/** 校验版本与金额恒等式，避免切换计划或大整数舍入时误报可用额度。 */
export function isCampaignBudget(value: unknown, row: Pick<CampaignItem, 'id' | 'programId' | 'budgetLimit'>): value is CampaignBudget {
  return record(value) && value.campaignId === row.id && value.programId === row.programId
    && isPointsId(value.campaignId) && isPointsId(value.programId)
    && value.budgetLimit === row.budgetLimit && isPointsAmount(value.budgetLimit) && value.budgetLimit !== '0'
    && isPointsAmount(value.reserved) && isPointsAmount(value.issued) && isPointsAmount(value.remaining)
    && BigInt(value.reserved) + BigInt(value.issued) + BigInt(value.remaining) === BigInt(value.budgetLimit);
}

interface CampaignBinding {
  timeZoneId: string; loginClient?: string | null; workflowVersionId?: string | null; businessType?: string | null; learningCourseId?: string | null;
}

export interface CampaignSource extends CampaignBinding {
  allowedRegions: string[];
  version: number; fromUtc: string; untilUtc: string;
}

export interface CampaignItem extends CampaignBinding, Omit<CampaignDraft, 'requestId'> {
  id: string; versionNo: number; status: typeof campaignStates[number]; createdById: string; createdAtUtc: string;
  sampleLogins: string; sampleWorkflows: string; sampleLearning: string; estimatedPoints: string; simulatedAtUtc?: string | null;
  reviewedById?: string | null; reviewedAtUtc?: string | null; stoppedById?: string | null; stoppedAtUtc?: string | null;
  archivedById?: string | null; archivedAtUtc?: string | null;
}

export interface CampaignPage {
  programId: string; sources: CampaignSource[]; items: CampaignItem[]; nextBefore?: number | null;
}

function positive(value: unknown) {
  return typeof value === 'number' && Number.isSafeInteger(value) && value > 0;
}

function time(value: unknown) {
  return typeof value === 'string' && Number.isFinite(Date.parse(value));
}

function binding(value: Record<string, unknown>) {
  return typeof value.timeZoneId === 'string' && (value.loginClient == null || typeof value.loginClient === 'string')
    && (value.learningCourseId == null || isPointsId(value.learningCourseId))
    && (value.workflowVersionId == null || isPointsId(value.workflowVersionId))
    && (value.businessType == null || typeof value.businessType === 'string');
}

export function isCampaignItem(value: unknown): value is CampaignItem {
  return record(value) && binding(value) && isPointsId(value.id) && isPointsId(value.programId)
    && positive(value.versionNo) && positive(value.sourceVersion) && isPointsId(value.createdById)
    && time(value.createdAtUtc) && time(value.startsAtUtc) && time(value.endsAtUtc)
    && dailyAmount(value.loginAmount) && dailyAmount(value.workflowAmount)
    && (value.regionCode == null || regionCode(value.regionCode))
    && supportsStacking(value.stackingMode, value.loginAmount !== '0', value.workflowAmount !== '0', value.learningCourseId != null)
    && isPointsAmount(value.budgetLimit) && campaignStates.some(state => state === value.status)
    && [value.sampleLogins, value.sampleWorkflows, value.sampleLearning, value.estimatedPoints].every(isPointsAmount)
    && [value.reviewedById, value.stoppedById, value.archivedById].every(field => field == null || isPointsId(field))
    && [value.simulatedAtUtc, value.reviewedAtUtc, value.stoppedAtUtc, value.archivedAtUtc].every(field => field == null || time(field));
}

export function isCampaignPage(value: unknown): value is CampaignPage {
  return record(value) && isPointsId(value.programId) && (value.nextBefore == null || positive(value.nextBefore))
    && Array.isArray(value.items) && value.items.length <= 30 && value.items.every(isCampaignItem)
    && Array.isArray(value.sources) && value.sources.every(row => record(row) && positive(row.version)
      && Array.isArray(row.allowedRegions) && row.allowedRegions.length <= 32 && row.allowedRegions.every(regionCode)
      && new Set(row.allowedRegions).size === row.allowedRegions.length
      && time(row.fromUtc) && time(row.untilUtc) && binding(row));
}
