import { describe, expect, it } from 'vitest';
import { isLoginEntryResult, isRewardPage, isRecoveryResult, isRewardInspection, isCampaignBudget, isCampaignPage, isActivationStatus, isTaskCalendar, isDailyTaskResult, isCheckinCalendar, isCheckinItem } from '../src/growth.js';
import { isPointsReview } from '../src/points.js';
import { isMyRewardPage, isMergeCaseDetail, isMergeCasePage } from '../src/growth.js';

const id = '019bc2b1-2a40-7cc3-8992-a80de51bf296';
const item = { id, activityDate: 20261230, streakDay: 3, amount: '8', status: 'Submitted', grantId: null };
const calendar = { programId: id, requestId: id, timeZoneId: 'UTC', today: 20261230,
  streakDay: 3, todayAmount: '8', canCheckin: false, days: [item] };

describe('首次激活归并冲突工单', () => {
  const row = { id, status: 'Open', claimCount: 2, createdAtUtc: '2026-12-30T00:00:00Z' };
  const claim = { rewardId: id, programId: id, status: 'Approved', pointsStatus: 'Approved', aligned: true, activityDate: 20261230 };
  const second = { ...claim, rewardId: id.slice(0, -1) + '7' };
  const detail = { productCode: 'school', item: row, claims: [claim, second], action: 'Escalate' };

  it('两笔已到账只能标记账务核查，回执差异或原单重复不能操作', () => {
    expect(isMergeCaseDetail(detail)).toBe(true);
    expect(isMergeCaseDetail({ ...detail, action: 'Retain' })).toBe(false);
    expect(isMergeCaseDetail({ ...detail, claims: [claim, claim] })).toBe(false);
    expect(isMergeCaseDetail({ ...detail, claims: [claim, { ...second, pointsStatus: 'Pending' }] })).toBe(false);
    expect(isMergeCaseDetail({ ...detail, claims: [claim, { ...second, userId: id }] })).toBe(false);
    const rejected = { ...second, status: 'Rejected', pointsStatus: 'Rejected' };
    expect(isMergeCaseDetail({ ...detail, claims: [claim, rejected], action: 'Retain' })).toBe(true);
  });

  it('校验分页边界和核查留痕', () => {
    const page = { productCode: 'school', status: 'Open', items: [row] };
    expect(isMergeCasePage(page)).toBe(true);
    expect(isMergeCasePage({ ...page, nextAfter: id })).toBe(false);
    expect(isMergeCasePage({ ...page, status: 'Retained', items: [{ ...row, status: 'Retained' }] })).toBe(false);
    expect(isMergeCasePage({ ...page, status: 'Retained', items: [{ ...row, status: 'Retained', reviewerId: id,
      reviewedAtUtc: row.createdAtUtc }] })).toBe(true);
  });
});

describe('本人历史奖励契约', () => {
  const login = { activityDate: 20261230, programId: id, rewardId: id, ruleVersion: 2, status: 'Approved', amount: '3' };
  const page = { kind: 'Login', productCode: 'school', items: [login] };

  it('登记阶段不允许虚构分值和奖励标识，激活待核查不混入其他类型', () => {
    expect(isMyRewardPage(page, 'Login')).toBe(true);
    expect(isMyRewardPage(page, 'Workflow')).toBe(false);
    const queued = { ...login, status: 'Queued', amount: null, rewardId: null };
    expect(isMyRewardPage({ ...page, items: [queued] }, 'Login')).toBe(true);
    expect(isMyRewardPage({ ...page, kind: 'Workflow', items: [queued] }, 'Workflow')).toBe(false);
    for (const change of [{ status: 'Queued' }, { status: 'ReviewRequired' }, { amount: '5' }, { ruleVersion: 0 },
      { activityDate: 20260230 }, { rewardId: null }])
      expect(isMyRewardPage({ ...page, items: [{ ...login, ...change }] }, 'Login')).toBe(false);
    expect(isMyRewardPage({ ...page, kind: 'Activation',
      items: [{ ...login, amount: '50', status: 'ReviewRequired' }] }, 'Activation')).toBe(true);
  });

  it('按活动日和计划校验边界、顺序与重复记录', () => {
    const items = Array.from({ length: 20 }, (_, i) => ({ ...login, activityDate: 20261230 - i }));
    const nextBefore = '20261211.' + id.replaceAll('-', '');
    expect(isMyRewardPage({ ...page, items, nextBefore }, 'Login')).toBe(true);
    for (const rows of [[login, login], items.slice().reverse(), [...items, login]])
      expect(isMyRewardPage({ ...page, items: rows }, 'Login')).toBe(false);
    expect(isMyRewardPage({ ...page, nextBefore }, 'Login')).toBe(false);
    expect(isMyRewardPage({ ...page, items, nextBefore: 'untrusted' }, 'Login')).toBe(false);
  });
});

