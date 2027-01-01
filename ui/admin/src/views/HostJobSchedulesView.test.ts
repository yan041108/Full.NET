import { beforeEach, describe, expect, it, vi } from 'vitest';
import { createMemoryHistory, createRouter, routerKey, type Router } from 'vue-router';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import HostJobSchedulesView from './HostJobSchedulesView.vue';
import { listHostJobExecutions } from '../api/host-jobs';
import { useSessionStore } from '../auth/session';
import {
  batchPauseHostJobSchedules,
  createHostJobSchedule,
  listHostJobScheduleDefinitionOptions,
  getHostJobSchedule,
  listHostJobSchedules,
  previewHostJobScheduleCron,
  updateHostJobSchedule,
  pauseHostJobSchedule,
  resetHostJobScheduleCounters,
  triggerHostJobSchedule,
  deleteHostJobSchedule
} from '../api/host-job-schedules';

vi.mock('../api/host-job-schedules', () => ({
  batchPauseHostJobSchedules: vi.fn(),
  batchResumeHostJobSchedules: vi.fn(),
  createHostJobSchedule: vi.fn(),
  deleteHostJobSchedule: vi.fn(),
  listHostJobScheduleDefinitionOptions: vi.fn(),
  getHostJobSchedule: vi.fn(),
  listHostJobSchedules: vi.fn(),
  pauseHostJobSchedule: vi.fn(),
  previewHostJobScheduleCron: vi.fn(),
  resumeHostJobSchedule: vi.fn(),
  resetHostJobScheduleCounters: vi.fn(),
  triggerHostJobSchedule: vi.fn(),
  updateHostJobSchedule: vi.fn()
}));

vi.mock('../api/host-jobs', () => ({
  listHostJobExecutions: vi.fn(async () => ({ items: [], page: 1, pageSize: 20, total: 0 }))
}));

const definitionOptionsMock = vi.mocked(listHostJobScheduleDefinitionOptions);
const schedulesMock = vi.mocked(listHostJobSchedules);

const definitionOption = {
  id: '01912345-6789-7abc-8def-0123456789ab',
  jobKey: 'jobs.ping',
  handlerKind: 'ping',
  displayName: 'enabled-job'
};

