import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import NotificationBindingsView from './NotificationBindingsView.vue';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';
import { useSessionStore } from '../auth/session';
import {
  createNotificationBinding,
  listNotificationBindings,
  listNotificationProviderProfiles,
  publishNotificationBinding,
  updateNotificationBinding
} from '../api/notification-platform';

vi.mock('../api/notification-platform', () => ({
  createNotificationBinding: vi.fn(),
  listNotificationBindings: vi.fn(),
  listNotificationProviderProfiles: vi.fn(),
  publishNotificationBinding: vi.fn(),
  updateNotificationBinding: vi.fn()
}));

vi.mock('../feedback/fullNetMessage', () => ({
  showProblem: vi.fn(), showSuccess: vi.fn(), showWarning: vi.fn()
}));

const listMock = vi.mocked(listNotificationBindings);
const profilesMock = vi.mocked(listNotificationProviderProfiles);

const binding = {
  id: '0198f36e-f7a7-7c52-9cbb-774e67411206',
  bindingKey: 'order-shipped',
  draftDispatchModeKey: 'single',
  draftJson: '{"producerKey":"tests.orders","sceneKey":"order.shipped","channelKey":"test","targets":[{"profileKey":"primary","order":1}]}',
  draftRevision: 1,
  latestPublishedVersionId: null,
  latestPublishedVersionNumber: null,
  latestProducerKey: null,
  latestSceneKey: null,
  latestChannelKey: null,
  latestDispatchModeKey: null,
  latestBindingTargetsJson: null,
  createdAtUtc: '2026-08-31T00:00:00Z',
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
  return mount(NotificationBindingsView, { global: { plugins: [pinia], directives: { loading: {} } } });
}

