import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import GrowthCampaigns from './GrowthCampaigns.vue';
import { useSessionStore } from '../auth/session';
import { listCampaigns, changeCampaign, getCampaignBudget } from '../api/growth-campaigns';
import type { CampaignItem } from '@fullnet/client-contracts';

vi.mock('../api/growth-campaigns', () => ({
  getCampaignBudget: vi.fn(), listCampaigns: vi.fn(), changeCampaign: vi.fn(), createCampaign: vi.fn()
}));

const programId = '019bc2b1-2a40-7cc3-8992-a80de51bf293';
const author = '019bc2b1-2a40-7cc3-8992-a80de51bf296';
const row: CampaignItem = {
  id: '019bc2b1-2a40-7cc3-8992-a80de51bf294', programId, versionNo: 1, sourceVersion: 2,
  stackingMode: 'Independent', timeZoneId: 'UTC', loginClient: 'web', budgetLimit: '400', loginAmount: '3', workflowAmount: '0',
  startsAtUtc: '2026-12-01T00:00:00Z', endsAtUtc: '2027-01-01T00:00:00Z',
  createdById: author, createdAtUtc: '2026-11-29T00:00:00Z', status: 'Simulated',
  sampleLogins: '130', sampleWorkflows: '0', sampleLearning: '0', estimatedPoints: '390', simulatedAtUtc: '2026-11-30T00:00:00Z'
};
const page = { programId, sources: [], items: [row] };
const read = 'growth.campaigns.read';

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
  return mount(GrowthCampaigns, { props: { programId, active: true }, global: { plugins: [pinia] } });
}

describe('每日任务活动审批', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(listCampaigns).mockResolvedValue(page);
  });

  it('复核时显示已冻结的课程与独立试算次数', async () => {
    vi.mocked(listCampaigns).mockResolvedValueOnce({ ...page, items: [
      { ...row, regionCode: 'CN-SH', stackingMode: 'LoginLearning', learningCourseId: programId, sampleLearning: '7', estimatedPoints: '411' }
    ] });
    const view = render([read]);
    await flushPromises();
    expect(view.text()).toContain('CN-SH · 登录与学习互斥');
    expect(view.text()).toContain('+3 · ' + programId);
    expect(view.get('.trial').text()).toContain('7 × 3 = 411');
    expect(view.get('.over').text()).toBeTruthy();
    view.unmount();
  });

  it('没有读取权限时不加载活动', async () => {
    const view = render(['growth.campaigns.review']);
    await flushPromises();
    expect(listCampaigns).not.toHaveBeenCalled();
    expect(view.text()).toBe('');
    view.unmount();
  });

  it('仅草稿作者可触发试算，刷新后显示估算并禁止自审', async () => {
    const draft: CampaignItem = { ...row, status: 'Draft', simulatedAtUtc: null };
    vi.mocked(listCampaigns).mockResolvedValueOnce({ ...page, items: [draft] });
    vi.mocked(changeCampaign).mockResolvedValue(row);
    const view = render([read, 'growth.campaigns.simulate', 'growth.campaigns.review']);
    await flushPromises();
    await view.get('article button').trigger('click');
    await flushPromises();
    expect(changeCampaign).toHaveBeenCalledWith(draft, 'simulate');
    expect(view.text()).toContain('390');
    expect(view.text()).not.toContain('批准发布');
    view.unmount();
  });

  it('复核与停止单独授权', async () => {
    const other = { ...row, createdById: '019bc2b1-2a40-7cc3-8992-a80de51bf298' };
    vi.mocked(listCampaigns).mockResolvedValue({ ...page, items: [other, { ...other, id: author, status: 'Active' }] });
    for (const review of [true, false]) {
      const view = render([read, review ? 'growth.campaigns.review' : 'growth.campaigns.stop']);
      await flushPromises();
      expect(view.text().includes('批准发布')).toBe(review);
      expect(view.text().includes('停止新增')).toBe(!review);
      view.unmount();
    }
  });

  it('按需读取已发布版本用量，刷新后不显示上次余额', async () => {
    const active = { ...row, status: 'Active' as const };
    vi.mocked(listCampaigns).mockResolvedValue({ ...page, items: [active] });
    vi.mocked(getCampaignBudget).mockResolvedValue({ campaignId: row.id, programId, budgetLimit: '400',
      reserved: '2', issued: '3', remaining: '395' });
    const view = render([read]);
    await flushPromises();
    expect(getCampaignBudget).not.toHaveBeenCalled();
    await view.get('article button').trigger('click');
    await flushPromises();
    expect(getCampaignBudget).toHaveBeenCalledWith(active);
    expect(view.get('.usage').text()).toContain('395');
    await view.get('.el-card__header button').trigger('click');
    await flushPromises();
    expect(view.find('.usage').exists()).toBe(false);
    view.unmount();
  });

  it('切换租户后丢弃上一个租户的迟到响应', async () => {
    let resolve!: (result: typeof page) => void;
    vi.mocked(listCampaigns).mockImplementationOnce(() => new Promise<typeof page>(done => { resolve = done; }))
      .mockResolvedValue({ ...page, items: [] });
    const view = render([read]);
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, tenantId: programId };
    await flushPromises();
    resolve(page);
    await flushPromises();
    expect(listCampaigns).toHaveBeenCalledTimes(2);
    expect(view.text()).not.toContain('390');
    view.unmount();
  });
});
