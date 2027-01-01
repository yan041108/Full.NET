import { beforeEach, describe, expect, it, vi } from 'vitest';
import { createMemoryHistory, createRouter, routerKey, type Router } from 'vue-router';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import HostJobsView from './HostJobsView.vue';
import { useSessionStore } from '../auth/session';
import {
  createHostJobDefinition,
  disableHostJobDefinition,
  enableHostJobDefinition,
  getHostJobDefinition,
  listHostJobDefinitions,
  listHostJobExecutions,
  triggerHostJobChain,
  triggerHostJobDefinition,
  updateHostJobDefinition
} from '../api/host-jobs';

vi.mock('../api/host-jobs', () => ({
  listHostJobGroups: vi.fn(async () => []),
  createHostJobDefinition: vi.fn(),
  disableHostJobDefinition: vi.fn(),
  enableHostJobDefinition: vi.fn(),
  getHostJobDefinition: vi.fn(),
  listHostJobDefinitions: vi.fn(),
  listHostJobExecutions: vi.fn(),
  triggerHostJobChain: vi.fn(),
  triggerHostJobDefinition: vi.fn(),
  updateHostJobDefinition: vi.fn()
}));

const listMock = vi.mocked(listHostJobDefinitions);

// 中文注释：HostJobDefinition.groupName 与 C# JobDefinition.GroupName 公共契约对齐，默认空字符串或 null
const enabledDefinition = {
  id: '01912345-6789-7abc-8def-0123456789ab',
  jobKey: 'jobs.ping',
  handlerKind: 'ping',
  args: null,
  displayName: 'enabled-job',
  description: 'desc',
  groupName: '',
  isEnabled: true,
  allowConcurrentExecutions: false,
  createdAtUtc: '2026-07-26T00:00:00Z',
  updatedAtUtc: '2026-07-26T00:00:00Z',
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
    displayName: '\u7ba1\u7406\u5458',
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
  return mount(HostJobsView, { global: { plugins: [pinia], provide: router ? { [routerKey]: router } : {} } });
}

vi.mock('../api/host-job-schedules', () => ({
  listHostJobSchedules: vi.fn(async () => ({ items: [], page: 1, pageSize: 20, total: 0 })),
  createHostJobSchedule: vi.fn(),
  previewHostJobScheduleCron: vi.fn()
}));