describe('Vue 场景绑定页', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    listMock.mockReset().mockResolvedValue({
      items: [binding],
      page: 1,
      pageSize: 20,
      total: 1
    });
    profilesMock.mockReset().mockResolvedValue({
      items: [],
      page: 1,
      pageSize: 100,
      total: 0
    });
    vi.mocked(createNotificationBinding).mockReset();
    vi.mocked(updateNotificationBinding).mockReset();
    vi.mocked(publishNotificationBinding).mockReset();
  });

  it('仅有 read 时不显示创建与发布', async () => {
    const wrapper = mountWithPermissions(['notifications.bindings.read']);
    await flushPromises();

    expect(wrapper.find('[data-testid="notification-bindings-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="notification-bindings-publish"]').exists()).toBe(false);
  });

  it('FanOut 必须显式确认后才能提交', async () => {
    const wrapper = mountWithPermissions([
      'notifications.bindings.read',
      'notifications.bindings.create'
    ]);
    await flushPromises();
    const modeSelect = wrapper.findAllComponents({ name: 'ElSelect' })[0];
    await modeSelect.setValue('fan_out');
    await flushPromises();

    expect(wrapper.find('[data-testid="notification-bindings-fanout"]').exists()).toBe(true);
    await wrapper.get('[data-testid="notification-bindings-create"]').trigger('click');
    await flushPromises();
    expect(createNotificationBinding).not.toHaveBeenCalled();

    const ack = wrapper.findAllComponents({ name: 'ElCheckbox' })[0];
    await ack.setValue(true);
    await flushPromises();
    await wrapper.get('[data-testid="notification-bindings-create"]').trigger('click');
    await flushPromises();
    expect(createNotificationBinding).not.toHaveBeenCalled();
  });

  it('Match 编辑受控条件并携带条件和版本保存', async () => {
    const matched = { ...binding, draftDispatchModeKey: 'match', draftJson: JSON.stringify({
      producerKey: 'tests.orders', sceneKey: 'order.shipped', channelKey: 'test',
      targets: [{ profileKey: 'primary', order: 1, condition: { parameterName: 'segment', operatorKey: 'equals', expectedValue: 'standard' } }]
    }) };
    listMock.mockResolvedValue({ items: [matched], page: 1, pageSize: 20, total: 1 });
    vi.mocked(updateNotificationBinding).mockImplementation(async (_, body) => ({
      ...matched, version: 2, draftRevision: 2, draftJson: JSON.stringify(body)
    }));
    const wrapper = mountWithPermissions(['notifications.bindings.read', 'notifications.bindings.update']);
    await flushPromises();
    await wrapper.get('.notification-bindings-table__key').trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="notification-condition-value"]').setValue('priority');
    await wrapper.get('[data-testid="notification-bindings-save"]').trigger('click');
    await flushPromises();
    expect(updateNotificationBinding).toHaveBeenCalledWith(binding.id, expect.objectContaining({
      version: 1, dispatchModeKey: 'match', targets: [{ profileKey: 'primary', order: 1,
        condition: { parameterName: 'segment', operatorKey: 'equals', expectedValue: 'priority' } }]
    }), expect.any(AbortSignal));
    expect(showSuccess).toHaveBeenCalledOnce();
    wrapper.unmount();
  });

  it('Match 的参数名或条件缺失时阻止保存', async () => {
    const matched = { ...binding, draftDispatchModeKey: 'match' };
    listMock.mockResolvedValue({ items: [matched], page: 1, pageSize: 20, total: 1 });
    const wrapper = mountWithPermissions(['notifications.bindings.read', 'notifications.bindings.update']);
    await flushPromises();
    await wrapper.get('.notification-bindings-table__key').trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="notification-bindings-save"]').trigger('click');
    await flushPromises();
    expect(updateNotificationBinding).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('存在条件不携带比较常量，页面不接受脚本式参数名', async () => {
    const matched = { ...binding, draftDispatchModeKey: 'match', draftJson: JSON.stringify({
      producerKey: 'tests.orders', sceneKey: 'order.shipped', channelKey: 'test',
      targets: [{ profileKey: 'primary', order: 1, condition: { parameterName: 'segment', operatorKey: 'equals', expectedValue: 'standard' } }]
    }) };
    listMock.mockResolvedValue({ items: [matched], page: 1, pageSize: 20, total: 1 });
    vi.mocked(updateNotificationBinding).mockImplementation(async (_, body) => ({
      ...matched, version: 2, draftRevision: 2, draftJson: JSON.stringify(body)
    }));
    const wrapper = mountWithPermissions(['notifications.bindings.read', 'notifications.bindings.update']);
    await flushPromises();
    await wrapper.get('.notification-bindings-table__key').trigger('click');
    await flushPromises();
    await wrapper.findAllComponents({ name: 'ElSelect' }).at(-1)!.setValue('exists');
    await wrapper.get('[data-testid="notification-condition-parameter"]').setValue('segment.length');
    await wrapper.get('[data-testid="notification-bindings-save"]').trigger('click');
    await flushPromises();
    expect(updateNotificationBinding).not.toHaveBeenCalled();
    await wrapper.get('[data-testid="notification-condition-parameter"]').setValue('segment');
    expect(wrapper.find('[data-testid="notification-condition-value"]').exists()).toBe(false);
    await wrapper.get('[data-testid="notification-bindings-save"]').trigger('click');
    await flushPromises();
    expect(updateNotificationBinding).toHaveBeenCalledWith(binding.id, expect.objectContaining({ targets: [
      { profileKey: 'primary', order: 1, condition: { parameterName: 'segment', operatorKey: 'exists', expectedValue: null } }
    ] }), expect.any(AbortSignal));
    expect(showSuccess).toHaveBeenCalledOnce();
    wrapper.unmount();
  });

  const read = 'notifications.bindings.read';
  const update = 'notifications.bindings.update';
  const publish = 'notifications.bindings.publish';
  const profiles = 'notifications.provider_profiles.read';
  const other = '0198f36e-f7a7-7c52-9cbb-774e67411208';
  const field = (name: string) => '[data-testid="notification-bindings-' + name + '"]';
  const published = {
    ...binding, latestPublishedVersionId: other, latestPublishedVersionNumber: 1, latestProducerKey: 'tests.orders',
    latestSceneKey: 'order.shipped', latestChannelKey: 'test', latestDispatchModeKey: 'single', version: 2,
    latestBindingTargetsJson: JSON.stringify([{ profileKey: 'primary', profileVersionId: other, order: 1 }])
  };

  const profile = { id: other, profileKey: 'alternate', providerTypeKey: 'email.smtp', isEnabled: true,
    nonSecretConfigJson: '{}', latestPublishedVersionId: other, latestPublishedVersionNumber: 1,
    secretStatus: 'configured', draftRevision: 1, latestAdapterVersion: '1', version: 2,
    createdAtUtc: binding.createdAtUtc, updatedAtUtc: null };

  it('更新冲突后保留输入，禁用操作直到刷新', async () => {
    vi.mocked(updateNotificationBinding).mockRejectedValueOnce({ status: 409,
      code: 'notifications.binding_concurrency_conflict', title: '版本冲突' });
    const wrapper = mountWithPermissions([read, update, publish]);
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    await wrapper.get(field('scene')).setValue('unsaved');
    await wrapper.get(field('save')).trigger('click');
    await flushPromises();
    expect(wrapper.get<HTMLInputElement>(field('scene')).element.value).toBe('unsaved');
    expect(wrapper.get<HTMLButtonElement>(field('save')).element.disabled).toBe(true);
    expect(wrapper.get<HTMLButtonElement>(field('publish')).element.disabled).toBe(true);
    await wrapper.get(field('refresh')).trigger('click');
    await flushPromises();
    expect(wrapper.find(field('save')).exists()).toBe(false);
    expect(updateNotificationBinding).toHaveBeenCalledOnce();
  });

  it('续取渠道配置保留编辑内容，重复目标不添加，单发不能提交多个目标', async () => {
    const first = Array.from({ length: 100 }, (_, i) => ({ ...profile, profileKey: 'target-' + i,
      id: '019bc2b1-2a40-7cc3-8992-' + String(i).padStart(12, '0') }));
    profilesMock.mockResolvedValueOnce({ items: first, page: 1, pageSize: 100, total: 101 })
      .mockResolvedValueOnce({ items: [profile], page: 2, pageSize: 100, total: 101 });
    const wrapper = mountWithPermissions([read, update, profiles]);
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    await wrapper.get(field('scene')).setValue('changed');
    await wrapper.get(field('more-profiles')).trigger('click');
    await flushPromises();
    expect(profilesMock).toHaveBeenLastCalledWith(2, 100, expect.any(AbortSignal));
    expect(wrapper.get<HTMLInputElement>(field('scene')).element.value).toBe('changed');
    expect(wrapper.find(field('more-profiles')).exists()).toBe(false);
    const selector = wrapper.findAllComponents({ name: 'ElSelect' }).at(-1)!;
    for (let i = 0; i < 2; i++) {
      await selector.setValue(profile.profileKey);
      await wrapper.get(field('target-add')).trigger('click');
    }
    expect(wrapper.findAll(field('target-remove'))).toHaveLength(2);
    await wrapper.get(field('save')).trigger('click');
    await flushPromises();
    expect(updateNotificationBinding).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('扇出达到 16 个目标后禁止继续添加', async () => {
    const draft = JSON.parse(binding.draftJson);
    draft.targets = Array.from({ length: 16 }, (_, i) => ({ profileKey: 'target-' + i, order: i + 1 }));
    listMock.mockResolvedValueOnce({ items: [{ ...binding, draftDispatchModeKey: 'fan_out', draftJson: JSON.stringify(draft) }],
      page: 1, pageSize: 20, total: 1 });
    profilesMock.mockResolvedValueOnce({ items: [profile], page: 1, pageSize: 100, total: 1 });
    const wrapper = mountWithPermissions([read, update, profiles]);
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    await wrapper.findAllComponents({ name: 'ElSelect' }).at(-1)!.setValue(profile.profileKey);
    expect(wrapper.get<HTMLButtonElement>(field('target-add')).element.disabled).toBe(true);
  });

  it('缺少绑定读取权限时不请求绑定或渠道目录', async () => {
    const wrapper = mountWithPermissions([update, publish, profiles]);
    await flushPromises();
    expect(listMock).not.toHaveBeenCalled();
    expect(profilesMock).not.toHaveBeenCalled();
    expect(wrapper.find(field('refresh')).exists()).toBe(false);
  });

  it('仅发布用户可核对已保存目标，不请求配置、不允许更改字段', async () => {
    vi.mocked(publishNotificationBinding).mockResolvedValueOnce(published);
    listMock.mockResolvedValueOnce({ items: [binding], page: 1, pageSize: 20, total: 1 })
      .mockResolvedValueOnce({ items: [{ ...published, latestPublishedVersionNumber: null }], page: 1, pageSize: 20, total: 1 });
    const wrapper = mountWithPermissions([read, publish, profiles]);
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    expect(profilesMock).not.toHaveBeenCalled();
    expect(wrapper.get<HTMLInputElement>(field('producer')).element.disabled).toBe(true);
    expect(wrapper.find(field('target-remove')).exists()).toBe(false);
    expect(wrapper.find(field('save')).exists()).toBe(false);
    await wrapper.get(field('publish')).trigger('click');
    await flushPromises();
    expect(publishNotificationBinding).toHaveBeenCalledWith(binding.id, 1, expect.any(AbortSignal));
    expect(showSuccess).toHaveBeenCalledOnce();
    expect(wrapper.text()).toContain('已发布');
  });

  it('未保存的改动不允许发布原草稿，恢复原值后允许发布', async () => {
    const wrapper = mountWithPermissions([read, update, publish]);
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    await wrapper.get(field('scene')).setValue('order.changed');
    expect(wrapper.text()).toContain('请先保存草稿');
    expect(wrapper.get<HTMLButtonElement>(field('publish')).element.disabled).toBe(true);
    await wrapper.get(field('publish')).trigger('click');
    expect(publishNotificationBinding).not.toHaveBeenCalled();
    await wrapper.get(field('scene')).setValue('order.shipped');
    expect(wrapper.get<HTMLButtonElement>(field('publish')).element.disabled).toBe(false);
  });

  it('扇出确认只覆盖当前目标，修改目标后不能复用', async () => {
    listMock.mockResolvedValueOnce({ items: [{ ...binding, draftDispatchModeKey: 'fan_out' }], page: 1, pageSize: 20, total: 1 });
    const wrapper = mountWithPermissions([read, update, publish]);
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    expect(wrapper.get<HTMLButtonElement>(field('publish')).element.disabled).toBe(true);
    const ack = wrapper.getComponent({ name: 'ElCheckbox' });
    await ack.setValue(true);
    expect(wrapper.get<HTMLButtonElement>(field('publish')).element.disabled).toBe(false);
    await wrapper.get(field('target-remove')).trigger('click');
    expect(ack.props('modelValue')).toBe(false);
    expect(wrapper.get<HTMLButtonElement>(field('publish')).element.disabled).toBe(true);
  });

  it('非匹配模式不会再把旧草稿的隐藏条件写回服务端', async () => {
    const row = { ...binding, draftDispatchModeKey: 'match', draftJson: JSON.stringify({
      ...JSON.parse(binding.draftJson), targets: [{ profileKey: 'primary', order: 1,
        condition: { parameterName: 'level', operatorKey: 'equals', expectedValue: 'gold' } }]
    }) };
    listMock.mockResolvedValueOnce({ items: [row], page: 1, pageSize: 20, total: 1 });
    vi.mocked(updateNotificationBinding).mockResolvedValueOnce({ ...binding, version: 2, draftRevision: 2 });
    const wrapper = mountWithPermissions([read, update]);
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    await wrapper.getComponent({ name: 'ElSelect' }).setValue('single');
    await wrapper.get(field('save')).trigger('click');
    await flushPromises();
    expect(updateNotificationBinding).toHaveBeenCalledWith(binding.id,
      expect.objectContaining({ dispatchModeKey: 'single', targets: [{ profileKey: 'primary', order: 1 }] }), expect.any(AbortSignal));
    expect(showSuccess).toHaveBeenCalledOnce();
  });

  it('会话切换取消旧的绑定和渠道读取，迟到结果不回填', async () => {
    let finish!: (rows: typeof binding[]) => void;
    listMock.mockImplementationOnce(() => new Promise(resolve => {
      finish = items => resolve({ items, page: 1, pageSize: 20, total: items.length });
    })).mockResolvedValueOnce({ items: [], page: 1, pageSize: 20, total: 0 });
    let fail!: (error: Error) => void;
    profilesMock.mockImplementationOnce(() => new Promise((_, reject) => { fail = reject; }));
    const wrapper = mountWithPermissions([read, update, profiles]);
    const session = useSessionStore();
    session.switching = true;
    expect(listMock.mock.calls[0]![2]?.aborted).toBe(true);
    expect(profilesMock.mock.calls[0]![2]?.aborted).toBe(true);
    session.currentUser = { ...session.currentUser!, tenantId: other, scope: 'tenant:' + other.replaceAll('-', '') };
    session.switching = false;
    await flushPromises();
    finish([binding]);
    fail(Error('offline'));
    await flushPromises();
    expect(wrapper.text()).not.toContain(binding.bindingKey);
    expect(showProblem).not.toHaveBeenCalled();
  });

  it('表单验证中撤权不发请求，重新授予后必须重新选择', async () => {
    const wrapper = mountWithPermissions([read, update]);
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    const pending = wrapper.get(field('save')).trigger('click');
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, permissions: [read] };
    session.currentUser = { ...session.currentUser!, permissions: [read, update] };
    await pending;
    await flushPromises();
    expect(updateNotificationBinding).not.toHaveBeenCalled();
    expect(wrapper.find(field('save')).exists()).toBe(false);
  });

  it('保存只提交一次，切换账号后旧请求不能回填或提示成功', async () => {
    let finish!: (row: typeof binding) => void;
    vi.mocked(updateNotificationBinding).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    const wrapper = mountWithPermissions([read, update]);
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    const save = wrapper.get(field('save'));
    await Promise.all([save.trigger('click'), save.trigger('click')]);
    await flushPromises();
    expect(updateNotificationBinding).toHaveBeenCalledOnce();
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, id: other, sessionId: other };
    expect(vi.mocked(updateNotificationBinding).mock.calls[0]![2]?.aborted).toBe(true);
    finish({ ...binding, version: 2, draftRevision: 2 });
    await flushPromises();
    expect(showSuccess).not.toHaveBeenCalled();
    expect(wrapper.find(field('save')).exists()).toBe(false);
  });

  it('保存后列表已出现并发新版本时不把旧内容绑定到新版本', async () => {
    vi.mocked(updateNotificationBinding).mockResolvedValueOnce({ ...binding, version: 2, draftRevision: 2 });
    listMock.mockResolvedValueOnce({ items: [binding], page: 1, pageSize: 20, total: 1 })
      .mockResolvedValueOnce({ items: [{ ...binding, version: 3, draftRevision: 3 }], page: 1, pageSize: 20, total: 1 });
    const wrapper = mountWithPermissions([read, update, publish]);
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    await wrapper.get(field('save')).trigger('click');
    await flushPromises();
    expect(wrapper.find(field('save')).exists()).toBe(false);
    expect(wrapper.find(field('publish')).exists()).toBe(false);
  });

  it('渠道目录故障不影响读取绑定，刷新失败清除旧操作', async () => {
    profilesMock.mockRejectedValueOnce(Error('offline'));
    const wrapper = mountWithPermissions([read, update, profiles]);
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    expect(wrapper.find(field('more-profiles')).exists()).toBe(true);
    expect(showProblem).toHaveBeenCalledOnce();
    listMock.mockRejectedValueOnce(Error('offline'));
    await wrapper.get(field('refresh')).trigger('click');
    await flushPromises();
    expect(wrapper.text()).toContain('无法加载场景绑定');
    expect(wrapper.find(field('save')).exists()).toBe(false);
    expect(wrapper.find(field('load')).exists()).toBe(false);
  });

  it.each(['{}', '{', '{"producerKey":"a","sceneKey":"b","channelKey":"email","targets":[null]}'])(
    '无法解析草稿时不开放发布 %#', async draftJson => {
      listMock.mockResolvedValueOnce({ items: [{ ...binding, draftJson }], page: 1, pageSize: 20, total: 1 });
      const wrapper = mountWithPermissions([read, publish]);
      await flushPromises();
      await wrapper.get(field('load')).trigger('click');
      expect(wrapper.find(field('publish')).exists()).toBe(false);
      expect(showWarning).toHaveBeenCalledOnce();
    });

  it.each([{ id: other }, { version: 1 }, { latestBindingTargetsJson: '[]' }, { latestSceneKey: 'wrong' }])(
    '错配的发布回执不能报告成功或重用版本 %#', async mismatch => {
      vi.mocked(publishNotificationBinding).mockResolvedValueOnce({ ...published, ...mismatch });
      const wrapper = mountWithPermissions([read, publish]);
      await flushPromises();
      await wrapper.get(field('load')).trigger('click');
      await wrapper.get(field('publish')).trigger('click');
      await flushPromises();
      expect(showSuccess).not.toHaveBeenCalled();
      expect(showProblem).toHaveBeenCalledOnce();
      expect(wrapper.get<HTMLButtonElement>(field('publish')).element.disabled).toBe(true);
    });
});
