import { isReferralAppealFundDetail } from '@fullnet/client-contracts';
import { request } from './http';

const root = '/api/v1/points/programs';

export async function referralAppealFund(program: string, campaign: string, budgetLimit?: string) {
  const route = root + '/' + encodeURIComponent(program) + '/referral-appeal-funds/' + encodeURIComponent(campaign);
  const value = await request<unknown>(route, budgetLimit === undefined ? { method: 'GET' }
    : { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ budgetLimit }) });
  if (!isReferralAppealFundDetail(value) || value.programId !== program || value.campaignId !== campaign)
    throw new TypeError('points.referral_appeal_fund.invalid');
  return value;
}