describe('Vue Host \u4efb\u52a1\u8c03\u5ea6\u9875', () => {
  beforeEach(() => {
    vi.mocked(createHostJobDefinition).mockReset();
    vi.mocked(updateHostJobDefinition).mockReset();
    vi.mocked(enableHostJobDefinition).mockReset();
    vi.mocked(disableHostJobDefinition).mockReset();
    listMock.mockReset().mockResolvedValue({
      items: [enabledDefinition],
      page: 1,
      pageSize: 20,
      total: 1
    });
  });

  it('按来源 ID 单独读取，拒绝重复参数和已过期结果，清除定位后才读取列表', async () => {
    const router = createRouter({ history: createMemoryHistory(), routes: [
      { name: 'host-jobs', path: '/jobs/host-definitions', component: HostJobsView }
    ] });
    const item = enabledDefinition;
    const go = (definitionId: string | string[]) => router.push({ name: 'host-jobs', query: { definitionId, keep: 'yes' } });
    await go([item.id, item.id]);
    let finish!: (value: typeof item) => void;
    const read = vi.mocked(getHostJobDefinition).mockReset()
      .mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }))
      .mockRejectedValueOnce({ status: 404, title: 'Missing', code: 'jobs.definition_not_found' })
      .mockResolvedValueOnce(item);
    const wrapper = mountWithPermissions(['jobs.definitions.read'], router);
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
      expect(listMock).not.toHaveBeenCalled();
      await wrapper.get('[data-testid="job-target-clear"]').trigger('click');
      await flushPromises();
      expect(router.currentRoute.value.query).toEqual({ keep: 'yes' });
      expect(listMock).toHaveBeenCalledOnce();
    } finally { wrapper.unmount(); }
  });

  it('\u4ec5\u6709 read \u65f6\u4e0d\u663e\u793a\u521b\u5efa\u8868\u5355\u4e0e\u884c\u5185\u64cd\u4f5c', async () => {
    const wrapper = mountWithPermissions(['jobs.definitions.read']);
    await flushPromises();

    expect(wrapper.find('[data-testid="host-jobs-action-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-jobs-action-copy"]').exists()).toBe(false);
    expect(wrapper.find('.el-table__expand-icon').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-jobs-action-schedules"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-jobs-action-edit"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-jobs-action-trigger"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-jobs-chain"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-jobs-action-disable"]').exists()).toBe(false);
  });

  it('create-only \u53ea\u663e\u793a\u521b\u5efa\u8868\u5355', async () => {
    const wrapper = mountWithPermissions([
      'jobs.definitions.read',
      'jobs.definitions.create'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="host-jobs-action-create"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="host-jobs-action-edit"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-jobs-action-trigger"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-jobs-action-disable"]').exists()).toBe(false);
  });

  it('update-only \u53ea\u663e\u793a\u7f16\u8f91\u6309\u94ae', async () => {
    const wrapper = mountWithPermissions([
      'jobs.definitions.read',
      'jobs.definitions.update'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="host-jobs-action-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-jobs-action-copy"]').exists()).toBe(false);
    expect((wrapper.vm as unknown as { canUpdate: boolean }).canUpdate).toBe(true);
    expect(wrapper.find('[data-testid="host-jobs-action-trigger"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-jobs-action-disable"]').exists()).toBe(false);
  });

  it('trigger-only \u53ea\u663e\u793a\u89e6\u53d1\u6309\u94ae', async () => {
    const wrapper = mountWithPermissions([
      'jobs.definitions.read',
      'jobs.definitions.trigger'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="host-jobs-action-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-jobs-action-copy"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-jobs-action-edit"]').exists()).toBe(false);
    expect((wrapper.vm as unknown as { canTrigger: boolean }).canTrigger).toBe(true);
    expect(wrapper.find('[data-testid="host-jobs-action-disable"]').exists()).toBe(false);
  });

  it('手动执行与任务链回执丢失后同序重试使用原标识，确认成功后允许再次执行', async () => {
    const trigger = vi.mocked(triggerHostJobDefinition).mockReset().mockRejectedValueOnce(new Error('offline'));
    const chain = vi.mocked(triggerHostJobChain).mockReset().mockRejectedValueOnce(new Error('offline'));
    const row = { id: '01912345-6789-7abc-8def-0123456789ae', jobDefinitionId: enabledDefinition.id,
      status: 'succeeded' as const, triggerKind: 'manual', attemptCount: 1, startedAtUtc: null, finishedAtUtc: null,
      createdAtUtc: enabledDefinition.createdAtUtc, errorMessage: null, nextAttemptAtUtc: null,
      jobScheduleId: null, scheduledForUtc: null };
    trigger.mockResolvedValue(row);
    chain.mockResolvedValue(row);
    const wrapper = mountWithPermissions(['jobs.definitions.read', 'jobs.definitions.trigger']);
    try {
      await flushPromises();
      const vm = wrapper.vm as unknown as { submitOnce(ids: string[], signal: AbortSignal): Promise<unknown> };
      const submit = (ids: string[]) => vm.submitOnce(ids, new AbortController().signal);
      await expect(submit([enabledDefinition.id])).rejects.toThrow('offline');
      await submit([enabledDefinition.id]);
      await submit([enabledDefinition.id]);
      const keys = trigger.mock.calls.map(call => call[2]);
      expect(keys[0]).toBeTruthy();
      expect(keys[0]).toBe(keys[1]);
      expect(keys[2]).not.toBe(keys[0]);
      const ids = [enabledDefinition.id, row.id];
      await expect(submit(ids)).rejects.toThrow('offline');
      await submit(ids);
      expect(chain.mock.calls[0][3]).toBe(chain.mock.calls[1][3]);
      expect(chain.mock.calls[0][3]).not.toBe(keys[0]);
    } finally { wrapper.unmount(); }
  });

  it('全选限定当前页和操作权限，批量禁用部分冲突时保留明细', async () => {
    const other = { ...enabledDefinition, jobKey: 'second', id: '01912345-6789-7abc-8def-0123456789ae' };
    const disabled = { ...enabledDefinition, id: '01912345-6789-7abc-8def-0123456789ad', isEnabled: false };
    listMock.mockResolvedValue({ items: [enabledDefinition, other, disabled], total: 24, pageSize: 20, page: 1 });
    const write = vi.mocked(disableHostJobDefinition).mockReset()
      .mockResolvedValueOnce({ ...enabledDefinition, isEnabled: false, version: 2 })
      .mockRejectedValueOnce({ status: 409, title: '版本冲突', code: 'jobs.definition_concurrency_conflict' });
    const wrapper = mountWithPermissions(['jobs.definitions.read', 'jobs.definitions.disable']);
    try {
      await flushPromises();
      await wrapper.get('[data-testid="jobs-select-page"] input').setValue(true);
      expect(wrapper.find('[data-testid="jobs-enable-selected"]').exists()).toBe(false);
      await wrapper.get('[data-testid="jobs-disable-selected"]').trigger('click');
      expect(write).not.toHaveBeenCalled();
      (wrapper.vm as unknown as { confirmChange(): void }).confirmChange();
      await flushPromises();
      expect(write.mock.calls.map(call => call.slice(0, 2))).toEqual([[enabledDefinition.id, 1], [other.id, 1]]);
      expect(wrapper.get('[data-testid="jobs-batch-failures"]').text()).toContain('second · jobs.definition_concurrency_conflict');
      expect(wrapper.find('[data-testid="jobs-disable-selected"]').exists()).toBe(false);
    } finally { wrapper.unmount(); }
  });

  describe('批量启停进度与恢复', () => {
    const first = enabledDefinition;
    const second = { ...first, id: '01912345-6789-7abc-8def-0123456789ae', jobKey: 'second' };
    const third = { ...first, id: '01912345-6789-7abc-8def-0123456789af', jobKey: 'third' };
    const page = { items: [first, second, third], total: 3, page: 1, pageSize: 20 };
    const write = vi.mocked(disableHostJobDefinition);
    const report = '[data-testid="jobs-batch-failures"]';
    const reselect = '[data-testid="jobs-batch-reselect"]';
    const confirm = (wrapper: ReturnType<typeof mountWithPermissions>) =>
      (wrapper.vm as unknown as { confirmChange(): void }).confirmChange();

    async function submit() {
      listMock.mockResolvedValueOnce(page);
      const wrapper = mountWithPermissions(['jobs.definitions.read', 'jobs.definitions.disable']);
      await flushPromises();
      await wrapper.get('[data-testid="jobs-select-page"] input').setValue(true);
      await wrapper.get('[data-testid="jobs-disable-selected"]').trigger('click');
      confirm(wrapper);
      await flushPromises();
      return wrapper;
    }

    it('版本冲突与记录消失继续提交，重新选择仅匹配原 ID 和任务键，再次确认使用读回版本', async () => {
      const refreshed = { ...first, version: 7 };
      listMock.mockResolvedValue({ ...page, items: [refreshed, { ...second, id: 'other' }, third] });
      write.mockRejectedValueOnce({ status: 409, title: '冲突', code: 'jobs.definition_concurrency_conflict' })
        .mockRejectedValueOnce({ status: 404, title: '不存在', code: 'jobs.definition_not_found' })
        .mockResolvedValueOnce({ ...third, version: 2, isEnabled: false })
        .mockResolvedValueOnce({ ...refreshed, version: 8, isEnabled: false });
      const wrapper = await submit();
      try {
        expect(write).toHaveBeenCalledTimes(3);
        expect(wrapper.get(report).text()).toContain('jobs.definition_not_found');
        expect(wrapper.get(report).text()).toContain('v7');
        await wrapper.get('[data-testid="jobs-select-page"] input').setValue(true);
        await wrapper.get(reselect).trigger('click');
        await wrapper.get('[data-testid="jobs-disable-selected"]').trigger('click');
        expect(write).toHaveBeenCalledTimes(3);
        confirm(wrapper);
        await flushPromises();
        expect(write).toHaveBeenCalledTimes(4);
        expect(write).toHaveBeenLastCalledWith(first.id, 7, expect.any(AbortSignal));
        expect(wrapper.find(report).exists()).toBe(false);
      } finally { wrapper.unmount(); }
    });

    it.each([
      ['断线', new Error('offline'), '结果未知 1'],
      ['拒绝访问', { status: 403, title: 'private detail', code: 'auth.forbidden' }, '失败 1'],
      ['限流', { status: 429, title: 'private detail', code: 'rate.limit' }, '失败 1'],
      ['网关异常', { status: 502, title: 'private detail', code: 'private detail' }, '结果未知 1'],
      ['非单项冲突', { status: 409, title: 'private detail', code: 'unknown.conflict' }, '结果未知 1']
    ] as const)('%s 时停止后续写入，读回已达到目标状态的任务不可重选', async (_, error, outcome) => {
      listMock.mockResolvedValue({ ...page, items: [{ ...first, version: 2, isEnabled: false }, second] });
      write.mockRejectedValueOnce(error);
      const wrapper = await submit();
      try {
        expect(write).toHaveBeenCalledOnce();
        expect(wrapper.get(report).text()).toContain(outcome);
        expect(wrapper.get(report).text()).toContain('未提交 2');
        expect(wrapper.get(report).text()).not.toContain('private detail');
        await wrapper.get(reselect).trigger('click');
        expect(wrapper.get('[data-testid="jobs-mark"] input').element).toHaveProperty('checked', true);
        expect(write).toHaveBeenCalledOnce();
        useSessionStore().currentUser!.permissions = ['jobs.definitions.read'];
        await flushPromises();
        expect(wrapper.find(report).exists()).toBe(false);
      } finally { wrapper.unmount(); }
    });

    it.each([{ id: second.id }, { jobKey: 'other' }, { version: 1 }, { isEnabled: true }])(
      '回执不匹配时不再派发 %o', async patch => {
        write.mockResolvedValueOnce({ ...first, version: 2, isEnabled: false, ...patch });
        const wrapper = await submit();
        try {
          expect(write).toHaveBeenCalledOnce();
          expect(wrapper.get(report).text()).toContain('结果未知 1');
          expect(wrapper.get(report).text()).toContain('未提交 2');
        } finally { wrapper.unmount(); }
      }
    );

    it('停止只跳过未发送的请求，列表读取失败时不沿用旧行', async () => {
      let finish!: (value: typeof first) => void;
      write.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
      listMock.mockRejectedValue(new Error('offline'));
      const wrapper = await submit();
      try {
        await wrapper.get('[data-testid="jobs-batch-stop"]').trigger('click');
        expect(write.mock.calls[0][2]?.aborted).toBe(false);
        finish({ ...first, version: 2, isEnabled: false });
        await flushPromises();
        expect(write).toHaveBeenCalledOnce();
        expect(wrapper.get(report).text()).toContain('成功 1');
        expect(wrapper.get(report).text()).toContain('未提交 2');
        expect(wrapper.find(reselect).exists()).toBe(false);
      } finally { wrapper.unmount(); }
    });

    it('提交中撤权后丢弃迟到的回执并取消后续写入', async () => {
      let finish!: (value: typeof first) => void;
      write.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
      const wrapper = await submit();
      try {
        useSessionStore().currentUser!.permissions = ['jobs.definitions.read'];
        expect(write.mock.calls[0][2]?.aborted).toBe(true);
        finish({ ...first, version: 2, isEnabled: false });
        await flushPromises();
        expect(write).toHaveBeenCalledOnce();
        expect(wrapper.find(report).exists()).toBe(false);
        expect(wrapper.find('[data-testid="jobs-batch-progress"]').exists()).toBe(false);
      } finally { wrapper.unmount(); }
    });
  });

  it('禁用和删除权限不能代替启用权限，撤权后移除入口', async () => {
    listMock.mockResolvedValue({ items: [{ ...enabledDefinition, isEnabled: false }], page: 1, pageSize: 20, total: 1 });
    const wrapper = mountWithPermissions(['jobs.definitions.read', 'jobs.definitions.disable', 'jobs.definitions.delete']);
    await flushPromises();
    const session = useSessionStore();
    const button = () => wrapper.find('[data-testid="host-jobs-action-enable"]');
    expect(button().exists()).toBe(false);
    session.currentUser!.permissions = ['jobs.definitions.read', 'jobs.definitions.enable'];
    await flushPromises();
    expect((wrapper.vm as unknown as { canEnable: boolean }).canEnable).toBe(true);
    session.currentUser!.permissions = ['jobs.definitions.read'];
    await flushPromises();
    expect(button().exists()).toBe(false);
    expect(enableHostJobDefinition).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('disable-only \u53ea\u663e\u793a\u7981\u7528\u6309\u94ae', async () => {
    const wrapper = mountWithPermissions([
      'jobs.definitions.read',
      'jobs.definitions.disable'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="host-jobs-submit"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-jobs-action-edit"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="host-jobs-action-trigger"]').exists()).toBe(false);
    expect((wrapper.vm as unknown as { canDisable: boolean }).canDisable).toBe(true);
  });

  it('read-only \u65f6\u4e0d\u663e\u793a\u5141\u8bb8\u91cd\u53e0\u6267\u884c\u5f00\u5173', async () => {
    const wrapper = mountWithPermissions(['jobs.definitions.read']);
    await flushPromises();

    expect(wrapper.find('[data-testid="host-jobs-allow-concurrent"]').exists()).toBe(false);
  });

  it('create \u8868\u5355\u9ed8\u8ba4\u5173\u95ed\u5141\u8bb8\u91cd\u53e0\u6267\u884c', async () => {
    const wrapper = mountWithPermissions([
      'jobs.definitions.read',
      'jobs.definitions.create'
    ]);
    await flushPromises();
    await wrapper.find('[data-testid="host-jobs-action-create"]').trigger('click');
    await flushPromises();

    expect((wrapper.vm as unknown as {
      editorForm: { allowConcurrentExecutions: boolean };
    }).editorForm.allowConcurrentExecutions).toBe(false);
  });

  it('按需打开当前任务的计划，创建时不能串到其他定义', async () => {
    const { listHostJobSchedules, createHostJobSchedule } = await import('../api/host-job-schedules');
    const wrapper = mountWithPermissions(['jobs.definitions.read', 'jobs.schedules.read', 'jobs.schedules.create']);
    await flushPromises();
    expect(listHostJobSchedules).not.toHaveBeenCalled();
    await wrapper.get('[data-testid="host-jobs-action-schedules"]').trigger('click');
    await flushPromises();
    expect(listHostJobSchedules).toHaveBeenCalledWith(expect.objectContaining({ jobDefinitionId: enabledDefinition.id }), expect.any(AbortSignal));
    const panel = wrapper.getComponent({ name: 'HostJobSchedulesView' });
    await panel.get('[data-testid="host-job-schedules-create"]').trigger('click');
    expect(panel.find('[data-testid="host-job-schedules-definition"]').exists()).toBe(false);
    await panel.get('form').trigger('submit');
    await flushPromises();
    expect(createHostJobSchedule).toHaveBeenCalledExactlyOnceWith(
      expect.objectContaining({ jobDefinitionId: enabledDefinition.id }), expect.any(AbortSignal)
    );
    wrapper.unmount();
  });

  it('创建权限可复制已禁用的 HTTP 任务，保留执行策略，清空地址、请求头及密钥引用', async () => {
    const args = { method: 'HEAD', url: 'https://example.org/status?source=internal', timeoutSeconds: 45,
      successStatusCodes: [200, 204], headers: { 'X-Region': 'north' },
      secretHeaders: { Authorization: { configKey: 'jobs.source' } } };
    const source = { ...enabledDefinition, handlerKind: 'http', args, groupName: 'ops', isEnabled: false,
      allowConcurrentExecutions: true, maxConcurrentExecutions: 4, retryCount: 3,
      retryDelaySeconds: 40, executionTimeoutSeconds: 120 };
    listMock.mockResolvedValue({ items: [source], total: 1, pageSize: 20, page: 1 });
    const wrapper = mountWithPermissions(['jobs.definitions.read', 'jobs.definitions.create']);
    try {
      await flushPromises();
      await wrapper.get('[data-testid="host-jobs-action-copy"]').trigger('click');
      const vm = wrapper.vm as unknown as { editorForm: { jobKey: string; httpUrl: string }; submitEditor(): void };
      expect(vm.editorForm).toMatchObject({
        jobKey: '', httpUrl: '', httpHeaders: [], secretHeaders: [], codes: '200, 204',
        displayName: source.displayName, httpMethod: 'HEAD', timeout: 45,
        maxConcurrentExecutions: 4, retryCount: 3, retryDelaySeconds: 40, executionTimeoutSeconds: 120
      });
      vm.submitEditor();
      vm.editorForm.jobKey = 'ops.new';
      vm.submitEditor();
      expect(createHostJobDefinition).not.toHaveBeenCalled();
      vm.editorForm.httpUrl = 'https://example.org/new';
      vm.submitEditor();
      await flushPromises();
      expect(createHostJobDefinition).toHaveBeenCalledExactlyOnceWith('ops.new', 'http', source.displayName,
        { url: 'https://example.org/new', method: 'HEAD', headers: null, secretHeaders: null,
          timeoutSeconds: 45, successStatusCodes: [200, 204] }, 'desc', 'ops', true,
        { maxConcurrentExecutions: 4, retryCount: 3, retryDelaySeconds: 40, executionTimeoutSeconds: 120 }, expect.any(AbortSignal));
      expect(updateHostJobDefinition).not.toHaveBeenCalled();
      expect(args.headers['X-Region']).toBe('north');
    } finally { wrapper.unmount(); }
  });

  it('复制覆盖旧编辑状态，撤销创建权限后清除草稿且不能提交', async () => {
    const wrapper = mountWithPermissions(['jobs.definitions.read', 'jobs.definitions.create', 'jobs.definitions.update']);
    try {
      await flushPromises();
      const vm = wrapper.vm as unknown as { editorOpen: boolean; editorForm: { jobKey: string }; submitEditor(): void };
      await wrapper.get('[data-testid="host-jobs-action-edit"]').trigger('click');
      vm.editorOpen = false;
      await wrapper.get('[data-testid="host-jobs-action-copy"]').trigger('click');
      expect(vm.editorForm.jobKey).toBe('');
      vm.editorForm.jobKey = 'ops.test';
      useSessionStore().currentUser!.permissions = ['jobs.definitions.read', 'jobs.definitions.update'];
      await flushPromises();
      expect(vm.editorOpen).toBe(false);
      expect(vm.editorForm.jobKey).toBe('');
      expect(wrapper.find('[data-testid="host-jobs-action-copy"]').exists()).toBe(false);
      vm.submitEditor();
      expect(createHostJobDefinition).not.toHaveBeenCalled();
      expect(updateHostJobDefinition).not.toHaveBeenCalled();
    } finally { wrapper.unmount(); }
  });

  it('保存 HTTP 任务保留超时和成功码，拒绝非法状态码', async () => {
    const args = { method: 'GET', url: 'https://example.org', timeoutSeconds: 45, successStatusCodes: [200, 207] };
    listMock.mockResolvedValueOnce({ items: [{ ...enabledDefinition, handlerKind: 'http', args }], page: 1, pageSize: 20, total: 1 });
    const wrapper = mountWithPermissions(['jobs.definitions.read', 'jobs.definitions.update']);
    await flushPromises();
    await wrapper.get('[data-testid="host-jobs-action-edit"]').trigger('click');
    await flushPromises();
    const vm = wrapper.vm as unknown as { editorForm: { codes: string }; submitEditor: () => void };
    expect(vm.editorForm.codes).toBe('200, 207');
    vm.editorForm.codes = '600';
    vm.submitEditor();
    expect(updateHostJobDefinition).not.toHaveBeenCalled();
    vm.editorForm.codes = '200,207';
    vm.submitEditor();
    await flushPromises();
    expect(vi.mocked(updateHostJobDefinition).mock.calls[0][4]).toMatchObject(args);
    wrapper.unmount();
  });
});
