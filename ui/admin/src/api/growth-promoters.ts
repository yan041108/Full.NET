import { isPromoterApplication, pointsList, type PromoterApplication, type PromoterState } from '@fullnet/client-contracts';
import { request } from './http';

const root = '/api/v1/growth/promoter-applications';

export async function listPromoters(status: PromoterState, page: number) {
  const value = await request<unknown>(root + '?status=' + status + '&page=' + page, { method: 'GET' });
  return pointsList(value, isPromoterApplication);
}

export async function decidePromoter(row: PromoterApplication, status: PromoterState, note: string) {
  const value = await request<unknown>(root + '/' + row.id + '/decisions', {
    method: 'POST', headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ version: row.version, status, note })
  });
  if (!isPromoterApplication(value) || value.id !== row.id || value.status !== status || value.version !== row.version + 1)
    throw new TypeError('growth.promoter.changed');
  return value;
}
