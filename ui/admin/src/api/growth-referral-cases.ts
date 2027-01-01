import { isFullNetProblemDetails, isReferralAppealDetail, isReferralReviewDetail } from '@fullnet/client-contracts';
import { request } from './http';

const referrals = '/api/v1/growth/referrals';
const appeals = '/api/v1/growth/referral-appeals';

export type ReferralDecision = 'Approve' | 'Reject';

async function review(id: string, action: string, body?: object) {
  const value = await request<unknown>(referrals + '/' + encodeURIComponent(id) + action,
    body ? { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) } : { method: 'GET' });
  if (!isReferralReviewDetail(value) || value.bindingId !== id) throw new TypeError('growth.referral_case.invalid');
  return value;
}

export const getReferralReview = (id: string) => review(id, '/review');
export const flagReferralReview = (id: string, reason: string) => review(id, '/review-requests', { reason });
export const decideReferralReview = (id: string, outcome: ReferralDecision, note: string) =>
  review(id, '/review-decisions', { outcome, note });

export async function getReferralAppeal(id: string) {
  try {
    const value = await request<unknown>(referrals + '/' + encodeURIComponent(id) + '/appeal', { method: 'GET' });
    if (!isReferralAppealDetail(value) || value.bindingId !== id) throw new TypeError('growth.referral_case.invalid');
    return value;
  } catch (error) {
    if (isFullNetProblemDetails(error) && error.status === 404) return undefined;
    throw error;
  }
}

export async function decideReferralAppeal(id: string, binding: string, outcome: ReferralDecision, note: string) {
  const value = await request<unknown>(appeals + '/' + encodeURIComponent(id) + '/decisions',
    { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ outcome, note }) });
  if (!isReferralAppealDetail(value) || value.id !== id || value.bindingId !== binding) throw new TypeError('growth.referral_case.invalid');
  return value;
}
