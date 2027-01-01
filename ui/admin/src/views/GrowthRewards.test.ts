import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import GrowthRewards from './GrowthRewards.vue';
import { useSessionStore } from '../auth/session';
import { ElMessageBox, type MessageBoxData } from 'element-plus';
import { listRewards, inspectReward, recoverReward } from '../api/growth-rewards';
import type { RewardInspection, RewardPage } from '@fullnet/client-contracts';

vi.mock('../api/growth-rewards', () => ({
  listRewards: vi.fn(), inspectReward: vi.fn(), recoverReward: vi.fn()
}));

const programId = '019bc2b1-2a40-7cc3-8992-a80de51bf293';
const reward = { id: '019bc2b1-2a40-7cc3-8992-a80de51bf294', amount: '3', activityDate: 20261230,
  createdAtUtc: '2026-12-30T10:30:00Z' };
const page: RewardPage = { programId, historical: false, kind: 'Checkin', status: 'Submitted', items: [reward] };
const item: RewardInspection = { programId, historical: false, history: [], reward, kind: 'Checkin', status: 'Submitted', attemptNo: 0,
  decision: 'Sync', grantId: '019bc2b1-2a40-7cc3-8992-a80de51bf298', pointsStatus: 'Approved' };
const read = 'growth.rewards.read';
const recover = 'growth.rewards.recover';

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
  return mount(GrowthRewards, { props: { programId }, global: { plugins: [pinia] } });
}

describe('增长奖励核查', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    vi.resetAllMocks();
    vi.mocked(listRewards).mockResolvedValue(page);
    vi.mocked(inspectReward).mockResolvedValue(item);
  });

  it('处置权限不能替代读取权限', async () => {
    const view = render([recover]);
    await flushPromises();
    expect(listRewards).not.toHaveBeenCalled();
    expect(view.text()).toBe('');
    view.unmount();
  });

  it('只读人员可核实状态但不能同步', async () => {
    const view = render([read]);
    await flushPromises();
    await view.get('article button').trigger('click');
    await flushPromises();
    expect(view.get('section').text()).toContain('已到账');
    expect(view.find('section button').exists()).toBe(false);
    expect(recoverReward).not.toHaveBeenCalled();
    view.unmount();
  });

  it('同步后重新核对原单', async () => {
    vi.spyOn(ElMessageBox, 'confirm').mockResolvedValue('confirm' as MessageBoxData);
    vi.mocked(recoverReward).mockResolvedValue({ rewardId: reward.id, attemptNo: 1, action: 'Sync', status: 'Approved' });
    vi.mocked(inspectReward).mockResolvedValueOnce(item).mockResolvedValue({ ...item, status: 'Approved', decision: 'Aligned' });
    const view = render([read, recover]);
    await flushPromises();
    await view.get('article button').trigger('click');
    await flushPromises();
    await view.get('section button').trigger('click');
    await flushPromises();
    expect(recoverReward).toHaveBeenCalledWith(item);
    expect(inspectReward).toHaveBeenCalledTimes(2);
    expect(view.text()).toContain('两侧状态一致');
    expect(view.find('section button').exists()).toBe(false);
    view.unmount();
  });

  it('历史原件按序号翻页，保留真实凭证，不开放重投和同步', async () => {
    const step = { attemptNo: 2, actionCode: 'Sync', previousStatus: 'Submitted', nextStatus: 'Approved',
      grantId: item.grantId, createdAtUtc: reward.createdAtUtc, operatorId: programId } as const;
    const archived = { ...item, historical: true, status: 'Approved', decision: 'Aligned', attemptNo: 21 } as const;
    vi.mocked(listRewards).mockResolvedValue({ ...page, historical: true });
    vi.mocked(inspectReward).mockResolvedValueOnce({ ...archived, history: [step], nextBefore: 2 })
      .mockResolvedValue({ ...archived, history: [{ ...step, attemptNo: 1, actionCode: 'Retry',
        nextStatus: 'Submitted', grantId: null }] });
    const view = render([read, recover]);
    await flushPromises();
    await view.get('article button').trigger('click');
    await flushPromises();
    expect(view.text()).toContain('历史计划只读');
    expect(view.get('.history li').text()).toContain(item.grantId);
    await view.get('.history button').trigger('click');
    await flushPromises();
    expect(inspectReward).toHaveBeenLastCalledWith(programId, 'Checkin', reward.id, 2);
    expect(view.get('.history li').text()).toContain('重投原件');
    expect(view.get('.history button').text()).toContain('返回最新记录');
    expect(view.find('section button.el-button--primary').exists()).toBe(false);
    expect(recoverReward).not.toHaveBeenCalled();
    view.unmount();
  });

  it('清算后旧确认框与迟到响应均不能开启处置操作', async () => {
    let confirm!: () => void;
    vi.spyOn(ElMessageBox, 'confirm').mockImplementation(() => new Promise(resolve => {
      confirm = () => resolve('confirm' as MessageBoxData);
    }));
    const view = render([read, recover]);
    await flushPromises();
    await view.get('article button').trigger('click');
    await flushPromises();
    await view.get('section button').trigger('click');
    await view.setProps({ historical: true });
    confirm();
    await flushPromises();
    expect(recoverReward).not.toHaveBeenCalled();
    await view.get('article button').trigger('click');
    await flushPromises();
    expect(view.find('section button').exists()).toBe(false);
    view.unmount();
  });

  it('切租户后原确认对话框失效', async () => {
    let confirm!: () => void;
    vi.spyOn(ElMessageBox, 'confirm').mockImplementation(() => new Promise(resolve => {
      confirm = () => resolve('confirm' as MessageBoxData);
    }));
    const view = render([read, recover]);
    await flushPromises();
    await view.get('article button').trigger('click');
    await flushPromises();
    await view.get('section button').trigger('click');
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, tenantId: programId };
    confirm();
    await flushPromises();
    expect(recoverReward).not.toHaveBeenCalled();
    expect(view.find('section').exists()).toBe(false);
    view.unmount();
  });
});