// 中文注释：HostJobSchedule 5 个新增字段与 C# JobSchedule 公共契约对齐：
// numberOfRuns/numberOfErrors 为累计执行统计，startTime/endTime 为调度窗口，args 为 JSON 参数字符串或 null
const enabledSchedule = {
  id: '01912345-6789-7abc-8def-0123456789ac',
  jobDefinitionId: definitionOption.id,
  jobDefinitionJobKey: definitionOption.jobKey,
  jobDefinitionDisplayName: definitionOption.displayName,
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

function mountWithPermissions(permissions: string[], router?: Router) {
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
  return mount(HostJobSchedulesView, { global: { plugins: [pinia], provide: router ? { [routerKey]: router } : {} } });
}

describe('Vue Host 任务计划页', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    definitionOptionsMock.mockReset().mockResolvedValue([definitionOption]);
    schedulesMock.mockReset().mockResolvedValue({
      items: [enabledSchedule],
      page: 1,
      pageSize: 20,
      total: 1
    });
  });

  it('按计划立即执行需单独授权且只显示在启用且未完成的计划', async () => {
    const selector = '[data-testid="host-job-schedules-trigger"]';
    schedulesMock.mockResolvedValue({ items: [enabledSchedule, { ...enabledSchedule, id: 'paused', isEnabled: false },
      { ...enabledSchedule, id: 'done', completedAtUtc: enabledSchedule.createdAtUtc }], page: 1, pageSize: 20, total: 3 });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.update']);
    try {
      await flushPromises();
      expect(wrapper.find(selector).exists()).toBe(false);
      useSessionStore().currentUser!.permissions = ['jobs.schedules.read', 'jobs.definitions.trigger'];
      await flushPromises();
      expect(wrapper.findAll(selector)).toHaveLength(1);
      await wrapper.get(selector).trigger('click');
      useSessionStore().currentUser!.permissions = ['jobs.schedules.read'];
      await flushPromises();
      (wrapper.vm as unknown as { confirmChange(): void }).confirmChange();
      expect(triggerHostJobSchedule).not.toHaveBeenCalled();
    } finally { wrapper.unmount(); }
  });

  it('手动提交经确认，断线重试沿用请求标识，收到回执后下次提交才生成新标识', async () => {
    const id = crypto.randomUUID();
    const trigger = vi.mocked(triggerHostJobSchedule).mockReset().mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValue({ id, jobDefinitionId: enabledSchedule.jobDefinitionId, jobScheduleId: null, triggerKind: 'manual',
        status: 'pending', scheduledForUtc: null, errorMessage: null, startedAtUtc: null, finishedAtUtc: null,
        nextAttemptAtUtc: null, attemptCount: 0, createdAtUtc: enabledSchedule.createdAtUtc });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.definitions.trigger', 'jobs.executions.read']);
    try {
      await flushPromises();
      for (let index = 0; index < 3; index++) {
        await wrapper.get('[data-testid="host-job-schedules-trigger"]').trigger('click');
        expect(trigger).toHaveBeenCalledTimes(index);
        (wrapper.vm as unknown as { confirmChange(): void }).confirmChange();
        await flushPromises();
      }
      expect(trigger).toHaveBeenCalledTimes(3);
      expect(trigger.mock.calls[0][1]).toBe(trigger.mock.calls[1][1]);
      expect(trigger.mock.calls[2][1]).not.toBe(trigger.mock.calls[1][1]);
      expect(wrapper.get('[data-testid="schedule-run-result"] a').attributes('href')).toContain(id);
    } finally { wrapper.unmount(); }
  });

  it('按来源 ID 单独读取，拒绝重复参数和已过期结果，清除定位后才读取列表', async () => {
    const router = createRouter({ history: createMemoryHistory(), routes: [
      { name: 'host-job-schedules', path: '/jobs/host-schedules', component: HostJobSchedulesView }
    ] });
    const item = enabledSchedule;
    const go = (scheduleId: string | string[]) => router.push({ name: 'host-job-schedules', query: { scheduleId, keep: 'yes' } });
    await go([item.id, item.id]);
    let finish!: (value: typeof item) => void;
    const read = vi.mocked(getHostJobSchedule).mockReset()
      .mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }))
      .mockRejectedValueOnce({ status: 404, title: 'Missing', code: 'jobs.schedule_not_found' })
      .mockResolvedValueOnce(item);
    const wrapper = mountWithPermissions(['jobs.schedules.read'], router);
    try {
      await flushPromises();
      expect(wrapper.get('[data-testid="job-target"]').text()).toContain('ID 无效');
      expect(read).not.toHaveBeenCalled();
      await go(item.id.toUpperCase());
      expect(read).toHaveBeenCalledWith(item.id, expect.any(AbortSignal));
      await go('01912345-6789-7abc-8def-0123456789af');
      expect(read.mock.calls[0][1]?.aborted).toBe(true);
      finish(item);
      await flushPromises();
      expect(wrapper.text()).toContain('此配置已删除或不存在');
      expect(wrapper.text()).not.toContain('enabled-job');
      await go(item.id);
      await flushPromises();
      expect(wrapper.text()).toContain('enabled-job');
      expect(schedulesMock).not.toHaveBeenCalled();
      await wrapper.get('[data-testid="job-target-clear"]').trigger('click');
      await flushPromises();
      expect(router.currentRoute.value.query).toEqual({ keep: 'yes' });
      expect(schedulesMock).toHaveBeenCalledOnce();
    } finally { wrapper.unmount(); }
  });

  it('复制已完成计划时固定首步、保留后继和策略，并按新计划次数预览及暂停创建', async () => {
    const nextId = '01912345-6789-7abc-8def-0123456789af';
    const source = { ...enabledSchedule, isEnabled: false, numberOfRuns: 3, completedAtUtc: '2026-01-02T00:00:00Z',
      description: '日终汇总', successorIds: [nextId], policy: { maxRuns: 3, retryCount: 0 } };
    schedulesMock.mockResolvedValueOnce({ items: [source], total: 1, page: 1, pageSize: 20 });
    vi.mocked(createHostJobSchedule).mockResolvedValueOnce({ ...enabledSchedule, isEnabled: false });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.create']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-copy"]').trigger('click');
    await flushPromises();
    expect(wrapper.find('[data-testid="host-job-schedules-definition"]').exists()).toBe(false);
    expect(wrapper.text()).toContain('恢复前不会派发');
    expect(vi.mocked(previewHostJobScheduleCron).mock.calls.at(-1)?.[3]?.occurrenceCount).toBe(3);
    await wrapper.get('.schedule-fields').trigger('submit');
    await flushPromises();
    expect(createHostJobSchedule).toHaveBeenCalledExactlyOnceWith({
      jobDefinitionId: source.jobDefinitionId, triggerKind: 'cron', timeZoneId: 'UTC', misfirePolicy: 'skip',
      cronExpression: source.cronExpression, oneTimeAtUtc: null, startTime: null, endTime: null, args: null,
      description: '日终汇总', successorIds: [nextId], policy: expect.objectContaining({ maxRuns: 3, retryCount: 0 }), startPaused: true
    }, expect.any(AbortSignal));
    expect(updateHostJobSchedule).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('预览编辑中的窗口，只请求剩余次数，修改结束时间重新请求', async () => {
    const item = { ...enabledSchedule, numberOfRuns: 8, policy: { maxRuns: 10 }, startTime: '2099-01-01T00:00:00.1234567Z' };
    schedulesMock.mockResolvedValueOnce({ items: [item], total: 1, page: 1, pageSize: 20 });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.create', 'jobs.schedules.update']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-edit"]').trigger('click');
    await flushPromises();
    expect(vi.mocked(previewHostJobScheduleCron).mock.calls.at(-1)?.[3]).toMatchObject({
      startTime: item.startTime, occurrenceCount: 2
    });
    await wrapper.get('[data-testid="host-job-schedules-end-time"]').setValue('2099-01-02T11:20');
    await flushPromises();
    const params = vi.mocked(previewHostJobScheduleCron).mock.calls.at(-1)?.[3];
    expect(Date.parse(params!.endTime!)).toBe(Date.parse('2099-01-02T11:20Z'));
    wrapper.unmount();
  });

  it('缺少任务定义修改权限时不允许复制带参数的计划', async () => {
    schedulesMock.mockResolvedValueOnce({ items: [{ ...enabledSchedule, args: '{}' }], total: 1, page: 1, pageSize: 20 });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.create']);
    await flushPromises();
    expect(wrapper.find('[data-testid="host-job-schedules-copy"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it('即使有修改任务定义权限，Ping 计划也不接受参数', async () => {
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.create', 'jobs.definitions.update']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-create"]').trigger('click');
    await flushPromises();
    expect(wrapper.get<HTMLInputElement>('[data-testid="host-job-schedules-args"]').element.disabled).toBe(true);
    expect(wrapper.text()).toContain('Ping 请留空');
    wrapper.unmount();
  });

  it('仅有编辑权限时可以修改时间，但不会重写或清空后继', async () => {
    const existing = { ...enabledSchedule, successorIds: ['01912345-6789-7abc-8def-0123456789af'] };
    schedulesMock.mockResolvedValue({ items: [existing], page: 1, pageSize: 20, total: 1 });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.update']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-edit"]').trigger('click');
    expect(wrapper.get('[data-testid="schedule-chain-step"]').text()).toContain(existing.successorIds[0]);
    expect(wrapper.find('[data-testid="schedule-chain-configure"]').exists()).toBe(false);
    expect(definitionOptionsMock).not.toHaveBeenCalled();
    await wrapper.get('.schedule-fields').trigger('submit');
    await flushPromises();
    expect(vi.mocked(updateHostJobSchedule).mock.calls[0][1].successorIds).toBeUndefined();
    wrapper.unmount();
  });

  it('后继目录排除首步和重复项，调整顺序后按选定顺序提交', async () => {
    const second = { ...definitionOption, id: '01912345-6789-7abc-8def-0123456789ae', jobKey: 'jobs.second' };
    const third = { ...definitionOption, id: '01912345-6789-7abc-8def-0123456789af', jobKey: 'jobs.third' };
    definitionOptionsMock.mockResolvedValue([definitionOption, second, third]);
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.create', 'jobs.schedules.update']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-edit"]').trigger('click');
    await wrapper.get('[data-testid="schedule-chain-configure"]').trigger('click');
    await flushPromises();
    const select = wrapper.get('[data-testid="schedule-chain-add"]').findComponent({ name: 'ElSelect' });
    for (const id of [definitionOption.id, second.id, second.id, third.id]) {
      select.vm.$emit('change', id);
    }
    await flushPromises();
    const steps = wrapper.findAll('[data-testid="schedule-chain-step"]');
    expect(steps).toHaveLength(2);
    await steps[1].get('button[aria-label="上移"]').trigger('click');
    await wrapper.get('.schedule-fields').trigger('submit');
    await flushPromises();
    expect(vi.mocked(updateHostJobSchedule).mock.calls[0][1].successorIds).toEqual([third.id, second.id]);
    wrapper.unmount();
  });

  it('定义目录失败不清空已有计划，重读目录不触发列表或写入', async () => {
    definitionOptionsMock.mockRejectedValueOnce(new Error('unavailable'));
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.create', 'jobs.schedules.pause']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-create"]').trigger('click');
    await flushPromises();
    const status = () => wrapper.find('[data-testid="host-job-schedules-definitions-status"]');
    const submit = () => wrapper.get<HTMLButtonElement>('[data-testid="host-job-schedules-submit"]').element;
    expect(status().text()).toContain('任务定义加载失败');
    expect(wrapper.get<HTMLButtonElement>('[data-testid="host-job-schedules-pause"]').element.disabled).toBe(false);
    expect(submit().disabled).toBe(true);
    definitionOptionsMock.mockResolvedValueOnce([]);
    await status().get('button').trigger('click');
    await flushPromises();
    expect(status().text()).toContain('暂无可用的任务定义');
    await status().get('button').trigger('click');
    await flushPromises();
    expect(status().exists()).toBe(false);
    expect(submit().disabled).toBe(false);
    expect(schedulesMock).toHaveBeenCalledOnce();
    expect(pauseHostJobSchedule).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('目录慢时允许编辑已有计划，迟到的默认定义不替换编辑目标', async () => {
    let resolve!: (options: typeof definitionOption[]) => void;
    definitionOptionsMock.mockImplementationOnce(() => new Promise(done => { resolve = done; }));
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.create', 'jobs.schedules.update']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-create"]').trigger('click');
    await wrapper.get('.schedule-fields .art-form-actions button').trigger('click');
    await wrapper.get('[data-testid="host-job-schedules-edit"]').trigger('click');
    expect(wrapper.get<HTMLButtonElement>('[data-testid="host-job-schedules-submit"]').element.disabled).toBe(false);
    resolve([{ ...definitionOption, id: '01912345-6789-7abc-8def-0123456789dd' }]);
    await flushPromises();
    await wrapper.get('form').trigger('submit');
    await flushPromises();
    expect(vi.mocked(updateHostJobSchedule).mock.calls[0][0]).toBe(enabledSchedule.id);
    wrapper.unmount();
  });

  it('翻页与暂停后的读回不使用尚未提交的筛选条件', async () => {
    schedulesMock.mockResolvedValue({ items: [enabledSchedule], page: 1, pageSize: 20, total: 23 });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.pause']);
    await flushPromises();
    const field = wrapper.get('[data-testid="host-job-schedules-filter-search"]');
    await field.setValue(' ping ');
    await wrapper.get('.art-filter-row').trigger('submit');
    await flushPromises();
    await field.setValue('尚未提交');
    schedulesMock.mockResolvedValue({ items: [enabledSchedule], page: 2, pageSize: 20, total: 23 });
    await wrapper.get('.btn-next').trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-pause"]').trigger('click');
    await flushPromises();
    expect(schedulesMock.mock.calls.slice(1).map(([params]) => [params?.page, params?.search]))
      .toEqual([[1, 'ping'], [2, 'ping'], [2, 'ping']]);
    expect((field.element as HTMLInputElement).value).toBe('尚未提交');
    wrapper.unmount();
  });

  it('区分达到失败阈值、普通暂停和完成的计划，不将暂停前的时间当成下一次执行', async () => {
    const paused = { ...enabledSchedule, isEnabled: false, policy: { maxConsecutiveFailures: 2 }, failureStreak: 2 };
    schedulesMock.mockResolvedValueOnce({
      items: [paused, { ...paused, id: 'ordinary', failureStreak: 1 },
        { ...paused, id: 'finished', completedAtUtc: '2026-11-01T00:00:00Z' }],
      total: 3, page: 1, pageSize: 20
    });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.resume']);
    await flushPromises();
    expect(wrapper.find('[data-testid="host-job-schedules-reset"]').exists()).toBe(false);
    expect(wrapper.findAll('[data-testid="schedule-failure-limit"]')).toHaveLength(1);
    expect(wrapper.findAll('[data-testid="host-job-schedules-resume"]')).toHaveLength(2);
    expect(wrapper.get('.host-job-schedules-list').text()).toContain('恢复后调度');
    expect(wrapper.get('.host-job-schedules-list').text()).toContain('已完成');
    wrapper.unmount();
  });

  it('累计失败达到上限时仅允许调整或重置，不提供单项或批量恢复', async () => {
    const exhausted = { ...enabledSchedule, isEnabled: false, numberOfErrors: 4, numberOfRuns: 6, failureStreak: 1,
      policy: { maxTotalFailures: 4, maxConsecutiveFailures: 3 } };
    schedulesMock.mockResolvedValueOnce({
      items: [exhausted, { ...exhausted, id: 'under-limit', numberOfErrors: 3 },
        { ...exhausted, id: 'finished', completedAtUtc: '2026-11-01T00:00:00Z' }],
      total: 3, page: 1, pageSize: 20
    });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.resume', 'jobs.schedules.reset']);
    await flushPromises();
    expect(wrapper.findAll('[data-testid="schedule-total-failure-limit"]')).toHaveLength(1);
    expect(wrapper.findAll('[data-testid="host-job-schedules-resume"]')).toHaveLength(1);
    expect(wrapper.findAll('[data-testid="host-job-schedules-select"]')).toHaveLength(1);
    expect(wrapper.findAll('[data-testid="host-job-schedules-reset"]')).toHaveLength(3);
    expect(wrapper.text()).toContain('提高或移除累计失败阈值');
    wrapper.unmount();
  });

  it('批量冲突按 ID 匹配新旧状态，重新选择排除成功项和已暂停项，用户确认提交后才使用新版本', async () => {
    const first = enabledSchedule;
    const second = { ...first, id: 'second' };
    const third = { ...first, id: 'third' };
    const current = { ...first, version: 7, cronExpression: '0 10 * * *' };
    schedulesMock.mockResolvedValueOnce({ items: [first, second, third], total: 3, page: 1, pageSize: 20 })
      .mockResolvedValueOnce({ items: [{ ...third, isEnabled: false }, current, { ...second, isEnabled: false }],
        total: 3, page: 1, pageSize: 20 });
    const conflict = (scheduleId: string) => ({ scheduleId, succeeded: false, schedule: null,
      errorCode: 'jobs.schedule_concurrency_conflict', message: 'internal-only' });
    const success = { scheduleId: third.id, succeeded: true, schedule: null, errorCode: null, message: null };
    vi.mocked(batchPauseHostJobSchedules).mockResolvedValueOnce({
      succeededCount: 1, results: [conflict(second.id), success, conflict(first.id)]
    }).mockResolvedValueOnce({ succeededCount: 1, results: [{ ...success, scheduleId: first.id }] });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.pause']);
    await flushPromises();
    await wrapper.get('thead input[type="checkbox"]').setValue(true);
    const button = wrapper.get('[data-testid="host-job-schedules-batch-pause"]');
    await button.trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="schedule-batch-report"]').trigger('click');
    await flushPromises();
    const details = document.querySelector('[data-testid="schedule-batch-details"]');
    expect(details?.querySelectorAll('article')).toHaveLength(2);
    expect(details?.textContent).toContain('已达到目标状态');
    expect(details?.textContent).toContain('v7');
    expect(details?.textContent).not.toContain('internal-only');
    document.querySelector<HTMLButtonElement>('[data-testid="schedule-reselect"]')!.click();
    await flushPromises();
    expect(batchPauseHostJobSchedules).toHaveBeenCalledOnce();
    await button.trigger('click');
    await flushPromises();
    expect(batchPauseHostJobSchedules).toHaveBeenLastCalledWith([{ scheduleId: first.id, version: 7 }], expect.any(AbortSignal));
    expect(wrapper.find('[data-testid="schedule-batch-report"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it('批量暂停只提交本页选中的启用计划及其原始版本', async () => {
    schedulesMock.mockResolvedValueOnce({
      items: [enabledSchedule, { ...enabledSchedule, id: 'paused', isEnabled: false },
        { ...enabledSchedule, id: 'completed', isEnabled: false, completedAtUtc: '2026-12-10T00:00:00Z' }],
      total: 3, page: 1, pageSize: 20
    });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.pause', 'jobs.schedules.resume']);
    await flushPromises();
    expect(wrapper.findAll('[data-testid="host-job-schedules-select"]')).toHaveLength(2);
    await wrapper.get('thead input[type="checkbox"]').setValue(true);
    await wrapper.get('[data-testid="host-job-schedules-batch-pause"]').trigger('click');
    expect(batchPauseHostJobSchedules).toHaveBeenCalledWith(
      [{ scheduleId: enabledSchedule.id, version: 1 }], expect.any(AbortSignal)
    );
    wrapper.unmount();
  });

  it('从计划查看执行历史时仅固定计划，保留其他定义的后继步骤，不读取无关目录', async () => {
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.executions.read']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-records"]').trigger('click');
    await flushPromises();
    expect(listHostJobExecutions).toHaveBeenCalledWith(expect.objectContaining({
      jobDefinitionId: undefined, jobScheduleId: enabledSchedule.id
    }), expect.any(AbortSignal));
    expect(schedulesMock).toHaveBeenCalledOnce();
    wrapper.unmount();
  });

  it('仅有 read 时不显示创建表单与行内操作', async () => {
    const wrapper = mountWithPermissions(['jobs.schedules.read']);
    await flushPromises();

    expect(definitionOptionsMock).not.toHaveBeenCalled();
    expect(schedulesMock).toHaveBeenCalledOnce();
    expect(wrapper.text()).toContain(enabledSchedule.jobDefinitionDisplayName);
    expect(wrapper.find('[data-testid="host-job-schedules-submit"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-job-schedules-edit"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-job-schedules-pause"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-job-schedules-resume"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-job-schedules-batch-pause"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-job-schedules-select"]').exists()).toBe(false);
  });

  it('create 权限即可显示创建表单，无需 definitions.read', async () => {
    const wrapper = mountWithPermissions([
      'jobs.schedules.read',
      'jobs.schedules.create'
    ]);
    await flushPromises();

    expect(definitionOptionsMock).not.toHaveBeenCalled();
    await wrapper.get('[data-testid="host-job-schedules-create"]').trigger('click');
    await flushPromises();
    expect(definitionOptionsMock).toHaveBeenCalledOnce();
    expect(wrapper.find('[data-testid="host-job-schedules-submit"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="host-job-schedules-edit"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-job-schedules-pause"]').exists()).toBe(false);
  });

  it('update-only 只显示编辑按钮', async () => {
    const wrapper = mountWithPermissions([
      'jobs.schedules.read',
      'jobs.schedules.update'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="host-job-schedules-submit"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-job-schedules-edit"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="host-job-schedules-pause"]').exists()).toBe(false);
  });

  it('pause-only 只显示暂停按钮', async () => {
    const wrapper = mountWithPermissions([
      'jobs.schedules.read',
      'jobs.schedules.pause'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="host-job-schedules-submit"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-job-schedules-edit"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-job-schedules-pause"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="host-job-schedules-resume"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-job-schedules-batch-pause"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="host-job-schedules-batch-resume"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-job-schedules-select"]').exists()).toBe(true);
  });

  it('resume-only 在暂停计划上不显示恢复（当前列表项为启用）', async () => {
    const wrapper = mountWithPermissions([
      'jobs.schedules.read',
      'jobs.schedules.resume'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="host-job-schedules-resume"]').exists()).toBe(false);
  });

  it('列表加载失败时向用户显示稳定错误码', async () => {
    schedulesMock.mockRejectedValue({
      type: 'about:blank',
      status: 503,
      code: 'jobs.schedules.unavailable',
      title: 'Schedules unavailable'
    });

    const wrapper = mountWithPermissions(['jobs.schedules.read']);
    await flushPromises();

    expect(wrapper.get('[role="alert"]').text()).toContain('jobs.schedules.unavailable');
  });

  it('没有读取权限时，写权限不能打开 Host 列表或创建目录', async () => {
    const wrapper = mountWithPermissions(['jobs.schedules.create']);
    await flushPromises();
    expect(wrapper.find('section').exists()).toBe(false);
    expect(schedulesMock).not.toHaveBeenCalled();
    expect(definitionOptionsMock).not.toHaveBeenCalled();
  });

  it('筛选读回新版本后阻止旧表单覆盖记录，编辑权限不调用创建专用预览', async () => {
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.update']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-edit"]').trigger('click');
    await wrapper.get('[data-testid="host-job-schedules-cron"]').setValue('0 7 * * *');
    await wrapper.get('[data-testid="cron-builder-toggle"]').trigger('click');
    await wrapper.get('[data-testid="cron-time"]').setValue('08:35');
    await wrapper.get('form').trigger('submit');
    expect(updateHostJobSchedule).not.toHaveBeenCalled();
    await wrapper.get('[data-testid="cron-apply"]').trigger('click');
    expect(wrapper.get<HTMLInputElement>('[data-testid="host-job-schedules-cron"]').element.value).toBe('35 8 * * *');
    schedulesMock.mockResolvedValueOnce({
      items: [{ ...enabledSchedule, version: 2 }], page: 1, pageSize: 20, total: 1
    });
    await wrapper.get('.art-filter-row').trigger('submit');
    await flushPromises();
    expect(wrapper.get('[data-testid="host-job-schedules-submit"]').attributes('disabled')).toBeDefined();
    await wrapper.get('form').trigger('submit');
    expect(updateHostJobSchedule).not.toHaveBeenCalled();
    expect(previewHostJobScheduleCron).not.toHaveBeenCalled();
  });

  it('筛选移出当前行后仍以编辑时的版本提交一次', async () => {
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.update']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-edit"]').trigger('click');
    schedulesMock.mockResolvedValueOnce({ items: [], page: 1, pageSize: 20, total: 0 });
    await wrapper.get('.art-filter-row').trigger('submit');
    await flushPromises();
    const form = wrapper.get('form');
    await Promise.all([form.trigger('submit'), form.trigger('submit')]);
    await flushPromises();
    expect(updateHostJobSchedule).toHaveBeenCalledOnce();
    expect(updateHostJobSchedule).toHaveBeenCalledWith(enabledSchedule.id, expect.objectContaining({
      triggerKind: 'cron', timeZoneId: 'UTC', misfirePolicy: 'skip', version: 1
    }), expect.any(AbortSignal));
  });

  it.each(['skip', 'fire_once'])('回显限次补跑，切换为 %s 后清除次数覆盖', async mode => {
    const item = { ...enabledSchedule, misfirePolicy: 'fire_once', policy: { maxCatchUpRuns: 4, retryCount: 2 } };
    schedulesMock.mockResolvedValueOnce({ items: [item], page: 1, pageSize: 20, total: 1 });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.update']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-edit"]').trigger('click');
    const select = wrapper.get('[data-testid="host-job-schedules-misfire"]').findComponent({ name: 'ElSelect' });
    const input = '[data-testid="host-job-schedules-catch-up-limit"]';
    expect(select.props('modelValue')).toBe('catch_up');
    expect(wrapper.get(input).findComponent({ name: 'ElInputNumber' }).props('modelValue')).toBe(4);
    select.vm.$emit('update:modelValue', mode);
    await flushPromises();
    expect(wrapper.find(input).exists()).toBe(false);
    await wrapper.get('form').trigger('submit');
    await flushPromises();
    expect(updateHostJobSchedule).toHaveBeenCalledWith(item.id, expect.objectContaining({
      misfirePolicy: mode, policy: expect.objectContaining({ retryCount: 2, maxCatchUpRuns: undefined })
    }), expect.any(AbortSignal));
    wrapper.unmount();
  });

  it('编辑排除日期后同步更新预览和保存，重复日期无法添加', async () => {
    const item = { ...enabledSchedule, policy: { excludedDates: ['2099-02-05'] } };
    schedulesMock.mockResolvedValueOnce({ items: [item], page: 1, pageSize: 20, total: 1 });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.create', 'jobs.schedules.update']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-edit"]').trigger('click');
    const input = wrapper.get('[data-testid="job-excluded-date-input"]');
    const add = wrapper.get<HTMLButtonElement>('[data-testid="job-excluded-date-add"]');
    expect(wrapper.get('[data-testid="job-excluded-date"]').text()).toContain('2099-02-05');
    await input.setValue('2099-02-05');
    expect(add.element.disabled).toBe(true);
    await input.setValue('2099-02-04');
    await add.trigger('click');
    await flushPromises();
    expect(wrapper.findAll('[data-testid="job-excluded-date"]').map(tag => tag.text())).toEqual(['2099-02-04', '2099-02-05']);
    expect(vi.mocked(previewHostJobScheduleCron).mock.calls.at(-1)?.[3]).toMatchObject({
      excludedDates: '2099-02-04,2099-02-05'
    });
    await wrapper.get('form').trigger('submit');
    await flushPromises();
    expect(updateHostJobSchedule).toHaveBeenCalledWith(item.id, expect.objectContaining({
      policy: expect.objectContaining({ excludedDates: ['2099-02-04', '2099-02-05'] })
    }), expect.any(AbortSignal));
    wrapper.unmount();
  });

  it('计划时区录入的窗口按 UTC 预览，跳时撤销预览并阻止提交', async () => {
    const item = { ...enabledSchedule, timeZoneId: 'America/New_York', startTime: '2099-03-08T06:00:00.1234567Z' };
    schedulesMock.mockResolvedValueOnce({ items: [item], page: 1, pageSize: 20, total: 1 });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.create', 'jobs.schedules.update']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-edit"]').trigger('click');
    await flushPromises();
    const toggle = wrapper.get('[data-testid="host-job-schedules-local-time"]').findComponent({ name: 'ElCheckbox' });
    toggle.vm.$emit('update:modelValue', true);
    await flushPromises();
    const field = (name: string) => wrapper.get<HTMLInputElement>('[data-testid="host-job-schedules-' + name + '"]');
    expect(field('start-time').element.value).toBe('2099-03-08T01:00');
    expect(wrapper.text()).toContain('起始时间（America/New_York）');
    await field('end-time').setValue('2099-03-08T02:15');
    expect(field('submit').element.disabled).toBe(true);
    expect(wrapper.text()).toContain('该时区不存在这个时间');
    await wrapper.get('form').trigger('submit');
    expect(updateHostJobSchedule).not.toHaveBeenCalled();
    expect(wrapper.find('[data-testid="host-job-schedules-cron-preview"]').exists()).toBe(false);
    await field('end-time').setValue('2099-03-08T03:15');
    await flushPromises();
    expect(vi.mocked(previewHostJobScheduleCron).mock.calls.at(-1)?.[3]).toEqual({
      startTime: item.startTime, endTime: '2099-03-08T07:15:00Z', occurrenceCount: 5
    });
    expect(field('submit').element.disabled).toBe(false);
    wrapper.unmount();
  });

  it('按 UTC 编辑一次性计划，保留未修改的原始精度并拒绝无效窗口和超长参数', async () => {
    const once = { ...enabledSchedule, triggerKind: 'one_time', cronExpression: null, misfirePolicy: 'fire_once',
      oneTimeAtUtc: '2099-02-02T11:20:00.1234567+08:00', startTime: '2099-02-01T01:00:13.1234567Z',
      endTime: '2099-02-03T00:00:00Z' };
    schedulesMock.mockResolvedValueOnce({ items: [once], page: 1, pageSize: 20, total: 1 });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.update', 'jobs.definitions.update']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-edit"]').trigger('click');
    const field = (key: string) => wrapper.get<HTMLInputElement>('[data-testid="host-job-schedules-' + key + '"]');
    expect(field('one-time').element.value).toBe('2099-02-02T03:20');
    const submit = () => wrapper.get('form').trigger('submit');
    await field('one-time').setValue('');
    await submit();
    expect(wrapper.text()).toContain('请选择一次性触发时间');
    await field('one-time').setValue('2099-02-02T03:20');
    await field('start-time').setValue('2099-02-01T01:00:13.000');
    await field('end-time').setValue('2099-02-01T01:00');
    await submit();
    expect(wrapper.text()).toContain('起始时间必须早于结束时间');
    await field('end-time').setValue('2099-02-03T12:30:45');
    await field('args').setValue('a'.repeat(501));
    await submit();
    expect(updateHostJobSchedule).not.toHaveBeenCalled();
    await field('args').setValue('');
    await submit();
    await flushPromises();
    expect(updateHostJobSchedule).toHaveBeenCalledExactlyOnceWith(once.id, {
      triggerKind: 'one_time', timeZoneId: 'UTC', misfirePolicy: 'fire_once', version: 1,
      cronExpression: null, oneTimeAtUtc: once.oneTimeAtUtc, startTime: once.startTime, endTime: '2099-02-03T12:30:45Z',
      description: null, args: null, successorIds: undefined, policy: undefined
    }, expect.any(AbortSignal));
    wrapper.unmount();
  });

  it('手写规则不能回填时保留原文，放弃后仍可编辑', async () => {
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.update']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-edit"]').trigger('click');
    const input = wrapper.get<HTMLInputElement>('[data-testid="host-job-schedules-cron"]');
    await input.setValue('0 9 L-2 * *');
    await wrapper.get('[data-testid="cron-builder-toggle"]').trigger('click');
    expect(wrapper.get<HTMLButtonElement>('[data-testid="cron-apply"]').element.disabled).toBe(true);
    expect(wrapper.text()).toContain('无法回填');
    await wrapper.get('[data-testid="cron-builder-toggle"]').trigger('click');
    expect(input.element.value).toBe('0 9 L-2 * *');
    expect(input.element.disabled).toBe(false);
    await input.setValue('1,'.repeat(64) + '2 * * * *');
    expect(wrapper.get<HTMLButtonElement>('[data-testid="host-job-schedules-submit"]').element.disabled).toBe(true);
    wrapper.unmount();
  });

  it('放弃草稿会取消该次预览并恢复原计划的触发时间', async () => {
    const preview = { humanDescription: '原计划预览', nextExecutionAtUtc: '2026-12-13T09:00:00Z', nextOccurrencesUtc: [] };
    let finish!: (value: typeof preview) => void;
    const api = vi.mocked(previewHostJobScheduleCron);
    api.mockResolvedValueOnce(preview).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }))
      .mockResolvedValueOnce(preview);
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.create']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-create"]').trigger('click');
    await flushPromises();
    const toggle = wrapper.get('[data-testid="cron-builder-toggle"]');
    await toggle.trigger('click');
    await wrapper.get('[data-testid="cron-time"]').setValue('10:35');
    expect(api.mock.calls[1].slice(0, 2)).toEqual(['35 10 * * *', 'UTC']);
    await toggle.trigger('click');
    expect(api.mock.calls[1][2]?.aborted).toBe(true);
    expect(api.mock.calls[2].slice(0, 2)).toEqual(['0 9 * * *', 'UTC']);
    finish({ ...preview, humanDescription: '失效草稿' });
    await flushPromises();
    expect(wrapper.text()).toContain('原计划预览');
    expect(wrapper.text()).not.toContain('失效草稿');
    wrapper.unmount();
  });

  it('迟到的 Cron 预览不能覆盖新表达式', async () => {
    const preview = { humanDescription: '新预览', nextExecutionAtUtc: '2026-12-13T10:00:00Z', nextOccurrencesUtc: [] };
    let finish!: (value: typeof preview) => void;
    vi.mocked(previewHostJobScheduleCron).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }))
      .mockResolvedValueOnce(preview);
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.create']);
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-create"]').trigger('click');
    const input = wrapper.get('[data-testid="host-job-schedules-cron"]');
    await input.setValue('0 10 * * *');
    await flushPromises();
    expect(vi.mocked(previewHostJobScheduleCron).mock.calls[0][2]?.aborted).toBe(true);
    finish({ ...preview, humanDescription: '旧预览' });
    await flushPromises();
    expect(wrapper.text()).toContain('新预览');
    expect(wrapper.text()).not.toContain('旧预览');
  });

  it('切换到租户时取消加载，迟到的 Host 行不能显示', async () => {
    let finish!: (value: Awaited<ReturnType<typeof listHostJobSchedules>>) => void;
    schedulesMock.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    const wrapper = mountWithPermissions(['jobs.schedules.read']);
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, tenantId: definitionOption.id, scope: 'tenant:other' };
    finish({ items: [enabledSchedule], page: 1, pageSize: 20, total: 1 });
    await flushPromises();
    expect(schedulesMock.mock.calls[0][1]?.aborted).toBe(true);
    expect(wrapper.find('section').exists()).toBe(false);
    expect(schedulesMock).toHaveBeenCalledOnce();
  });

  it('仅可重置已暂停或完成的周期计划，确认后按版本提交并刷新', async () => {
    const done = { ...enabledSchedule, isEnabled: false, numberOfRuns: 4, completedAtUtc: '2026-11-01T00:00:00Z' };
    schedulesMock.mockResolvedValueOnce({
      items: [done, { ...done, triggerKind: 'once', id: 'once' }, { ...enabledSchedule, id: 'active', numberOfRuns: 3 }],
      total: 3, page: 1, pageSize: 20
    });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.reset']);
    await flushPromises();
    const selector = '[data-testid="host-job-schedules-reset"]';
    expect(wrapper.findAll(selector)).toHaveLength(1);
    await wrapper.get(selector).trigger('click');
    expect(resetHostJobScheduleCounters).not.toHaveBeenCalled();
    wrapper.getComponent({ name: 'ArtFormDialog' }).vm.$emit('confirm');
    await flushPromises();
    expect(resetHostJobScheduleCounters).toHaveBeenCalledWith(done.id, done.version, expect.any(AbortSignal));
    expect(schedulesMock).toHaveBeenCalledTimes(2);
    expect(wrapper.find(selector).exists()).toBe(false);
    wrapper.unmount();
  });

  it('切换会话销毁待确认删除，旧写入失败不能污染新列表', async () => {
    let fail!: (reason: unknown) => void;
    vi.mocked(pauseHostJobSchedule).mockImplementationOnce(() => new Promise((_, reject) => { fail = reject; }));
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.pause', 'jobs.schedules.delete']);
    const session = useSessionStore();
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-delete"]').trigger('click');
    const dialog = wrapper.getComponent({ name: 'ArtFormDialog' });
    session.switching = true;
    dialog.vm.$emit('confirm');
    await flushPromises();
    expect(deleteHostJobSchedule).not.toHaveBeenCalled();
    expect(wrapper.findComponent({ name: 'ArtFormDialog' }).exists()).toBe(false);
    session.switching = false;
    await flushPromises();
    await wrapper.get('[data-testid="host-job-schedules-pause"]').trigger('click');
    session.currentUser = { ...session.currentUser!, sessionId: definitionOption.id };
    fail({ status: 409, code: 'jobs.schedule_concurrency_conflict' });
    await flushPromises();
    expect(vi.mocked(pauseHostJobSchedule).mock.calls[0][2]?.aborted).toBe(true);
    expect(schedulesMock).toHaveBeenCalledTimes(3);
    expect(wrapper.find('[role="alert"]').exists()).toBe(false);
  });
});
