import {
  isRewardPage, isRewardInspection, isRecoveryResult, type RewardInspection,
  type RecoveryCommand, type RewardKind, type RewardStatus
} from '@fullnet/client-contracts';
import { request } from './http';

const root = '/api/v1/growth/rewards';

export async function listRewards(programId: string, kind: RewardKind, status: RewardStatus, after?: string) {
  const query = new URLSearchParams({ programId, kind, status });
  if (after) query.set('after', after);
  const result = await request<unknown>(root + '?' + query, { method: 'GET' });
  if (!isRewardPage(result) || result.programId !== programId || result.kind !== kind || result.status !== status)
    throw new TypeError('growth.rewards.page.invalid');
  return result;
}

export async function inspectReward(programId: string, kind: RewardKind, id: string, beforeAttempt?: number) {
  const query = new URLSearchParams({ programId, kind });
  if (beforeAttempt !== undefined) query.set('beforeAttempt', String(beforeAttempt));
  const result = await request<unknown>(root + '/' + id + '?' + query, { method: 'GET' });
  if (!isRewardInspection(result) || result.programId !== programId || result.kind !== kind || result.reward.id !== id
    || (beforeAttempt === undefined ? (result.history[0]?.attemptNo ?? 0) !== result.attemptNo
      : result.history.some(step => step.attemptNo >= beforeAttempt)))
    throw new TypeError('growth.rewards.inspection.invalid');
  return result;
}

export async function recoverReward(item: RewardInspection) {
  if (item.historical || (item.decision !== 'Retry' && item.decision !== 'Sync')) throw new TypeError('growth.rewards.invalid');
  const body: RecoveryCommand = { programId: item.programId, kind: item.kind, expectedStatus: item.status,
    expectedPointsStatus: item.pointsStatus, attemptNo: item.attemptNo, action: item.decision };
  const result = await request<unknown>(root + '/' + item.reward.id + '/recoveries', {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body)
  });
  if (!isRecoveryResult(result) || result.rewardId !== item.reward.id || result.action !== item.decision
    || result.attemptNo !== item.attemptNo + 1 || result.status !== (item.pointsStatus ?? 'Submitted'))
    throw new TypeError('growth.rewards.result.invalid');
  return result;
}
