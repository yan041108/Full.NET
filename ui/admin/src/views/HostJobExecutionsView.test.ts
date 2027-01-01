import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { createMemoryHistory, createRouter, routerKey, type Router } from 'vue-router';
import { ElMessageBox } from 'element-plus';
import HostJobExecutionsView from './HostJobExecutionsView.vue';
import { useSessionStore } from '../auth/session';
import { cancelHostJobExecution, getHostJobExecution, listHostJobDefinitions, listHostJobExecutions, restartHostJobExecution } from '../api/host-jobs';
import { listHostJobSchedules } from '../api/host-job-schedules';

vi.mock('../api/host-jobs', () => ({
  cancelHostJobExecution: vi.fn(),
  restartHostJobExecution: vi.fn(),
  triggerHostJobChain: vi.fn(),
  getHostJobExecution: vi.fn(),
  listHostJobDefinitions: vi.fn(),
  listHostJobExecutions: vi.fn()
}));
vi.mock('../api/host-job-schedules', () => ({
  listHostJobSchedules: vi.fn()
}));

const listExecutionsMock = vi.mocked(listHostJobExecutions);
const listDefinitionsMock = vi.mocked(listHostJobDefinitions);
const listSchedulesMock = vi.mocked(listHostJobSchedules);
const getExecutionMock = vi.mocked(getHostJobExecution);
// Element Plus 将确认和输入框的返回值声明成交叉类型，实际确认框只返回动作。
const confirmed = 'confirm' as Awaited<ReturnType<typeof ElMessageBox.confirm>>;

const schedule = {
  id: '01912345-6789-7abc-8def-0123456789ad',
  jobDefinitionId: '01912345-6789-7abc-8def-0123456789ab',
  jobDefinitionJobKey: 'jobs.ping',
  jobDefinitionDisplayName: 'Ping job',
  triggerKind: 'cron',
  cronExpression: '0 9 * * *',
  timeZoneId: 'UTC',
  oneTimeAtUtc: null,
  misfirePolicy: 'skip',
  isEnabled: true,
  nextExecutionAtUtc: '2026-08-03T09:00:00Z',
  lastExecutionAtUtc: null,
  completedAtUtc: null,
  numberOfRuns: 0,
  numberOfErrors: 0,
  startTime: null,
  endTime: null,
  args: null,
  createdAtUtc: '2026-07-26T00:00:00Z',
  updatedAtUtc: null,
  version: 1
};

const execution = {
  id: '01912345-6789-7abc-8def-0123456789ac',
  jobDefinitionId: '01912345-6789-7abc-8def-0123456789ab',
  jobScheduleId: null,
  status: 'succeeded' as const,
  triggerKind: 'manual',
  scheduledForUtc: null,
  errorMessage: null,
  startedAtUtc: '2026-07-26T00:00:01Z',
  finishedAtUtc: '2026-07-26T00:00:02Z',
  nextAttemptAtUtc: null,
  attemptCount: 1,
  createdAtUtc: '2026-07-26T00:00:00Z'
};

function mountWithPermissions(permissions: string[], failureWindow?: { fromUtc: string; toUtc: string }, router?: Router, queueFilter?: 'pending' | 'retry_due') {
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
  return mount(HostJobExecutionsView, { props: { failureWindow, queueFilter },
    global: { plugins: [pinia], provide: router ? { [routerKey]: router } : {} } });
}

