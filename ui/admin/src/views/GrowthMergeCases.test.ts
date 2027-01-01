import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { ElMessageBox, type MessageBoxData } from 'element-plus';
import { useSessionStore } from '../auth/session';
import { listMergeCases, getMergeCase, reviewMergeCase } from '../api/growth-merge-cases';
import type { MergeCaseDetail, MergeCasePage } from '@fullnet/client-contracts';
import GrowthMergeCases from './GrowthMergeCases.vue';

vi.mock('../api/growth-merge-cases', () => ({
  listMergeCases: vi.fn(), getMergeCase: vi.fn(), reviewMergeCase: vi.fn()
}));

const read = 'growth.merge_cases.read';
const review = 'growth.merge_cases.review';
const row = { id: '019bc2b1-2a40-7cc3-8992-a80de51bf291', status: 'Open',
  claimCount: 2, createdAtUtc: '2026-12-30T00:00:00Z' } as const;
const page: MergeCasePage = { items: [row], status: 'Open', productCode: 'school' };
const claim = { activityDate: 20261230, programId: '019bc2b1-2a40-7cc3-8992-a80de51bf292',
  rewardId: '019bc2b1-2a40-7cc3-8992-a80de51bf293', status: 'Approved', pointsStatus: 'Approved', aligned: true } as const;
const detail: MergeCaseDetail = { item: row, productCode: 'school', action: 'Retain', claims: [claim,
  { ...claim, rewardId: '019bc2b1-2a40-7cc3-8992-a80de51bf294', status: 'Rejected', pointsStatus: 'Rejected' }] };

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
  return mount(GrowthMergeCases, { global: { plugins: [pinia] } });
}

describe('激活归并冲突工单', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    vi.resetAllMocks();
    vi.mocked(listMergeCases).mockResolvedValue(page);
    vi.mocked(getMergeCase).mockResolvedValue(detail);
  });

  it('提交保留原账后重新获取列表，清除旧详情', async () => {
    vi.spyOn(ElMessageBox, 'confirm').mockResolvedValue('confirm' as MessageBoxData);
    const view = render([read, review]);
    await flushPromises();
    await view.get('article button').trigger('click');
    await flushPromises();
    expect(view.get('section button').text()).toContain('确认保留原账');
    await view.get('section button').trigger('click');
    await flushPromises();
    expect(reviewMergeCase).toHaveBeenCalledExactlyOnceWith(detail);
    expect(listMergeCases).toHaveBeenCalledTimes(2);
    expect(view.find('section').exists()).toBe(false);
    view.unmount();
  });

  it('确认时撤回复核权限不能提交', async () => {
    let finish!: (data: MessageBoxData) => void;
    vi.spyOn(ElMessageBox, 'confirm').mockReturnValue(new Promise(resolve => { finish = resolve; }));
    const view = render([read, review]);
    await flushPromises();
    await view.get('article button').trigger('click');
    await flushPromises();
    await view.get('section button').trigger('click');
    useSessionStore().currentUser!.permissions = [read];
    finish('confirm' as MessageBoxData);
    await flushPromises();
    expect(reviewMergeCase).not.toHaveBeenCalled();
    expect(view.find('section').exists()).toBe(false);
    view.unmount();
  });

  it('未核清时只显示等待提示', async () => {
    vi.mocked(getMergeCase).mockResolvedValue({ ...detail, action: 'Wait' });
    const view = render([read, review]);
    await flushPromises();
    await view.get('article button').trigger('click');
    await flushPromises();
    expect(view.get('section').text()).toContain('独立复核人');
    expect(view.find('section button').exists()).toBe(false);
    view.unmount();
  });
});
