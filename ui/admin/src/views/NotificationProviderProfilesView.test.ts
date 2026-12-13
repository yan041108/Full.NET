import { ElMessageBox, type MessageBoxData } from 'element-plus';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import NotificationProviderProfilesView from './NotificationProviderProfilesView.vue';
import { useSessionStore } from '../auth/session';
import {
  createNotificationProviderProfile,
  disableNotificationProviderProfile,
  enableNotificationProviderProfile,
  listNotificationProviderProfiles,
  listNotificationProviderTypes,
  publishNotificationProviderProfile,
  updateNotificationProviderProfile
} from '../api/notification-platform';

vi.mock('../feedback/fullNetMessage', () => ({
  showProblem: vi.fn(), showSuccess: vi.fn(), showWarning: vi.fn()
}));

vi.mock('../api/notification-platform', async importOriginal => ({
  ...await importOriginal<typeof import('../api/notification-platform')>(),
  createNotificationProviderProfile: vi.fn(),
  disableNotificationProviderProfile: vi.fn(),
  enableNotificationProviderProfile: vi.fn(),
  listNotificationProviderProfiles: vi.fn(),
  listNotificationProviderTypes: vi.fn(),
  publishNotificationProviderProfile: vi.fn(),
  updateNotificationProviderProfile: vi.fn()
}));

const typesMock = vi.mocked(listNotificationProviderTypes);
const listMock = vi.mocked(listNotificationProviderProfiles);

const descriptor = {
  providerTypeKey: 'test.notification',
  adapterVersion: '1.0.0',
  supportedChannelKeys: ['test'],
  nonSecretFields: [
    { name: 'endpointBaseUrl', typeKey: 'string', required: true }
  ],
  secretFieldKeys: ['apiToken'],
  supportsNativeAot: true,
  receiptModeKey: 'signed'
};

const profile = {
  id: '0198f36e-f7a7-7c52-9cbb-774e67411202',
  profileKey: 'primary',
  providerTypeKey: 'test.notification',
  nonSecretConfigJson: '{"endpointBaseUrl":"https://example.test"}',
  secretStatus: 'configured',
  isEnabled: false,
  draftRevision: 1,
  latestPublishedVersionId: null,
  latestPublishedVersionNumber: null,
  latestAdapterVersion: '1.0.0',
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
  return mount(NotificationProviderProfilesView, { global: { plugins: [pinia], directives: { loading: {} } } });
}

