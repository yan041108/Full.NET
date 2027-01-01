import { isReferralChannelSummary, type ReferralPeriod } from '@fullnet/client-contracts';
import { request } from './http';

const root = '/api/v1/growth/referral-channels';

export async function getReferralChannels(days: ReferralPeriod) {
  const result = await request<unknown>(root + '?days=' + days, { method: 'GET' });
  if (!isReferralChannelSummary(result)) throw new TypeError('growth.referral_channels.invalid');
  return result;
}