describe('签到契约', () => {
  it('拒绝无凭证到账、非法状态、越界周期和数值类型积分', () => {
    expect(isCheckinCalendar(calendar)).toBe(true);
    for (const change of [{ status: 'Approved' }, { status: 'Credit' }, { streakDay: 31 }, { amount: 8 }])
      expect(isCheckinItem({ ...item, ...change })).toBe(false);
    expect(isCheckinItem({ ...item, status: 'Approved', grantId: id })).toBe(true);
  });

  it('运营审批可识别签到凭证', () => {
    expect(isPointsReview({ id, requestId: id, userId: id, createdById: id,
      operationKind: 'Checkin', amount: '8', reason: 'checkin', originalId: null })).toBe(true);
  });
});

it('每日任务只接收受支持的来源、受理状态及精确分值', () => {
  const row = { ...item, amount: '2', kind: 'Login' };
  const tasks = { ...calendar, stackingMode: 'Independent', groupClaimed: false, ruleVersion: 2, loginAmount: '4', workflowAmount: '1', learningAmount: '0', loginEnabled: true, loginQueued: false, canConfirm: false, workflowEnabled: true, days: [row] };
  expect(isTaskCalendar(tasks)).toBe(true);
  expect(isTaskCalendar({ ...tasks, groupClaimed: true })).toBe(false);
  const grouped = { ...tasks, stackingMode: 'LoginWorkflow' };
  expect(isTaskCalendar(grouped)).toBe(true);
  expect(isTaskCalendar({ ...grouped, groupClaimed: true })).toBe(false);
  expect(isTaskCalendar({ ...grouped, groupClaimed: true, loginQueued: true, loginEnabled: false, workflowEnabled: false,
    loginAmount: '0', workflowAmount: '0', learningAmount: '3' })).toBe(true);
  expect(isTaskCalendar({ ...tasks, loginQueued: true })).toBe(true);
  expect(isTaskCalendar({ ...tasks, loginQueued: true, canConfirm: true })).toBe(false);
  expect(isLoginEntryResult({ recorded: true })).toBe(true);
  expect(isLoginEntryResult({ recorded: true, sourceId: id })).toBe(false);
  expect(isTaskCalendar({ ...tasks, ruleVersion: 0 })).toBe(false);
  expect(isTaskCalendar({ ...tasks, loginEnabled: false, workflowEnabled: false, ruleVersion: 0,
    loginAmount: '0', workflowAmount: '0' })).toBe(true);
  expect(isDailyTaskResult({ ...row, amount: '4' })).toBe(true);
  for (const change of [{ status: 'Approved' }, { amount: '5' }, { amount: 2 }, { kind: 'Checkin' }])
    expect(isDailyTaskResult({ ...row, ...change })).toBe(false);
  expect(isTaskCalendar({ ...tasks, learningAmount: '3', days: [{ ...row, kind: 'Learning', amount: '3' }] })).toBe(true);
  expect(isTaskCalendar({ ...tasks, learningAmount: '4' })).toBe(false);
  expect(isDailyTaskResult({ ...row, kind: 'Learning', amount: '4' })).toBe(false);
  for (const operationKind of ['Login', 'Workflow', 'Learning'])
    expect(isPointsReview({ id, requestId: id, userId: id, createdById: id,
      operationKind, amount: '2', reason: 'reward', originalId: null })).toBe(true);
});

it('激活奖励只展示本人状态，拒绝额外身份信息和未知结果', () => {
  const value = { status: 'ReviewRequired', amount: '50', activityDate: null };
  expect(isActivationStatus(value)).toBe(true);
  for (const change of [{ status: 'Success' }, { participantId: id }, { amount: 50 }, { sourceId: id }])
    expect(isActivationStatus({ ...value, ...change })).toBe(false);
  expect(isPointsReview({ id, requestId: id, userId: id, createdById: id,
    operationKind: 'Activation', amount: '50', reason: 'reward', originalId: null })).toBe(true);
});

