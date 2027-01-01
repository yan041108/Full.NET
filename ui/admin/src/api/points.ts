import { isPointsId, isPointsProgram, isPointsReview, pointsList } from '@fullnet/client-contracts';
import { request } from './http';

const root = '/api/v1/points/programs';

export async function listPrograms() {
  return pointsList(await request<unknown>(root, { method: 'GET' }), isPointsProgram);
}

export async function listReviews(programId: string) {
  return pointsList(await request<unknown>(root + '/' + programId + '/requests', { method: 'GET' }), isPointsReview);
}

export async function postPoints(path: string, body: object): Promise<void> {
  const result = await post(path, body);
  if (!result || typeof result !== 'object' || !('id' in result) || !isPointsId(result.id)
      || !('status' in result) || typeof result.status !== 'string') throw new TypeError('points.receipt.invalid');
}

export async function reconcile(programId: string, userId: string): Promise<boolean> {
  const result = await post('/' + programId + '/accounts/' + userId + '/reconciliations', {});
  if (!result || typeof result !== 'object' || !('balanced' in result) || typeof result.balanced !== 'boolean'
    || !('budgetBalanced' in result) || typeof result.budgetBalanced !== 'boolean') throw new TypeError('points.check.invalid');
  return result.balanced && result.budgetBalanced;
}

function post(path: string, body: object) {
  return request<unknown>(root + path, {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body)
  });
}