describe('HostJobExecutionsView', () => {
  beforeEach(() => {
    vi.mocked(cancelHostJobExecution).mockReset();
    getExecutionMock.mockReset();
    listDefinitionsMock.mockReset().mockResolvedValue({
      items: [{
        id: schedule.jobDefinitionId,
        jobKey: schedule.jobDefinitionJobKey,
        handlerKind: 'ping',
        args: null,
        displayName: schedule.jobDefinitionDisplayName,
        description: null,
        groupName: null,
        isEnabled: true,
        allowConcurrentExecutions: false,
        createdAtUtc: '2026-07-26T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      }],
      page: 1,
      pageSize: 100,
      total: 1
    });
    listSchedulesMock.mockReset().mockResolvedValue({
      items: [schedule],
      page: 1,
      pageSize: 100,
      total: 1
    });
    listExecutionsMock.mockReset().mockResolvedValue({
      items: [execution],
      page: 1,
      pageSize: 20,
      total: 1
    });
  });

  it('可按执行 ID 定位列表外的记录，保留原筛选，浏览器无法复制时仍能手动复制', async () => {
    getExecutionMock.mockReset().mockResolvedValueOnce({ ...execution, id: schedule.id });
    const wrapper = mountWithPermissions(['jobs.executions.read']);
    try {
      await flushPromises();
      const field = wrapper.get('[data-testid="job-lookup-id"]');
      await field.setValue('不是执行 ID');
      await wrapper.get('.execution-lookup').trigger('submit');
      expect(getExecutionMock).not.toHaveBeenCalled();
      expect(wrapper.text()).toContain('请输入有效的执行 ID');
      await field.setValue(' ' + schedule.id.toUpperCase() + ' ');
      await wrapper.get('.execution-lookup').trigger('submit');
      await flushPromises();
      expect(getExecutionMock).toHaveBeenCalledExactlyOnceWith(schedule.id, expect.any(AbortSignal));
      expect(listExecutionsMock).toHaveBeenCalledOnce();
      expect(document.querySelector('.host-job-executions-detail')?.textContent).toContain(schedule.id);
      document.querySelector<HTMLButtonElement>('[data-testid="job-copy-id"]')!.click();
      await flushPromises();
      expect(document.querySelector<HTMLInputElement>('[data-testid="job-copy-fallback"]')?.value).toBe(schedule.id);
    } finally { wrapper.unmount(); }
  });

  it('拒绝错配详情并单独提示已清理记录，不影响历史列表', async () => {
    getExecutionMock.mockReset().mockResolvedValueOnce(execution)
      .mockRejectedValueOnce({ status: 404, code: 'jobs.execution_not_found' });
    const wrapper = mountWithPermissions(['jobs.executions.read']);
    try {
      await flushPromises();
      await wrapper.get('[data-testid="job-lookup-id"]').setValue(schedule.id);
      await wrapper.get('.execution-lookup').trigger('submit');
      await flushPromises();
      expect(wrapper.text()).toContain('无法打开执行详情');
      await wrapper.get('.execution-lookup').trigger('submit');
      await flushPromises();
      expect(wrapper.text()).toContain('未找到该执行记录');
      expect(wrapper.find('[data-run-id="' + execution.id + '"]').exists()).toBe(true);
    } finally { wrapper.unmount(); }
  });

  it('后继执行按本步定义和原始计划独立导航，分别校验读取权限', async () => {
    for (const target of ['definition', 'schedule', 'none']) {
      const router = createRouter({ history: createMemoryHistory(), routes: [
        { name: 'host-job-executions', path: '/jobs/host-executions', component: HostJobExecutionsView },
        { name: 'host-jobs', path: '/jobs/host-definitions', component: HostJobExecutionsView },
        { name: 'host-job-schedules', path: '/jobs/host-schedules', component: HostJobExecutionsView }
      ] });
      const stepId = '01912345-6789-7abc-8def-0123456789af';
      getExecutionMock.mockReset().mockResolvedValueOnce({ ...execution, jobDefinitionId: stepId,
        jobScheduleId: schedule.id, triggerKind: 'cron', chainRootId: schedule.jobDefinitionId, chainStep: 2, chainLength: 2 });
      await router.push({ name: 'host-job-executions', query: { executionId: execution.id, keep: 'no' } });
      const wrapper = mountWithPermissions(['jobs.executions.read', ...(target === 'none' ? [] : ['jobs.' + target + 's.read'])],
        undefined, router);
      try {
        await flushPromises();
        const definition = document.querySelector<HTMLButtonElement>('[data-testid="job-current-definition"]');
        const plan = document.querySelector<HTMLButtonElement>('[data-testid="job-current-schedule"]');
        expect(!!definition).toBe(target === 'definition');
        expect(!!plan).toBe(target === 'schedule');
        if (target === 'none') continue;
        (definition ?? plan)!.click();
        await flushPromises();
        expect(router.currentRoute.value.query).toEqual(target === 'definition' ? { definitionId: stepId } : { scheduleId: schedule.id });
      } finally { wrapper.unmount(); }
    }
  });

  it('已定位的任务查看本任务历史时不提供无效的原地跳转', async () => {
    const router = createRouter({ history: createMemoryHistory(), routes: [
      { name: 'host-jobs', path: '/jobs/host-definitions', component: HostJobExecutionsView }
    ] });
    await router.push({ name: 'host-jobs', query: { definitionId: execution.jobDefinitionId } });
    getExecutionMock.mockReset().mockResolvedValueOnce(execution);
    const wrapper = mountWithPermissions(['jobs.executions.read', 'jobs.definitions.read', 'jobs.schedules.read'], undefined, router);
    try {
      await flushPromises();
      await wrapper.get('[data-testid="job-lookup-id"]').setValue(execution.id);
      await wrapper.get('.execution-lookup').trigger('submit');
      await flushPromises();
      expect(document.querySelector('[data-testid="job-copy-id"]')).toBeTruthy();
      expect(document.querySelector('[data-testid="job-current-definition"]')).toBeNull();
      expect(document.querySelector('[data-testid="job-current-schedule"]')).toBeNull();
    } finally { wrapper.unmount(); }
  });

  it('同页深链切换会取消前一条请求，重复参数不发请求，跳转不执行写操作', async () => {
    const router = createRouter({ history: createMemoryHistory(), routes: [
      { name: 'host-job-executions', path: '/jobs/host-executions', component: HostJobExecutionsView }
    ] });
    const go = (executionId: string | string[]) => router.push({ name: 'host-job-executions', query: { executionId } });
    await go([execution.id, schedule.id]);
    let finish!: (value: typeof execution) => void;
    getExecutionMock.mockReset().mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }))
      .mockResolvedValueOnce({ ...execution, id: schedule.id });
    vi.mocked(restartHostJobExecution).mockClear();
    const wrapper = mountWithPermissions(['jobs.executions.read'], undefined, router);
    try {
      await flushPromises();
      expect(getExecutionMock).not.toHaveBeenCalled();
      await go(execution.id);
      await flushPromises();
      await go(schedule.id);
      await flushPromises();
      expect(getExecutionMock.mock.calls[0][1]?.aborted).toBe(true);
      finish(execution);
      await flushPromises();
      expect(document.querySelector('.host-job-executions-detail')?.textContent).toContain(schedule.id);
      expect(restartHostJobExecution).not.toHaveBeenCalled();
    } finally { wrapper.unmount(); }
  });

  it('深链不能越过执行读取权限或嵌入的看板范围', async () => {
    const router = createRouter({ history: createMemoryHistory(), routes: [
      { name: 'host-job-executions', path: '/jobs/host-executions', component: HostJobExecutionsView }
    ] });
    await router.push({ name: 'host-job-executions', query: { executionId: execution.id } });
    getExecutionMock.mockReset();
    const denied = mountWithPermissions(['jobs.definitions.read'], undefined, router);
    await flushPromises();
    denied.unmount();
    const scoped = mountWithPermissions(['jobs.executions.read'], { fromUtc: execution.createdAtUtc, toUtc: execution.finishedAtUtc }, router);
    await flushPromises();
    expect(scoped.find('.execution-lookup').exists()).toBe(false);
    expect(getExecutionMock).not.toHaveBeenCalled();
    scoped.unmount();
  });

  it('无 read 权限时不加载执行记录', async () => {
    mountWithPermissions(['jobs.definitions.read']);
    await flushPromises();
    expect(listExecutionsMock).not.toHaveBeenCalled();
  });

  it('有 read 权限时加载列表', async () => {
    mountWithPermissions(['jobs.executions.read']);
    await flushPromises();
    expect(listExecutionsMock).toHaveBeenCalled();
    expect(listSchedulesMock).not.toHaveBeenCalled();
    expect(listDefinitionsMock).not.toHaveBeenCalled();
  });

  it('查询时把计划筛选参数发给服务端', async () => {
    const wrapper = mountWithPermissions(['jobs.executions.read', 'jobs.schedules.read']);
    await flushPromises();
    await wrapper
      .get('[data-testid="host-job-executions-filter-schedule"]')
      .findComponent({ name: 'ElSelect' })
      .setValue(schedule.id);
    await wrapper.get('[data-testid="host-job-executions-search"]').trigger('click');
    await flushPromises();
    expect(listExecutionsMock).toHaveBeenLastCalledWith(
      expect.objectContaining({
        jobScheduleId: schedule.id
      }), expect.any(AbortSignal)
    );
  });

  it('只看失败切换时保留计划筛选，手动刷新沿用已提交条件', async () => {
    const wrapper = mountWithPermissions(['jobs.executions.read', 'jobs.schedules.read']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-executions-filter-schedule"]')
      .findComponent({ name: 'ElSelect' }).setValue(schedule.id);
    const toggle = wrapper.get('[data-testid="job-filter-failures"]');
    await toggle.trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="job-refresh-now"]').trigger('click');
    await flushPromises();
    expect(listExecutionsMock.mock.calls.slice(1).map(([query]) => query)).toEqual([
      expect.objectContaining({ page: 1, jobScheduleId: schedule.id, status: 'failed' }),
      expect.objectContaining({ page: 1, jobScheduleId: schedule.id, status: 'failed' })
    ]);
    await toggle.trigger('click');
    expect(listExecutionsMock.mock.calls.at(-1)?.[0]).toMatchObject({ jobScheduleId: schedule.id, status: undefined });
    wrapper.unmount();
  });

  it.each(['pending', 'retry_due'] as const)('健康页队列 %s 在翻页、重置和刷新后仍按服务端分类', async queue => {
    listExecutionsMock.mockResolvedValue({ items: [], page: 1, pageSize: 20, total: 28 });
    const wrapper = mountWithPermissions(['jobs.executions.read'], undefined, undefined, queue);
    await flushPromises();
    expect(wrapper.find('[data-testid="job-execution-status-filter"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="job-filter-failures"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-job-executions-dates"]').exists()).toBe(false);
    wrapper.getComponent({ name: 'ElPagination' }).vm.$emit('current-change', 2);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-executions-reset"]').trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="job-refresh-now"]').trigger('click');
    await flushPromises();
    expect(listExecutionsMock.mock.calls.map(([query]) => query)).toEqual([1, 2, 1, 1].map(page =>
      expect.objectContaining({ status: queue, page })));
    wrapper.unmount();
  });

  it.each(['queued', 'retry_waiting', 'retry_due'])('执行记录按 %s 查询，重置后恢复全部历史', async status => {
    const wrapper = mountWithPermissions(['jobs.executions.read']);
    await flushPromises();
    await wrapper.get('[data-testid="job-execution-status-filter"]').findComponent({ name: 'ElSelect' }).setValue(status);
    await wrapper.get('[data-testid="host-job-executions-search"]').trigger('click');
    await flushPromises();
    expect(listExecutionsMock.mock.calls.at(-1)?.[0]).toMatchObject({ status, page: 1 });
    await wrapper.get('[data-testid="host-job-executions-reset"]').trigger('click');
    await flushPromises();
    expect(listExecutionsMock.mock.calls.at(-1)?.[0]?.status).toBeUndefined();
    wrapper.unmount();
  });

  it('看板窗口在重置和翻页后保持失败筛选', async () => {
    const range = { fromUtc: '2026-07-26T00:00:00Z', toUtc: '2026-07-27T00:00:00Z' };
    listExecutionsMock.mockResolvedValue({ items: [], page: 1, pageSize: 20, total: 28 });
    const wrapper = mountWithPermissions(['jobs.executions.read'], range);
    await flushPromises();
    expect(wrapper.find('[data-testid="job-filter-failures"]').exists()).toBe(false);
    wrapper.getComponent({ name: 'ElPagination' }).vm.$emit('current-change', 2);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-executions-reset"]').trigger('click');
    await flushPromises();
    expect(listExecutionsMock.mock.calls.map(([query]) => query)).toEqual([1, 2, 1].map(page =>
      expect.objectContaining({ ...range, status: 'failed', page })));
    wrapper.unmount();
  });

  it('本页概览分开显示待重试和失败，按执行 ID 打开真实时间线', async () => {
    const retry = { ...execution, status: 'pending' as const, finishedAtUtc: null, attemptCount: 2,
      nextAttemptAtUtc: '2026-07-26T00:01:01Z', errorMessage: 'internal response body' };
    listExecutionsMock.mockResolvedValue({ items: [retry, { ...execution, id: schedule.id, status: 'failed' }],
      page: 1, pageSize: 20, total: 98 });
    getExecutionMock.mockResolvedValueOnce(retry);
    const wrapper = mountWithPermissions(['jobs.executions.read']);
    await flushPromises();
    expect(wrapper.get('[data-testid="job-page-summary"]').text()).toBe('本页 2 条 · 成功 0 · 失败 1 · 待重试 1');
    await wrapper.get('[data-run-id="' + retry.id + '"]').trigger('click');
    await flushPromises();
    const timeline = document.body.querySelector('[data-testid="job-run-timeline"]');
    expect(Array.from(timeline!.querySelectorAll('time'), item => item.dateTime))
      .toEqual([retry.createdAtUtc, retry.startedAtUtc, retry.nextAttemptAtUtc]);
    expect(document.body.textContent).not.toContain('internal response body');
    expect(getExecutionMock).toHaveBeenCalledWith(retry.id, expect.any(AbortSignal));
    wrapper.unmount();
  });

  it('HTTP 写请求停止自动重发时保留错误码并提示核对目标系统', async () => {
    const blocked = { ...execution, status: 'failed' as const, errorMessage: 'jobs.http_write_replay_blocked' };
    listExecutionsMock.mockResolvedValue({ items: [blocked], page: 1, pageSize: 20, total: 1 });
    getExecutionMock.mockResolvedValueOnce(blocked);
    const wrapper = mountWithPermissions(['jobs.executions.read']);
    await flushPromises();
    await wrapper.get('[data-run-id="' + blocked.id + '"]').trigger('click');
    await flushPromises();
    const hint = document.querySelector('[data-testid="job-http-write-replay-blocked"]');
    expect(hint?.textContent).toContain('手动重跑前请核对目标系统');
    expect(hint?.parentElement?.textContent).toContain(blocked.errorMessage);
    wrapper.unmount();
  });

  it('首步成功后仍可追踪后续步骤，允许跨过已清理的记录直接查看失败原因', async () => {
    const root = { ...execution, chainRootId: execution.id, chainStep: 1, chainLength: 3,
      nextExecutionId: '01912345-6789-7abc-8def-0123456789d1' };
    const last = { ...root, chainStep: 3, nextExecutionId: null, previousExecutionId: root.nextExecutionId,
      id: '01912345-6789-7abc-8def-0123456789d2', jobDefinitionId: '01912345-6789-7abc-8def-0123456789d3',
      status: 'failed' as const, errorMessage: 'jobs.handler_failed' };
    const steps = [
      { jobDefinitionId: root.jobDefinitionId, executionId: root.id, status: root.status, attemptCount: 1 },
      { jobDefinitionId: schedule.id, executionId: null, status: 'unavailable' as const, attemptCount: null },
      { jobDefinitionId: last.jobDefinitionId, executionId: last.id, status: last.status, attemptCount: 1 }
    ];
    listExecutionsMock.mockResolvedValue({ items: [root], page: 1, pageSize: 20, total: 1 });
    getExecutionMock.mockReset().mockResolvedValueOnce({ ...root, chainSteps: [steps[0]!, steps[1]!,
      { ...steps[2]!, status: 'running' }] }).mockResolvedValueOnce({ ...root, chainSteps: steps })
      .mockResolvedValueOnce({ ...last, chainSteps: steps });
    const wrapper = mountWithPermissions(['jobs.executions.read']);
    await flushPromises();
    await wrapper.get('[data-run-id="' + root.id + '"]').trigger('click');
    await flushPromises();
    const progress = document.querySelector('[data-testid="job-chain-progress"]')!;
    const drawer = progress.closest('.el-drawer')!;
    expect(progress.textContent).toContain('记录不可用');
    expect(progress.textContent).toContain('执行中');
    expect(progress.querySelector<HTMLButtonElement>('[data-testid="job-chain-step-2"]')!.disabled).toBe(true);
    expect(drawer.querySelector('[data-testid="job-chain-next"]')).toBeNull();
    drawer.querySelector<HTMLButtonElement>('[data-testid="job-refresh-now"]')!.click();
    await flushPromises();
    expect(drawer.textContent).toContain('任务链已中止');
    expect(drawer.querySelector('[data-testid="job-refresh-now"]')).toBeNull();
    progress.querySelector<HTMLButtonElement>('[data-testid="job-chain-step-3"]')!.click();
    await flushPromises();
    expect(getExecutionMock.mock.calls.map(([id]) => id)).toEqual([root.id, root.id, last.id]);
    expect(drawer.textContent).toContain(last.errorMessage);
    expect(progress.querySelector('[aria-current="step"]')?.textContent).toContain('失败');
    // 同一计划下一轮即使步骤顺序相同，也不能替换当前详情。
    getExecutionMock.mockResolvedValueOnce({ ...root, chainSteps: steps, scheduledForUtc: '2026-07-27T00:00:00Z' });
    progress.querySelector<HTMLButtonElement>('[data-testid="job-chain-step-1"]')!.click();
    await flushPromises();
    expect(drawer.querySelector('[role="alert"]')).not.toBeNull();
    expect(drawer.textContent).toContain(last.errorMessage);
    expect(progress.querySelector('[aria-current="step"]')?.textContent).toContain('失败');
    expect(listDefinitionsMock).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('执行只读权限不显示重跑入口，计划派发前失败仅提示修复', async () => {
    for (const dispatch of [false, true]) {
      const row = { ...execution, status: 'failed' as const, jobScheduleId: dispatch ? schedule.id : null,
        attemptCount: dispatch ? 0 : 1 };
      listExecutionsMock.mockResolvedValue({ items: [row], page: 1, pageSize: 20, total: 1 });
      getExecutionMock.mockReset().mockResolvedValueOnce(row);
      const wrapper = mountWithPermissions(dispatch ? ['jobs.executions.read', 'jobs.definitions.trigger'] : ['jobs.executions.read']);
      await flushPromises();
      await wrapper.get('[data-run-id="' + row.id + '"]').trigger('click');
      await flushPromises();
      expect(document.querySelector('[data-testid="job-restart"]')).toBeNull();
      expect(document.body.textContent?.includes('计划派发失败')).toBe(dispatch);
      wrapper.unmount();
    }
  });

  it('取消确认不写入，提交结果不明时不自动补发或继续显示重跑按钮', async () => {
    const row = { ...execution, status: 'failed' as const };
    listExecutionsMock.mockResolvedValue({ items: [row], page: 1, pageSize: 20, total: 1 });
    getExecutionMock.mockReset().mockResolvedValue(row);
    const submit = vi.mocked(restartHostJobExecution).mockReset().mockRejectedValueOnce(new Error('offline'));
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockRejectedValueOnce('cancel').mockResolvedValueOnce(confirmed);
    const wrapper = mountWithPermissions(['jobs.executions.read', 'jobs.definitions.trigger']);
    try {
      await flushPromises();
      await wrapper.get('[data-run-id="' + row.id + '"]').trigger('click');
      await flushPromises();
      const restart = document.querySelector<HTMLButtonElement>('[data-testid="job-restart"]')!;
      restart.click();
      await flushPromises();
      expect(submit).not.toHaveBeenCalled();
      restart.click();
      restart.click();
      await flushPromises();
      expect(submit).toHaveBeenCalledExactlyOnceWith(row.id, expect.any(AbortSignal));
      expect(document.querySelector('[data-testid="job-restart"]')).toBeNull();
      expect(document.querySelector('.restart-actions')?.textContent).toContain('无法确认提交结果');
    } finally {
      confirm.mockRestore();
      wrapper.unmount();
    }
  });

  it('确认后复核期间撤销触发权限会取消请求，迟到响应不触发任务', async () => {
    const row = { ...execution, status: 'cancelled' as const };
    listExecutionsMock.mockResolvedValue({ items: [row], page: 1, pageSize: 20, total: 1 });
    let resolve!: (value: typeof row) => void;
    getExecutionMock.mockReset().mockResolvedValueOnce(row).mockImplementationOnce(() => new Promise(done => { resolve = done; }));
    const submit = vi.mocked(restartHostJobExecution).mockReset();
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockResolvedValueOnce(confirmed);
    const wrapper = mountWithPermissions(['jobs.executions.read', 'jobs.definitions.trigger']);
    try {
      await flushPromises();
      await wrapper.get('[data-run-id="' + row.id + '"]').trigger('click');
      await flushPromises();
      document.querySelector<HTMLButtonElement>('[data-testid="job-restart"]')!.click();
      await flushPromises();
      const session = useSessionStore();
      session.currentUser = { ...session.currentUser!, permissions: ['jobs.executions.read'] };
      expect(getExecutionMock.mock.calls[1]![1]?.aborted).toBe(true);
      resolve(row);
      await flushPromises();
      expect(submit).not.toHaveBeenCalled();
    } finally {
      confirm.mockRestore();
      wrapper.unmount();
    }
  });

  it('按需读取下页，切换定义后丢弃旧计划目录的迟到响应', async () => {
    let resolve!: (result: Awaited<ReturnType<typeof listHostJobSchedules>>) => void;
    listSchedulesMock.mockResolvedValueOnce({ items: [schedule], pageSize: 100, total: 101, page: 1 })
      .mockImplementationOnce(() => new Promise(done => { resolve = done; }));
    const wrapper = mountWithPermissions(['jobs.executions.read', 'jobs.definitions.read', 'jobs.schedules.read']);
    await flushPromises();
    const vm = wrapper.vm as unknown as {
      loadOptions: (kind: string) => Promise<void>;
      filterDefinitionId: string;
      onDefinitionFilterChange: () => void;
      schedules: typeof schedule[];
    };
    const loading = vm.loadOptions('schedules');
    expect(listSchedulesMock.mock.calls[1][0]?.page).toBe(2);
    vm.filterDefinitionId = schedule.jobDefinitionId;
    vm.onDefinitionFilterChange();
    expect(listSchedulesMock.mock.calls[1][1]?.aborted).toBe(true);
    expect(listSchedulesMock.mock.calls[2][0]).toMatchObject({ page: 1, jobDefinitionId: schedule.jobDefinitionId });
    resolve({ items: [{ ...schedule, id: 'old' }], pageSize: 100, page: 2, total: 101 });
    await loading;
    await flushPromises();
    expect(vm.schedules.map(item => item.id)).toEqual([schedule.id]);
    wrapper.unmount();
  });

  it('详情抽屉展示耗时并隐藏非机器码错误原文', async () => {
    getExecutionMock.mockResolvedValue({
      ...execution,
      status: 'failed',
      errorMessage: 'System.InvalidOperationException: upstream timeout',
      startedAtUtc: '2026-07-26T00:00:01Z',
      finishedAtUtc: '2026-07-26T00:00:03Z'
    });
    const wrapper = mountWithPermissions(['jobs.executions.read']);
    await flushPromises();
    await wrapper.findComponent({ name: 'ElTable' }).vm.$emit('row-click', execution);
    await flushPromises();
    expect(getExecutionMock).toHaveBeenCalledWith(execution.id, expect.any(AbortSignal));
    const drawer = document.body.querySelector('.host-job-executions-detail');
    expect(drawer?.textContent).toContain('失败原因不可展示');
    expect(drawer?.textContent).not.toContain('upstream timeout');
    expect(drawer?.textContent).toMatch(/2(\.00)? 秒|2000 毫秒/);
    wrapper.unmount();
  });

  const queue = [
    { ...execution, status: 'pending' as const, finishedAtUtc: null },
    { ...execution, id: schedule.id, status: 'running' as const, finishedAtUtc: null },
    { ...execution, id: schedule.jobDefinitionId, status: 'succeeded' as const }
  ];

  const failedRuns = [
    { ...execution, status: 'failed' as const },
    { ...execution, id: schedule.id, status: 'cancelled' as const }
  ];

  async function reviewRestarts() {
    listExecutionsMock.mockResolvedValue({ items: [...failedRuns, queue[2]!], page: 1, pageSize: 20, total: 3 });
    const wrapper = mountWithPermissions(['jobs.executions.read', 'jobs.definitions.trigger']);
    await flushPromises();
    await wrapper.get('[data-testid="job-select-cancellable"] input').setValue(true);
    expect(wrapper.find('[data-testid="job-cancel-selected"]').exists()).toBe(false);
    await wrapper.get('[data-testid="job-restart-selected"]').trigger('click');
    await flushPromises();
    expect(restartHostJobExecution).not.toHaveBeenCalled();
    return wrapper;
  }

  it('批量重跑提交前跳过状态已变化的执行并记录新执行', async () => {
    const [first, second] = failedRuns;
    const created = { ...execution, id: '01912345-6789-7abc-8def-0123456789af', status: 'pending' as const };
    const restart = vi.mocked(restartHostJobExecution).mockReset().mockResolvedValue(created);
    getExecutionMock.mockResolvedValueOnce(first!).mockResolvedValueOnce(second!)
      .mockResolvedValueOnce({ ...first!, status: 'succeeded' }).mockResolvedValueOnce(second!);
    const wrapper = await reviewRestarts();
    clickDialog('restart-confirm');
    await flushPromises();
    expect(restart).toHaveBeenCalledExactlyOnceWith(second!.id, expect.any(AbortSignal));
    const receipt = document.querySelector('[data-testid="job-batch-restart-results"]');
    expect(receipt?.textContent).toContain('未提交');
    expect(receipt?.textContent).toContain(created.id);
    wrapper.unmount();
  });

  it('批量重跑的提交结果未知时停止后续请求', async () => {
    const [first, second] = failedRuns;
    const restart = vi.mocked(restartHostJobExecution).mockReset().mockRejectedValue(new Error('offline'));
    getExecutionMock.mockResolvedValueOnce(first!).mockResolvedValueOnce(second!).mockResolvedValueOnce(first!);
    const wrapper = await reviewRestarts();
    clickDialog('restart-confirm');
    await flushPromises();
    expect(restart).toHaveBeenCalledExactlyOnceWith(first!.id, expect.any(AbortSignal));
    const receipt = document.querySelector('[data-testid="job-batch-restart-results"]');
    expect(receipt?.textContent).toContain('结果未知');
    expect(receipt?.textContent).toContain('未提交');
    expect(getExecutionMock).toHaveBeenCalledTimes(3);
    wrapper.unmount();
  });

  it('仅有取消权限时无法选择待重跑记录', async () => {
    listExecutionsMock.mockResolvedValue({ items: failedRuns, page: 1, pageSize: 20, total: 2 });
    const wrapper = mountWithPermissions(['jobs.executions.read', 'jobs.executions.cancel']);
    await flushPromises();
    expect(wrapper.find('[data-testid="job-mark-run"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="job-restart-selected"]').exists()).toBe(false);
    wrapper.unmount();
  });

  async function reviewQueue() {
    listExecutionsMock.mockResolvedValue({ items: queue, page: 1, pageSize: 20, total: 3 });
    const wrapper = mountWithPermissions(['jobs.executions.read', 'jobs.executions.cancel']);
    await flushPromises();
    expect(wrapper.findAll('[data-testid="job-mark-run"]')).toHaveLength(2);
    await wrapper.get('[data-testid="job-select-cancellable"] input').setValue(true);
    await flushPromises();
    await wrapper.get('[data-testid="job-cancel-selected"]').trigger('click');
    await flushPromises();
    expect(cancelHostJobExecution).not.toHaveBeenCalled();
    return wrapper;
  }

  function clickDialog(key: string) {
    const button = document.querySelector<HTMLButtonElement>('[data-testid="job-batch-' + key + '"]');
    expect(button).not.toBeNull();
    button!.click();
  }

  it('执行只读权限不创建单条和批量取消控件', async () => {
    listExecutionsMock.mockResolvedValue({ items: queue, page: 1, pageSize: 20, total: 3 });
    const wrapper = mountWithPermissions(['jobs.executions.read']);
    await flushPromises();
    for (const key of ['job-mark-run', 'job-select-cancellable', 'job-cancel-selected', 'host-job-executions-cancel']) {
      expect(wrapper.find('[data-testid="' + key + '"]').exists()).toBe(false);
    }
    wrapper.unmount();
  });

  it('勾选暂停自动刷新并在清除选择后按原间隔恢复', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    listExecutionsMock.mockResolvedValue({ items: queue, page: 1, pageSize: 20, total: 3 });
    const wrapper = mountWithPermissions(['jobs.executions.read', 'jobs.executions.cancel']);
    try {
      await flushPromises();
      await wrapper.get('[data-testid="job-refresh-interval"]').findComponent({ name: 'ElSelect' }).setValue(5);
      await wrapper.get('[data-testid="job-select-cancellable"] input').setValue(true);
      await vi.advanceTimersByTimeAsync(11000);
      expect(listExecutionsMock).toHaveBeenCalledTimes(1);
      await wrapper.get('[data-testid="job-unselect"]').trigger('click');
      await vi.advanceTimersByTimeAsync(5100);
      expect(listExecutionsMock).toHaveBeenCalledTimes(2);
    } finally { wrapper.unmount(); vi.useRealTimers(); }
  });

  it('返回核对不提交，翻页后清空选择', async () => {
    const wrapper = await reviewQueue();
    try {
      clickDialog('dismiss');
      await flushPromises();
      expect(cancelHostJobExecution).not.toHaveBeenCalled();
      expect(wrapper.get('[data-testid="job-cancel-selected"]').text()).toContain('2');
      wrapper.getComponent({ name: 'ElPagination' }).vm.$emit('current-change', 2);
      await flushPromises();
      expect(wrapper.find('[data-testid="job-cancel-selected"]').exists()).toBe(false);
    } finally { wrapper.unmount(); }
  });

  const batchElement = (key: string) => document.querySelector('[data-testid="job-batch-' + key + '"]');

  it('队列清空后可再打开最近结果，查询未决项不重发取消且保留原回执', async () => {
    const wrapper = await reviewQueue();
    try {
      vi.mocked(cancelHostJobExecution).mockResolvedValueOnce({ ...queue[0], status: 'cancelled' })
        .mockResolvedValueOnce({ ...queue[1], status: 'cancelling' });
      listExecutionsMock.mockResolvedValue({ items: [], page: 1, pageSize: 20, total: 0 });
      clickDialog('confirm');
      await flushPromises();
      expect(getExecutionMock).not.toHaveBeenCalled();
      clickDialog('dismiss');
      await flushPromises();
      await wrapper.get('[data-testid="host-job-executions-reset"]').trigger('click');
      await flushPromises();
      await wrapper.get('[data-testid="job-last-batch"]').trigger('click');
      await flushPromises();
      expect(batchElement('confirm')).toBeNull();
      getExecutionMock.mockResolvedValueOnce({ ...queue[1], status: 'cancelling' })
        .mockResolvedValueOnce({ ...queue[1], status: 'cancelled' });
      clickDialog('check');
      await flushPromises();
      expect(batchElement('checked')?.textContent).toContain('取消中');
      clickDialog('check');
      await flushPromises();
      expect(batchElement('checked')?.textContent).toContain('已取消');
      expect(batchElement('result')?.textContent).toContain('已请求停止 1');
      expect(batchElement('check')).toBeNull();
      expect(getExecutionMock.mock.calls.map(call => call[0])).toEqual([queue[1].id, queue[1].id]);
      expect(cancelHostJobExecution).toHaveBeenCalledTimes(2);
    } finally { wrapper.unmount(); }
  });

  it('丢失回执后只读核对原记录，不探测未提交项，不把成功执行标为取消成功', async () => {
    const wrapper = await reviewQueue();
    try {
      vi.mocked(cancelHostJobExecution).mockRejectedValueOnce(new Error('lost'));
      clickDialog('confirm');
      await flushPromises();
      getExecutionMock.mockResolvedValueOnce({ ...queue[0], status: 'succeeded' });
      clickDialog('check');
      await flushPromises();
      expect(getExecutionMock).toHaveBeenCalledExactlyOnceWith(queue[0].id, expect.any(AbortSignal));
      expect(batchElement('checked')?.textContent).toContain('成功');
      expect(batchElement('result')?.textContent).toContain('结果未知 1 · 未提交 1');
      expect(batchElement('check')).toBeNull();
      expect(cancelHostJobExecution).toHaveBeenCalledTimes(1);
    } finally { wrapper.unmount(); }
  });

  it('核对中断保留前面的终态，再次核对跳过已完成记录，区分已清理和临时错误', async () => {
    const wrapper = await reviewQueue();
    try {
      vi.mocked(cancelHostJobExecution).mockRejectedValueOnce({ status: 409, code: 'jobs.execution_not_cancellable' })
        .mockResolvedValueOnce({ ...queue[1], status: 'cancelling' });
      clickDialog('confirm');
      await flushPromises();
      getExecutionMock.mockResolvedValueOnce({ ...queue[0], status: 'failed' })
        .mockRejectedValueOnce({ status: 404, code: 'gateway.error', detail: 'private body' })
        .mockRejectedValueOnce({ status: 404, code: 'jobs.execution_not_found' });
      clickDialog('check');
      await flushPromises();
      expect(batchElement('review')?.textContent).toContain('核对中断');
      expect(batchElement('review')?.textContent).not.toContain('private body');
      clickDialog('check');
      await flushPromises();
      expect(batchElement('review')?.textContent).toContain('记录不存在或已清理');
      expect(batchElement('review')?.textContent).not.toContain('核对中断');
      expect(batchElement('check')).toBeNull();
      expect(getExecutionMock.mock.calls.map(call => call[0])).toEqual([queue[0].id, queue[1].id, queue[1].id]);
    } finally { wrapper.unmount(); }
  });

  it('核对拒绝 ID 或任务不符的响应，停止剩余查询', async () => {
    const wrapper = await reviewQueue();
    try {
      vi.mocked(cancelHostJobExecution).mockResolvedValueOnce({ ...queue[0], status: 'cancelling' })
        .mockResolvedValueOnce({ ...queue[1], status: 'cancelling' });
      clickDialog('confirm');
      await flushPromises();
      getExecutionMock.mockResolvedValueOnce({ ...queue[0], jobDefinitionId: schedule.id, status: 'cancelled' });
      clickDialog('check');
      await flushPromises();
      expect(batchElement('checked')?.textContent).toContain('无法确认');
      expect(getExecutionMock).toHaveBeenCalledTimes(1);
    } finally { wrapper.unmount(); }
  });

  it.each(['close', 'revoke'])('核对中途 %s 时中断读取，迟到结果不能污染下一次打开', async action => {
    const wrapper = await reviewQueue();
    try {
      vi.mocked(cancelHostJobExecution).mockResolvedValueOnce({ ...queue[0], status: 'cancelling' })
        .mockResolvedValueOnce({ ...queue[1], status: 'cancelling' });
      clickDialog('confirm');
      await flushPromises();
      let resolve!: (value: Awaited<ReturnType<typeof getHostJobExecution>>) => void;
      getExecutionMock.mockImplementationOnce(() => new Promise(done => { resolve = done; }));
      clickDialog('check');
      clickDialog('check');
      await flushPromises();
      expect(getExecutionMock).toHaveBeenCalledTimes(1);
      if (action === 'revoke') {
        const session = useSessionStore();
        session.currentUser = { ...session.currentUser!, permissions: ['jobs.executions.read'] };
      } else clickDialog('dismiss');
      await flushPromises();
      expect(getExecutionMock.mock.calls[0][1]?.aborted).toBe(true);
      resolve({ ...queue[0], status: 'cancelled' });
      await flushPromises();
      expect(getExecutionMock).toHaveBeenCalledTimes(1);
      if (action === 'close') {
        await wrapper.get('[data-testid="job-last-batch"]').trigger('click');
        await flushPromises();
        expect(batchElement('checked')).toBeNull();
        expect(batchElement('check')?.textContent).toContain('2');
      } else {
        expect(wrapper.find('[data-testid="job-last-batch"]').exists()).toBe(false);
        expect(batchElement('review')).toBeNull();
      }
    } finally { wrapper.unmount(); }
  });

  it('单项冲突不阻断后续，结果按执行 ID 展示且不泄露服务端正文', async () => {
    const wrapper = await reviewQueue();
    try {
      vi.mocked(cancelHostJobExecution)
        .mockRejectedValueOnce({ status: 409, code: 'jobs.execution_not_cancellable', detail: 'private payload' })
        .mockResolvedValueOnce({ ...queue[1], status: 'cancelling' });
      clickDialog('confirm');
      await flushPromises();
      expect(vi.mocked(cancelHostJobExecution).mock.calls.map(call => call[0])).toEqual([queue[0].id, queue[1].id]);
      const result = document.querySelector('[data-testid="job-batch-review"]')!.textContent;
      expect(result).toContain('已请求停止 1');
      expect(result).toContain('失败 1');
      expect(result).toContain('jobs.execution_not_cancellable');
      expect(result).not.toContain('private payload');
      expect(listExecutionsMock).toHaveBeenCalledTimes(2);
      expect(wrapper.find('[data-testid="job-cancel-selected"]').exists()).toBe(false);
    } finally { wrapper.unmount(); }
  });

  it.each(['lost', 'wrong-id', 'forbidden', 'gateway'])('取消遇到 %s 时停止后续请求且不自动补发', async kind => {
    const wrapper = await reviewQueue();
    try {
      const cancel = vi.mocked(cancelHostJobExecution);
      if (kind === 'wrong-id') cancel.mockResolvedValueOnce({ ...queue[1], status: 'cancelled' });
      else if (kind === 'gateway') cancel.mockRejectedValueOnce({ status: 404, code: 'unexpected private content' });
      else cancel.mockRejectedValueOnce(kind === 'lost' ? new Error('connection lost') : { status: 403, code: 'authorization.permission_denied' });
      clickDialog('confirm');
      await flushPromises();
      expect(cancel).toHaveBeenCalledTimes(1);
      const result = document.querySelector('[data-testid="job-batch-result"]')!.textContent;
      expect(result).toContain('未提交 1');
      expect(document.querySelector('[data-testid="job-batch-review"]')!.textContent).not.toContain('unexpected private content');
      expect(result).toContain(kind === 'forbidden' ? '失败 1' : '结果未知 1');
    } finally { wrapper.unmount(); }
  });

  it.each(['stop', 'revoke'])('批量取消串行提交，途中 %s 不再发下一条', async action => {
    const wrapper = await reviewQueue();
    try {
      let finish!: (value: Awaited<ReturnType<typeof cancelHostJobExecution>>) => void;
      const cancel = vi.mocked(cancelHostJobExecution).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
      clickDialog('confirm');
      clickDialog('confirm');
      await flushPromises();
      expect(cancel).toHaveBeenCalledTimes(1);
      if (action === 'revoke') {
        const session = useSessionStore();
        session.currentUser = { ...session.currentUser!, permissions: ['jobs.executions.read'] };
      } else clickDialog('stop');
      expect(cancel.mock.calls[0][1]?.aborted).toBe(action === 'revoke');
      finish({ ...queue[0], status: 'cancelled' });
      await flushPromises();
      expect(cancel).toHaveBeenCalledTimes(1);
      const result = document.querySelector('[data-testid="job-batch-result"]');
      if (action === 'revoke') expect(result).toBeNull();
      else {
        expect(result?.textContent).toContain('已取消 1');
        expect(result?.textContent).toContain('未提交 1');
      }
    } finally { wrapper.unmount(); }
  });

  it('有 cancel 权限且执行中记录显示取消按钮', async () => {
    listExecutionsMock.mockResolvedValue({
      items: [{ ...execution, status: 'running' }],
      page: 1,
      pageSize: 20,
      total: 1
    });
    const wrapper = mountWithPermissions(['jobs.executions.read', 'jobs.executions.cancel']);
    await flushPromises();
    expect(wrapper.get('[data-testid="host-job-executions-cancel"]').text())
      .toContain('取消');
    wrapper.unmount();
  });
});
