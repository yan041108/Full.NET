import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import HostJobSchedulesView from './HostJobSchedulesView.vue';
import { useSessionStore } from '../auth/session';
import {
  listHostJobScheduleDefinitionOptions,
  listHostJobSchedules,
  previewHostJobScheduleCron,
  updateHostJobSchedule,
  pauseHostJobSchedule,
  deleteHostJobSchedule
} from '../api/host-job-schedules';

vi.mock('../api/host-job-schedules', () => ({
  batchPauseHostJobSchedules: vi.fn(),
  batchResumeHostJobSchedules: vi.fn(),
  createHostJobSchedule: vi.fn(),
  deleteHostJobSchedule: vi.fn(),
  listHostJobScheduleDefinitionOptions: vi.fn(),
  listHostJobSchedules: vi.fn(),
  pauseHostJobSchedule: vi.fn(),
  previewHostJobScheduleCron: vi.fn(),
  resumeHostJobSchedule: vi.fn(),
  updateHostJobSchedule: vi.fn()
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
  return mount(HostJobSchedulesView, { global: { plugins: [pinia] } });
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

  it('定义目录失败不清空已有计划，重读目录不触发列表或写入', async () => {
    definitionOptionsMock.mockRejectedValueOnce(new Error('unavailable'));
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.create', 'jobs.schedules.pause']);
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
    expect(vi.mocked(updateHostJobSchedule).mock.calls[0].slice(0, 5))
      .toEqual([enabledSchedule.id, 'cron', 'UTC', 'skip', 1]);
  });

  it('按 UTC 编辑一次性计划，保留未修改的原始精度并拒绝无效窗口和超长参数', async () => {
    const once = { ...enabledSchedule, triggerKind: 'one_time', cronExpression: null, misfirePolicy: 'fire_once',
      oneTimeAtUtc: '2099-02-02T11:20:00.1234567+08:00', startTime: '2099-02-01T01:00:13.1234567Z',
      endTime: '2099-02-03T00:00:00Z' };
    schedulesMock.mockResolvedValueOnce({ items: [once], page: 1, pageSize: 20, total: 1 });
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.update']);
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
    expect(updateHostJobSchedule).toHaveBeenCalledExactlyOnceWith(once.id, 'one_time', 'UTC', 'fire_once', 1,
      null, once.oneTimeAtUtc, once.startTime, '2099-02-03T12:30:45Z', null, expect.any(AbortSignal));
    wrapper.unmount();
  });

  it('迟到的 Cron 预览不能覆盖新表达式', async () => {
    const preview = { humanDescription: '新预览', nextExecutionAtUtc: '2026-12-13T10:00:00Z', nextOccurrencesUtc: [] };
    let finish!: (value: typeof preview) => void;
    vi.mocked(previewHostJobScheduleCron).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }))
      .mockResolvedValueOnce(preview);
    const wrapper = mountWithPermissions(['jobs.schedules.read', 'jobs.schedules.create']);
    await flushPromises();
    const input = wrapper.get('[data-testid="host-job-schedules-cron"]');
    await input.setValue('0 8 * * *');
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
