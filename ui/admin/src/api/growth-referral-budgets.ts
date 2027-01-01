import { isReferralBudgetDetail } from '@fullnet/client-contracts';
import { request } from './http';

const root = '/api/v1/growth/referral-budget-commitments';

export async function getReferralBudget(id: string) {
  const result = await request<unknown>(root + '/' + encodeURIComponent(id), { method: 'GET' });
  if (!isReferralBudgetDetail(result) || result.id !== id) throw new TypeError('growth.referral_budget.invalid');
  return result;
}