it('活动列表限制分页大小、金额范围和已知状态', () => {
  const rule = { id, programId: id, createdById: id, createdAtUtc: '2026-01-01T00:00:00Z', versionNo: 1, sourceVersion: 3,
    timeZoneId: 'UTC', startsAtUtc: '2026-01-01T00:00:00Z', endsAtUtc: '2027-01-01T00:00:00Z', loginAmount: '3',
    stackingMode: 'Independent', workflowAmount: '0', budgetLimit: '50', status: 'Simulated', sampleLogins: '12', sampleWorkflows: '0', sampleLearning: '0', estimatedPoints: '36' };
  const value = { programId: id, items: [rule], sources: [] };
  expect(isCampaignPage(value)).toBe(true);
  const source = { version: 3, timeZoneId: 'UTC', fromUtc: rule.startsAtUtc, untilUtc: rule.endsAtUtc, allowedRegions: ['CN-SH'] };
  expect(isCampaignPage({ ...value, sources: [source], items: [{ ...rule, regionCode: 'CN-SH', stackingMode: 'LoginLearning', learningCourseId: id }] })).toBe(true);
  for (const allowedRegions of [undefined, ['cn'], ['CN', 'CN'], ['CN--SH'], Array.from({ length: 33 }, (_, i) => 'A' + i)])
    expect(isCampaignPage({ ...value, sources: [{ ...source, allowedRegions }] })).toBe(false);
  for (const change of [{ regionCode: 'cn' }, { stackingMode: 'Other' }, { stackingMode: 'LoginWorkflow' }])
    expect(isCampaignPage({ ...value, items: [{ ...rule, ...change }] })).toBe(false);
  expect(isCampaignPage({ ...value, items: Array(31).fill(rule) })).toBe(false);
  for (const change of [{ status: 'Unknown' }, { budgetLimit: '01' }, { budgetLimit: 50 }, { estimatedPoints: 36 }, { loginAmount: '5' }])
    expect(isCampaignPage({ ...value, items: [{ ...rule, ...change }] })).toBe(false);
});

it('活动预算必须对应所选版本，待审、已发和可用额度精确相等', () => {
  const row = { id, programId: id, budgetLimit: '9223372036854775807' };
  const value = { campaignId: id, programId: id, budgetLimit: row.budgetLimit, issued: '1', reserved: '2', remaining: '9223372036854775804' };
  expect(isCampaignBudget(value, row)).toBe(true);
  for (const change of [{ campaignId: id.slice(0, -1) + '7' }, { programId: '' }, { remaining: '9223372036854775805' },
    { reserved: 2 }, { budgetLimit: '0' }, { issued: '-1' }])
    expect(isCampaignBudget({ ...value, ...change }, row)).toBe(false);
});

it('核查拒绝无凭证同步、终态重投和不匹配的游标', () => {
  const reward = { id, activityDate: 20261230, createdAtUtc: '2026-12-30T10:00:00Z', amount: '3' };
  const value = { programId: id, kind: 'Login', status: 'Submitted', reward, attemptNo: 0, decision: 'Retry',
    historical: false, history: [] };
  expect(isRewardPage({ ...value, items: [reward] })).toBe(true);
  expect(isRewardPage({ ...value, items: [], nextAfter: id })).toBe(false);
  expect(isRewardInspection(value)).toBe(true);
  expect(isRewardInspection({ ...value, historical: true })).toBe(false);
  expect(isRewardInspection({ ...value, decision: 'Historical' })).toBe(false);
  const retry = { attemptNo: 1, operatorId: id, createdAtUtc: reward.createdAtUtc,
    actionCode: 'Retry', previousStatus: 'Submitted', nextStatus: 'Submitted' };
  const old = { ...value, historical: true, decision: 'Historical', history: [retry], attemptNo: 1 };
  expect(isRewardInspection(old)).toBe(true);
  expect(isRewardInspection({ ...old, nextBefore: 1 })).toBe(false);
  expect(isRewardInspection({ ...old, history: [retry, retry] })).toBe(false);
  expect(isRewardInspection({ ...old, history: [{ ...retry, grantId: id }] })).toBe(false);
  expect(isRewardInspection({ ...old, history: [{ ...retry, actionCode: 'Sync', nextStatus: 'Approved' }] })).toBe(false);
  expect(isRewardInspection({ ...old, history: [{ ...retry, actionCode: 'Sync', nextStatus: 'Approved', grantId: id }] })).toBe(true);
  expect(isRewardInspection({ ...value, status: 'Approved' })).toBe(false);
  const sync = { ...value, decision: 'Sync', pointsStatus: 'Pending' };
  expect(isRewardInspection(sync)).toBe(false);
  expect(isRewardInspection({ ...sync, grantId: id })).toBe(true);
  expect(isRecoveryResult({ rewardId: id, attemptNo: 1, action: 'Retry', status: 'Approved' })).toBe(false);
});
