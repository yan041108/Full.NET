import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import HostJobHealthView from './HostJobHealthView.vue';
import { useSessionStore } from '../auth/session';
import { changeHostJobControl, getHostJobHealth } from '../api/host-job-health';
import { listHostJobExecutions } from '../api/host-jobs';

vi.mock('../api/host-jobs', () => ({ listHostJobExecutions: vi.fn() }));

vi.mock('../api/host-job-health', () => ({
  changeHostJobControl: vi.fn(),
  getHostJobHealth: vi.fn()
}));

const healthMock = vi.mocked(getHostJobHealth);
const listMock = vi.mocked(listHostJobExecutions);

const health = {
  registeredHandlers: ['ping', 'http'],
  backlog: {
    pendingCount: 2,
    oldestClaimableCreatedAtUtc: '2026-07-26T00:00:00Z',
    dueRetryCount: 0,
    oldestDueRetryAtUtc: null
  },
  workers: [{
    instanceId: '01912345-6789-7abc-8def-0123456789ab',
    hostProfile: 'api',
    startedAtUtc: '2026-07-26T00:00:00Z',
    lastHeartbeatAtUtc: '2026-07-26T00:01:00Z',
    workerVersion: '1.0.0',
    isStale: false
  }]
};

function mountWithPermissions(permissions: string[]) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.state = 'authenticated';
  session.currentUser = {
    id: '019bc2b1-2a40-7cc3-8992-a80de51bf296',
    username: 'admin',
    displayName: '管理员',
    tenantId: null,
    actorScope: 'host',
    scope: 'host',
    isSuperAdministrator: false,
    passwordChangeRequired: false,
    permissions,
    sessionId: '019bc2b1-2a40-7cc3-8992-a80de51bf297',
    preferredLocale: 'zh-CN',
    profileVersion: 1
  };
  return mount(HostJobHealthView, { global: { plugins: [pinia] } });
}