describe('Vue 渠道配置页', () => {
  afterEach(() => { vi.restoreAllMocks(); });

  beforeEach(() => {
    vi.clearAllMocks();
    typesMock.mockReset().mockResolvedValue([descriptor]);
    listMock.mockReset().mockResolvedValue({
      items: [profile],
      page: 1,
      pageSize: 20,
      total: 1
    });
    vi.mocked(createNotificationProviderProfile).mockReset();
    vi.mocked(updateNotificationProviderProfile).mockReset();
    vi.mocked(publishNotificationProviderProfile).mockReset();
    vi.mocked(enableNotificationProviderProfile).mockReset();
    vi.mocked(disableNotificationProviderProfile).mockReset();
  });

  it('目录为空时显示尚未安装 Provider 且不渲染创建表单', async () => {
    typesMock.mockResolvedValueOnce([]);
    listMock.mockResolvedValueOnce({ items: [], page: 1, pageSize: 20, total: 0 });
    const wrapper = mountWithPermissions([
      'notifications.provider_profiles.read',
      'notifications.provider_profiles.create'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="notification-profiles-empty-catalog"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="notification-profiles-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="notification-profiles-type"] option').exists()).toBe(false);
  });

  it('仅有 read 时不显示写入操作，且不回显密钥引用', async () => {
    const wrapper = mountWithPermissions(['notifications.provider_profiles.read']);
    await flushPromises();
    await wrapper.get('[data-testid="notification-profiles-load"]').trigger('click');
    await flushPromises();

    expect(wrapper.find('[data-testid="notification-profiles-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="notification-profiles-save"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="notification-profiles-enable"]').exists()).toBe(false);
    expect(wrapper.get('[data-testid="notification-profiles-secret-status"]').text()).toContain('configured');
    expect(wrapper.html()).not.toContain('vault://');
    expect(wrapper.html()).not.toContain('apiToken');
  });

  it('编辑权限不能隐式获得发布权限', async () => {
    const wrapper = mountWithPermissions([
      'notifications.provider_profiles.read',
      'notifications.provider_profiles.update'
    ]);
    await flushPromises();
    await wrapper.get('[data-testid="notification-profiles-load"]').trigger('click');
    await flushPromises();

    expect(wrapper.find('[data-testid="notification-profiles-save"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="notification-profiles-publish"]').exists()).toBe(false);
  });

  it('展示 Provider 回执能力标签', async () => {
    const wrapper = mountWithPermissions(['notifications.provider_profiles.read']);
    await flushPromises();
    await wrapper.get('[data-testid="notification-profiles-load"]').trigger('click');
    await flushPromises();

    expect(wrapper.get('[data-testid="notification-profiles-receipt-mode"]').text())
      .toContain('验签回执');
  });

  const field = (name: string) => '[data-testid="notification-profiles-' + name + '"]';
  const permissions = (...actions: string[]) => actions.map(action => 'notifications.provider_profiles.' + action);
  const page = { items: [profile], page: 1, pageSize: 20, total: 1 };

  it('有创建权限但无读取权限时不请求目录、列表或展示创建入口', async () => {
    const wrapper = mountWithPermissions(permissions('create'));
    await flushPromises();
    expect(typesMock).not.toHaveBeenCalled();
    expect(listMock).not.toHaveBeenCalled();
    expect(wrapper.find(field('create')).exists()).toBe(false);
  });

  it('只有创建权限不能在已有配置填写引用', async () => {
    const wrapper = mountWithPermissions(permissions('read', 'create'));
    await flushPromises();
    await wrapper.get(field('secret-reference')).setValue('local://discard');
    await wrapper.get(field('load')).trigger('click');
    expect(wrapper.find(field('secret-reference')).exists()).toBe(false);
    await wrapper.get(field('reset')).trigger('click');
    expect((wrapper.get(field('secret-reference')).element as HTMLInputElement).value).toBe('');
  });

  it('校验配置键、必填字段和引用，保存成功后只展示返回的密钥状态', async () => {
    const wrapper = mountWithPermissions(permissions('read', 'create', 'update'));
    await flushPromises();
    vi.mocked(createNotificationProviderProfile).mockResolvedValue(profile);
    for (const [key, url, ref] of [['bad key', 'address', ''], ['primary', '', ''], ['primary', 'address', 'plain']]) {
      await wrapper.get(field('key')).setValue(key);
      await wrapper.get(field('field-endpointBaseUrl')).setValue(url);
      await wrapper.get(field('secret-reference')).setValue(ref);
      await wrapper.get(field('create')).trigger('click');
      await flushPromises();
    }
    expect(createNotificationProviderProfile).not.toHaveBeenCalled();
    expect(showWarning).toHaveBeenCalledTimes(3);
    await wrapper.get(field('secret-reference')).setValue('local://test');
    await wrapper.get(field('create')).trigger('click');
    await flushPromises();
    expect(createNotificationProviderProfile).toHaveBeenCalledWith({
      profileKey: 'primary', nonSecretConfig: { endpointBaseUrl: 'address' },
      providerTypeKey: descriptor.providerTypeKey, secretReference: 'local://test'
    }, expect.any(AbortSignal));
    expect((wrapper.get(field('secret-reference')).element as HTMLInputElement).value).toBe('');
    expect(wrapper.get(field('secret-status')).text()).toContain('configured');
  });

  it.each(['{}', '{"apiToken":"hidden"}', 'bad'])('异常配置不能保存、发布或启用 %s', async nonSecretConfigJson => {
    listMock.mockResolvedValueOnce({ ...page, items: [{ ...profile, nonSecretConfigJson }] });
    const wrapper = mountWithPermissions(permissions('read', 'update', 'publish', 'enable'));
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    for (const name of ['save', 'publish', 'enable']) expect(wrapper.get(field(name)).attributes('disabled')).toBeDefined();
    expect(wrapper.find(field('secret-reference')).exists()).toBe(false);
    expect(wrapper.text()).not.toContain('hidden');
  });

  it('编辑密钥引用后禁止跳过保存发布或启停', async () => {
    const wrapper = mountWithPermissions(permissions('read', 'update', 'publish', 'enable'));
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    await wrapper.get(field('secret-reference')).setValue('local://changed');
    for (const name of ['publish', 'enable']) expect(wrapper.get(field(name)).attributes('disabled')).toBeDefined();
    expect(wrapper.get(field('save')).attributes('disabled')).toBeUndefined();
  });

  it('启用需确认且文案声明不会自动多发，取消不提交', async () => {
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockRejectedValueOnce('cancel');
    const wrapper = mountWithPermissions(permissions('read', 'enable'));
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    await wrapper.get(field('enable')).trigger('click');
    await flushPromises();
    expect(confirm.mock.calls[0][0]).toContain('不会自动');
    expect(enableNotificationProviderProfile).not.toHaveBeenCalled();
    expect(showProblem).not.toHaveBeenCalled();
  });

  it('目录缺少适配器时仍可按当前版本停用', async () => {
    typesMock.mockResolvedValue([]);
    listMock.mockResolvedValueOnce({ ...page, items: [{ ...profile, isEnabled: true }] });
    vi.spyOn(ElMessageBox, 'confirm').mockResolvedValueOnce('confirm' as MessageBoxData);
    vi.mocked(disableNotificationProviderProfile).mockResolvedValue({ ...profile, version: 2 });
    const wrapper = mountWithPermissions(permissions('read', 'disable'));
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    await wrapper.get(field('disable')).trigger('click');
    await flushPromises();
    expect(disableNotificationProviderProfile).toHaveBeenCalledWith(profile.id, 1, expect.any(AbortSignal));
  });

  it('确认期间撤回权限不能继续启用', async () => {
    let confirm!: () => void;
    vi.spyOn(ElMessageBox, 'confirm').mockImplementationOnce(() => new Promise(resolve => {
      confirm = () => resolve('confirm' as MessageBoxData);
    }));
    const wrapper = mountWithPermissions(permissions('read', 'enable'));
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    await wrapper.get(field('enable')).trigger('click');
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, permissions: permissions('read') };
    confirm();
    await flushPromises();
    expect(enableNotificationProviderProfile).not.toHaveBeenCalled();
    expect(wrapper.find(field('enable')).exists()).toBe(false);
  });

  it('切租户时中止旧目录和列表，迟到的旧结果不覆盖新数据', async () => {
    let complete!: (value: typeof page) => void;
    listMock.mockImplementationOnce(() => new Promise(resolve => { complete = resolve; }))
      .mockResolvedValue({ ...page, items: [{ ...profile, profileKey: 'tenant-profile' }] });
    const wrapper = mountWithPermissions(permissions('read', 'create'));
    await flushPromises();
    const session = useSessionStore();
    const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf298';
    session.currentUser = { ...session.currentUser!, tenantId, scope: 'tenant:' + tenantId.replaceAll('-', '') };
    expect(listMock.mock.calls[0][2]?.aborted).toBe(true);
    expect(typesMock.mock.calls[0][0]?.aborted).toBe(true);
    await flushPromises();
    complete(page);
    await flushPromises();
    expect(wrapper.get(field('load')).text()).toBe('tenant-profile');
    expect(listMock).toHaveBeenCalledTimes(2);
  });

  it('重复点击不重复保存，切换会话后不接收旧提交的成功消息或刷新', async () => {
    let complete!: (value: typeof profile) => void;
    const update = vi.mocked(updateNotificationProviderProfile);
    update.mockImplementationOnce(() => new Promise(resolve => { complete = resolve; }));
    const wrapper = mountWithPermissions(permissions('read', 'update'));
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    await wrapper.get(field('secret-reference')).setValue('local://temporary');
    const button = wrapper.get(field('save'));
    await Promise.all([button.trigger('click'), button.trigger('click')]);
    expect(update).toHaveBeenCalledTimes(1);
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, sessionId: '019bc2b1-2a40-7cc3-8992-a80de51bf299' };
    expect(update.mock.calls[0][2]?.aborted).toBe(true);
    complete(profile);
    await flushPromises();
    expect(showSuccess).not.toHaveBeenCalled();
    expect(listMock).toHaveBeenCalledTimes(2);
    expect(wrapper.find(field('secret-reference')).exists()).toBe(false);
  });

  it('读取失败时丢弃旧目录并允许重试，不把异常当作空目录', async () => {
    const wrapper = mountWithPermissions(permissions('read', 'create'));
    await flushPromises();
    listMock.mockRejectedValueOnce(new Error('offline'));
    await wrapper.get(field('refresh')).trigger('click');
    await flushPromises();
    expect(wrapper.get('[role="alert"]').text()).toContain('无法加载渠道配置');
    for (const name of ['load', 'create', 'empty-catalog']) expect(wrapper.find(field(name)).exists()).toBe(false);
    await wrapper.get(field('refresh')).trigger('click');
    await flushPromises();
    expect(wrapper.get(field('load')).text()).toBe(profile.profileKey);
  });

  it('保存后发现列表版本已前进时不自动选中并发布其他人的修改', async () => {
    const wrapper = mountWithPermissions(permissions('read', 'update', 'publish'));
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    vi.mocked(updateNotificationProviderProfile).mockResolvedValue({ ...profile, version: 2 });
    listMock.mockResolvedValueOnce({ ...page, items: [{ ...profile, version: 3 }] });
    await wrapper.get(field('save')).trigger('click');
    await flushPromises();
    expect(wrapper.find(field('publish')).exists()).toBe(false);
    expect(wrapper.find(field('load')).exists()).toBe(true);
  });
});
