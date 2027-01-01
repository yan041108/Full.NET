import { isReferralObservationDetail } from '@fullnet/client-contracts';
import { request } from './http';

const root = '/api/v1/growth/referral-observations';

export async function getReferralObservation(id: string) {
  const value = await request<unknown>(root + '/' + encodeURIComponent(id), { method: 'GET' });
  if (!isReferralObservationDetail(value) || value.bindingId !== id) throw new TypeError('growth.referral_observation.invalid');
  return value;
}