describe('HostJobHealthView', () => {
  beforeEach(() => {
    healthMock.mockReset().mockResolvedValue(health);
    listMock.mockReset().mockResolvedValue({ items: [], page: 1, pageSize: 1, total: 35 });
  });

  it('只读用户可核对全局模式，不能更改', async () => {
    healthMock.mockResolvedValue({ ...health, control: { dispatchMode: 'paused', version: 4 } });
    const wrapper = mountWithPermissions(['jobs.health.read']);
    try {
      await flushPromises();
      expect(wrapper.get('[data-testid="jobs-control"]').text()).toContain('已暂停定时派发');
      expect(wrapper.find('[data-testid="jobs-control-running"]').exists()).toBe(false);
    } finally { wrapper.unmount(); }
  });

  it('紧急停调需要确认，版本冲突后读取新状态且不重发', async () => {
    healthMock.mockResolvedValueOnce({ ...health, control: { dispatchMode: 'running', version: 1 } })
      .mockResolvedValueOnce({ ...health, control: { dispatchMode: 'paused', version: 2 } });
    const write = vi.mocked(changeHostJobControl).mockReset()
      .mockRejectedValueOnce({ status: 409, title: '请核对', code: 'jobs.control_conflict' });
    const wrapper = mountWithPermissions(['jobs.health.read', 'jobs.health.control']);
    try {
      await flushPromises();
      await wrapper.get('[data-testid="jobs-control-stopped"]').trigger('click');
      expect(write).not.toHaveBeenCalled();
      await (wrapper.vm as unknown as { confirmMode(): Promise<void> }).confirmMode();
      await flushPromises();
      expect(write).toHaveBeenCalledExactlyOnceWith({ dispatchMode: 'stopped', version: 1 }, expect.any(AbortSignal));
      expect(wrapper.text()).toContain('已暂停定时派发');
      expect(wrapper.text()).toContain('jobs.control_conflict');
    } finally { wrapper.unmount(); }
  });

  it('无 read 权限时不加载健康状态', async () => {
    mountWithPermissions(['jobs.executions.read']);
    await flushPromises();
    expect(healthMock).not.toHaveBeenCalled();
    expect(listMock).not.toHaveBeenCalled();
  });

  it('有 read 权限时展示积压、Handler 与 Worker 心跳', async () => {
    const wrapper = mountWithPermissions(['jobs.health.read']);
    await flushPromises();
    expect(healthMock).toHaveBeenCalled();
    expect(wrapper.text()).toContain('ping');
    expect(wrapper.text()).toContain('api');
    expect(listMock).not.toHaveBeenCalled();
    expect(wrapper.find('[data-testid="job-failure-monitor"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="job-inspect-pending"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it('只在有积压且有执行权限时提供队列入口，不预取明细', async () => {
    const wrapper = mountWithPermissions(['jobs.health.read', 'jobs.executions.read']);
    await flushPromises();
    expect(wrapper.find('[data-testid="job-inspect-pending"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="job-inspect-due"]').exists()).toBe(false);
    expect(listMock).toHaveBeenCalledTimes(1);
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, permissions: ['jobs.health.read'] };
    await flushPromises();
    expect(wrapper.find('[data-testid="job-inspect-pending"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it('按创建时间查询 24 小时的服务端失败总数，撤销执行权限时清除并取消旧请求', async () => {
    const wrapper = mountWithPermissions(['jobs.health.read', 'jobs.executions.read']);
    await flushPromises();
    const query = listMock.mock.calls[0][0]!;
    expect(query).toMatchObject({ status: 'failed', page: 1, pageSize: 1 });
    expect(Date.parse(query.toUtc!) - Date.parse(query.fromUtc!)).toBe(86_400_000);
    expect(wrapper.get('[data-testid="job-failure-monitor"]').text()).toContain('35');
    let complete!: (value: Awaited<ReturnType<typeof listHostJobExecutions>>) => void;
    listMock.mockImplementationOnce(() => new Promise(resolve => { complete = resolve; }));
    await wrapper.get('[data-testid="job-refresh-now"]').trigger('click');
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, permissions: ['jobs.health.read'] };
    expect(listMock.mock.calls[1][1]?.aborted).toBe(true);
    complete({ items: [], page: 1, pageSize: 1, total: 71 });
    await flushPromises();
    expect(wrapper.find('[data-testid="job-failure-monitor"]').exists()).toBe(false);
    expect(wrapper.text()).toContain('ping');
    expect(listMock).toHaveBeenCalledTimes(2);
    wrapper.unmount();
  });

  it('失败统计不可用时保留心跳且不伪报零，手动刷新可恢复', async () => {
    listMock.mockRejectedValueOnce(new Error('private error'));
    healthMock.mockResolvedValueOnce({ ...health, workers: [] });
    const wrapper = mountWithPermissions(['jobs.health.read', 'jobs.executions.read']);
    await flushPromises();
    expect(wrapper.text()).toContain('当前没有在线 Worker');
    expect(wrapper.text()).toContain('ping');
    expect(wrapper.text()).not.toContain('private error');
    expect(wrapper.get('[data-testid="job-failure-monitor"]').text()).toContain('统计加载失败');
    expect(wrapper.find('[data-testid="job-inspect-failures"]').exists()).toBe(false);
    listMock.mockResolvedValueOnce({ items: [], page: 1, pageSize: 1, total: 0 });
    await wrapper.get('[data-testid="job-refresh-now"]').trigger('click');
    await flushPromises();
    expect(wrapper.get('[data-testid="job-failure-monitor"] strong').text()).toBe('0');
    expect(wrapper.find('[data-testid="job-inspect-failures"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it('自动刷新等待当前请求结束，撤权后停止且丢弃迟到响应', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    const wrapper = mountWithPermissions(['jobs.health.read']);
    try {
      await flushPromises();
      let resolve!: (result: typeof health) => void;
      healthMock.mockImplementationOnce(() => new Promise(done => { resolve = done; }));
      await wrapper.getComponent({ name: 'ElSelect' }).setValue(5);
      await vi.advanceTimersByTimeAsync(16000);
      expect(healthMock).toHaveBeenCalledTimes(2);
      const session = useSessionStore();
      session.currentUser = { ...session.currentUser!, permissions: [] };
      expect(healthMock.mock.calls[1][0]?.aborted).toBe(true);
      resolve(health);
      await vi.advanceTimersByTimeAsync(15000);
      expect(wrapper.find('.host-job-health-view').exists()).toBe(false);
      expect(healthMock).toHaveBeenCalledTimes(2);
    } finally {
      wrapper.unmount();
      vi.useRealTimers();
    }
  });
});
