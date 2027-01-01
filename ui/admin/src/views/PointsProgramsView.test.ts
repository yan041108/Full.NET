import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import PointsProgramsView from './PointsProgramsView.vue';
import { useSessionStore } from '../auth/session';
import { listRewards } from '../api/growth-rewards';
import { ElMessageBox, type MessageBoxData } from 'element-plus';
import { listPrograms, listReviews, postPoints } from '../api/points';

vi.mock('../api/growth-rewards', () => ({ listRewards: vi.fn() }));
vi.mock('../api/points', () => ({
  listPrograms: vi.fn(), listReviews: vi.fn(), postPoints: vi.fn(), reconcile: vi.fn()
}));

function render(permissions: string[]) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.state = 'authenticated';
  session.currentUser = {
    id: '019bc2b1-2a40-7cc3-8992-a80de51bf296', username: 'operator', displayName: '运营',
    tenantId: '019bc2b1-2a40-7cc3-8992-a80de51bf295', actorScope: 'host', scope: 'tenant',
    isSuperAdministrator: false, passwordChangeRequired: false, permissions,
    sessionId: '019bc2b1-2a40-7cc3-8992-a80de51bf297', preferredLocale: 'zh-CN', profileVersion: 1
  };
  return mount(PointsProgramsView, { global: { plugins: [pinia] } });
}

describe('积分管理权限', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    vi.clearAllMocks();
    vi.mocked(listPrograms).mockResolvedValue([{
      id: '019bc2b1-2a40-7cc3-8992-a80de51bf293', productCode: 'education', status: 'Active',
      budgetLimit: '9223372036854775807', reserved: '10', issued: '20', validDays: 365, version: 1,
      createdById: '019bc2b1-2a40-7cc3-8992-a80de51bf298'
    }]);
    vi.mocked(listReviews).mockResolvedValue([]);
  });

  it.each([
    ['Checkin', '签到奖励', '3'],
    ['Activation', '首次激活奖励', '50']
  ] as const)('%s 奖励只接受发放复核权限', async (kind, label, amount) => {
    const id = '019bc2b1-2a40-7cc3-8992-a80de51bf292';
    vi.mocked(listReviews).mockResolvedValue([{
      id, requestId: id, userId: id, operationKind: kind, originalId: null, amount,
      createdById: id, reason: kind + '/20261230'
    }]);
    for (const grant of [false, true]) {
      const view = render(['points.programs.read', 'points.requests.read',
        grant ? 'points.grants.approve' : 'points.adjustments.approve']);
      await flushPromises();
      expect(view.text()).toContain(label);
      expect(view.findAll('button').some(button => button.text() === '通过')).toBe(grant);
      view.unmount();
    }
  });

  it.each(['Draft', 'Clearing', 'Archived'] as const)('按 %s 计划状态控制历史核查入口', async status => {
    const [plan] = await listPrograms();
    vi.mocked(listPrograms).mockResolvedValue([{ ...plan!, status }]);
    vi.mocked(listRewards).mockResolvedValue({ programId: plan!.id, kind: 'Checkin', status: 'Submitted',
      historical: true, items: [] });
    const view = render(['points.programs.read', 'growth.rewards.read', 'growth.rewards.recover']);
    await flushPromises();
    expect(listRewards).toHaveBeenCalledTimes(status === 'Draft' ? 0 : 1);
    expect(view.text().includes('历史计划只读')).toBe(status !== 'Draft');
    view.unmount();
  });

  it('切换受阻时提示核查原计划，不显示成功或自动重试', async () => {
    const [current] = await listPrograms();
    const draft = '019bc2b1-2a40-7cc3-8992-a80de51bf292';
    vi.mocked(listPrograms).mockResolvedValue([{ ...current!, id: draft, status: 'Draft' }, { ...current!, status: 'Paused' }]);
    vi.mocked(postPoints).mockRejectedValueOnce({ status: 409, code: 'points.growth.unsettled' });
    vi.mocked(listRewards).mockResolvedValue({ programId: current!.id, kind: 'Checkin', status: 'Submitted',
      historical: false, items: [] });
    vi.spyOn(ElMessageBox, 'confirm').mockResolvedValue('confirm' as MessageBoxData);
    const view = render(['points.programs.read', 'points.budgets.approve', 'points.programs.clear', 'growth.rewards.read']);
    await flushPromises();
    await view.findAll('button').find(button => button.text().includes('批准新计划'))!.trigger('click');
    await flushPromises();
    expect(view.get('[role="alert"]').text()).toContain(current!.id);
    await view.get('.settlement-alert button').trigger('click');
    await flushPromises();
    expect(listRewards).toHaveBeenCalledWith(current!.id, 'Checkin', 'Submitted', undefined);
    expect(view.find('.settlement-alert').exists()).toBe(false);
    expect(postPoints).toHaveBeenCalledTimes(1);
    view.unmount();
  });

  it('没有页面权限时不请求任何数据', async () => {
    const view = render([]);
    await flushPromises();
    expect(view.text()).toBe('');
    expect(listPrograms).not.toHaveBeenCalled();
    view.unmount();
  });

  it('发放权限不隐含复核、调账或对账权限', async () => {
    const view = render(['points.programs.read', 'points.grants.create']);
    await flushPromises();
    expect(view.text()).toContain('9223372036854775807');
    expect(view.text()).toContain('申请发分');
    expect(view.text()).not.toContain('提交更正');
    expect(view.text()).not.toContain('对账');
    useSessionStore().currentUser = undefined;
    await flushPromises();
    expect(view.text()).not.toContain('9223372036854775807');
    expect(listReviews).not.toHaveBeenCalled();
    view.unmount();
  });
});
