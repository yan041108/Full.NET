import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { ElForm } from 'element-plus';
import NotificationPreferencesView from './NotificationPreferencesView.vue';
import { useSessionStore } from '../auth/session';
import { showProblem, showSuccess } from '../feedback/fullNetMessage';
import {
  createMyRecipientEndpoint,
  deleteMyRecipientEndpoint,
  listMyRecipientEndpoints,
  listNotificationProviderProfiles,
  sendMyRecipientEndpointVerification,
  verifyMyRecipientEndpoint
} from '../api/notification-platform';

vi.mock('../api/notification-platform', () => ({
  createMyRecipientEndpoint: vi.fn(),
  deleteMyRecipientEndpoint: vi.fn(),
  listMyRecipientEndpoints: vi.fn(),
  listNotificationProviderProfiles: vi.fn(),
  sendMyRecipientEndpointVerification: vi.fn(),
  verifyMyRecipientEndpoint: vi.fn()
}));
vi.mock('../feedback/fullNetMessage', () => ({
  showSuccess: vi.fn(),
  showProblem: vi.fn()
}));

const profile = {
  id: '0198f36e-f7a7-7c52-9cbb-774e67411202',
  profileKey: 'qq-smtp',
  providerTypeKey: 'email.smtp',
  nonSecretConfigJson: '{"host":"smtp.qq.com"}',
  secretStatus: 'configured',
  isEnabled: true,
  draftRevision: 1,
  latestPublishedVersionId: '0198f36e-f7a7-7c52-9cbb-774e67411203',
  latestPublishedVersionNumber: 1,
  latestAdapterVersion: '1.0.0',
  createdAtUtc: '2026-09-01T00:00:00Z',
  updatedAtUtc: null,
  version: 2
};

const endpoint = {
  id: '0198f36e-f7a7-7c52-9cbb-774e67411204',
  userId: '019bc2b1-2a40-7cc3-8992-a80de51bf296',
  providerProfileVersionId: profile.latestPublishedVersionId,
  endpointKindKey: 'email',
  maskedValue: 'r***@example.test',
  verificationStatusKey: 'pending',
  createdAtUtc: '2026-09-01T00:00:00Z'
};

/** 按指定权限创建通知偏好页，确保写入口只由当前会话精确权限控制。 */
function mountView(permissions: string[]) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.state = 'authenticated';
  session.currentUser = {
    id: endpoint.userId,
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
  return mount(NotificationPreferencesView, { global: { plugins: [pinia], directives: { loading: {} } } });
}

describe('Vue 通知偏好页', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(sendMyRecipientEndpointVerification).mockReset();
    vi.mocked(verifyMyRecipientEndpoint).mockReset();
    vi.mocked(listNotificationProviderProfiles).mockReset().mockResolvedValue({
      items: [profile],
      page: 1,
      pageSize: 100,
      total: 1
    });
    vi.mocked(listMyRecipientEndpoints).mockReset().mockResolvedValue([endpoint]);
    vi.mocked(createMyRecipientEndpoint).mockReset().mockResolvedValue(endpoint);
    vi.mocked(deleteMyRecipientEndpoint).mockReset().mockResolvedValue(undefined);
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('只读用户只看到脱敏端点和待验证状态', async () => {
    const wrapper = mountView(['notifications.preferences.read']);
    await flushPromises();

    expect(wrapper.get('[data-testid="notification-preferences-endpoint-list"]').text())
      .toContain(endpoint.maskedValue);
    expect(wrapper.text()).toContain('待验证');
    expect(wrapper.html()).not.toContain('recipient@example.test');
    expect(wrapper.find('[data-testid="notification-preferences-save"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="notification-preferences-delete"]').exists()).toBe(false);
  });

  it('登记请求只发送 Profile 版本、端点类型和原值', async () => {
    vi.mocked(listMyRecipientEndpoints).mockResolvedValueOnce([]);
    const wrapper = mountView([
      'notifications.preferences.read',
      'notifications.provider_profiles.read',
      'notifications.preferences.update'
    ]);
    await flushPromises();

    const rawValue = 'recipient@example.test';
    await wrapper.get('[data-testid="notification-preferences-email"]').setValue(rawValue);
    await wrapper.get('[data-testid="notification-preferences-save"]').trigger('click');
    await flushPromises();

    expect(createMyRecipientEndpoint).toHaveBeenCalledWith({
      providerProfileVersionId: profile.latestPublishedVersionId,
      endpointKindKey: 'email',
      rawValue
    }, expect.any(AbortSignal));
    expect(wrapper.find('[data-testid="notification-preferences-email"]').exists()).toBe(false);
    expect(wrapper.text()).toContain(endpoint.maskedValue);
  });

  it('未发布或停用的 SMTP Profile 不提供登记入口', async () => {
    vi.mocked(listMyRecipientEndpoints).mockResolvedValueOnce([]);
    vi.mocked(listNotificationProviderProfiles).mockResolvedValueOnce({
      items: [{ ...profile, isEnabled: false }],
      page: 1,
      pageSize: 100,
      total: 1
    });
    const wrapper = mountView([
      'notifications.preferences.read',
      'notifications.provider_profiles.read',
      'notifications.preferences.update'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="notification-preferences-no-profile"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="notification-preferences-save"]').exists()).toBe(false);
  });

  it('保存失败通过统一反馈展示服务端拒绝，不清空用户输入', async () => {
    vi.mocked(listMyRecipientEndpoints).mockResolvedValueOnce([]);
    const problem = { status: 409, code: 'notifications.endpoint_conflict', title: '收件端点冲突' };
    vi.mocked(createMyRecipientEndpoint).mockRejectedValueOnce(problem);
    const wrapper = mountView([
      'notifications.preferences.read',
      'notifications.provider_profiles.read',
      'notifications.preferences.update'
    ]);
    await flushPromises();
    await wrapper.get('[data-testid="notification-preferences-email"]').setValue('recipient@example.test');
    await wrapper.get('[data-testid="notification-preferences-save"]').trigger('click');
    await flushPromises();
    expect(showProblem).toHaveBeenCalledWith(problem, '收件端点操作未完成。');
    expect(wrapper.get<HTMLInputElement>('[data-testid="notification-preferences-email"]').element.value)
      .toBe('recipient@example.test');
  });

  it('待验证端点可发送并校验验证码', async () => {
    vi.mocked(sendMyRecipientEndpointVerification).mockResolvedValue({
      expiresAtUtc: '2026-09-01T00:15:00Z',
      resendAvailableAtUtc: '2026-09-01T00:01:00Z'
    });
    vi.mocked(verifyMyRecipientEndpoint).mockResolvedValue({
      ...endpoint,
      verificationStatusKey: 'verified'
    });
    const wrapper = mountView([
      'notifications.preferences.read',
      'notifications.preferences.update'
    ]);
    await flushPromises();
    await wrapper.get('[data-testid="notification-preferences-send-code"]').trigger('click');
    await flushPromises();
    expect(sendMyRecipientEndpointVerification).toHaveBeenCalledWith(endpoint.id, expect.any(AbortSignal));
    await wrapper.get('[data-testid="notification-preferences-code"]').setValue('123456');
    await wrapper.get('[data-testid="notification-preferences-verify"]').trigger('click');
    await flushPromises();
    expect(verifyMyRecipientEndpoint).toHaveBeenCalledWith(endpoint.id, '123456', expect.any(AbortSignal));
    expect(wrapper.text()).toContain('已验证');
  });

  it('发送验证码后按 resendAvailableAtUtc 展示倒计时并禁用重发', async () => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-09-01T00:00:00.000Z'));
    vi.mocked(sendMyRecipientEndpointVerification).mockResolvedValue({
      expiresAtUtc: '2026-09-01T00:15:00Z',
      resendAvailableAtUtc: '2026-09-01T00:01:00Z'
    });
    const wrapper = mountView([
      'notifications.preferences.read',
      'notifications.preferences.update'
    ]);
    await flushPromises();

    const sendButton = wrapper.get('[data-testid="notification-preferences-send-code"]');
    expect((sendButton.element as HTMLButtonElement).disabled).toBe(false);

    await sendButton.trigger('click');
    await flushPromises();

    expect(sendMyRecipientEndpointVerification).toHaveBeenCalledWith(endpoint.id, expect.any(AbortSignal));
    expect((sendButton.element as HTMLButtonElement).disabled).toBe(true);
    expect(sendButton.text()).toContain('60');
    await wrapper.get(field('load')).trigger('click');
    await flushPromises();
    expect(wrapper.get(field('send-code')).text()).toContain('60');

    vi.advanceTimersByTime(60_000);
    await flushPromises();

    expect(wrapper.get<HTMLButtonElement>(field('send-code')).element.disabled).toBe(false);
    expect(wrapper.get(field('send-code')).text()).toContain('重新发送');
    wrapper.unmount();
  });

  const read = 'notifications.preferences.read';
  const update = 'notifications.preferences.update';
  const profilesRead = 'notifications.provider_profiles.read';
  const permissions = [read, update, profilesRead];
  const otherId = '019bc2b1-2a40-7cc3-8992-a80de51bf299';
  const field = (name: string) => '[data-testid="notification-preferences-' + name + '"]';

  function firstPage() {
    const inactive = Array.from({ length: 99 }, (_, index) => ({
      ...profile, id: '019bc2b1-2a40-7cc3-8992-' + String(index).padStart(12, '0'), isEnabled: false
    }));
    return { items: [profile, ...inactive], page: 1, pageSize: 100, total: 101 };
  }

  it('第一页可用配置已登记时可续取下一页，不误报全部登记', async () => {
    vi.mocked(listNotificationProviderProfiles).mockResolvedValueOnce(firstPage()).mockResolvedValueOnce({
      items: [{ ...profile, id: otherId, profileKey: 'sms', providerTypeKey: 'sms.aliyun', latestPublishedVersionId: otherId }],
      page: 2, pageSize: 100, total: 101
    });
    const wrapper = mountView(permissions);
    await flushPromises();
    expect(wrapper.find(field('no-profile')).exists()).toBe(false);
    await wrapper.get(field('more-profiles')).trigger('click');
    await flushPromises();
    expect(listNotificationProviderProfiles).toHaveBeenLastCalledWith(2, 100, expect.any(AbortSignal));
    expect(wrapper.find(field('phone')).exists()).toBe(true);
    expect(wrapper.find(field('more-profiles')).exists()).toBe(false);
  });

  it('续页错配保留当前地址，撤销渠道权限后拒绝迟到的续页', async () => {
    vi.mocked(listMyRecipientEndpoints).mockResolvedValue([]);
    let finish!: (result: ReturnType<typeof firstPage>) => void;
    vi.mocked(listNotificationProviderProfiles).mockResolvedValueOnce(firstPage())
      .mockResolvedValueOnce(firstPage())
      .mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    const wrapper = mountView(permissions);
    await flushPromises();
    await wrapper.get(field('email')).setValue('draft@example.test');
    await wrapper.get(field('more-profiles')).trigger('click');
    await flushPromises();
    expect(showProblem).toHaveBeenCalledOnce();
    expect(wrapper.get<HTMLInputElement>(field('email')).element.value).toBe('draft@example.test');
    await wrapper.get(field('more-profiles')).trigger('click');
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, permissions: [read, update] };
    expect(vi.mocked(listNotificationProviderProfiles).mock.calls[2]![2]?.aborted).toBe(true);
    finish({ items: [{ ...profile, id: otherId, latestPublishedVersionId: otherId }], page: 2, pageSize: 100, total: 101 });
    await flushPromises();
    expect(wrapper.find(field('email')).exists()).toBe(false);
    expect(wrapper.find(field('more-profiles')).exists()).toBe(false);
  });

  it('缺少本人读取权限时不加载渠道或端点', async () => {
    const wrapper = mountView([update, profilesRead]);
    await flushPromises();
    expect(listMyRecipientEndpoints).not.toHaveBeenCalled();
    expect(listNotificationProviderProfiles).not.toHaveBeenCalled();
    expect(wrapper.find(field('load')).exists()).toBe(false);
  });

  it('切换账号时中止旧读取，迟到的旧掩码不再出现', async () => {
    let finish!: (rows: typeof endpoint[]) => void;
    vi.mocked(listMyRecipientEndpoints).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }))
      .mockResolvedValueOnce([]);
    const wrapper = mountView(permissions);
    const signal = vi.mocked(listMyRecipientEndpoints).mock.calls[0]![0]!;
    expect(listNotificationProviderProfiles).toHaveBeenCalledWith(1, 100, signal);
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, id: otherId };
    expect(signal.aborted).toBe(true);
    await flushPromises();
    finish([endpoint]);
    await flushPromises();
    expect(wrapper.text()).not.toContain(endpoint.maskedValue);
    expect(wrapper.text()).toContain('尚未登记');
  });

  it('已有同一配置版本时不重复登记，刷新失败移除旧操作且不显示空成功', async () => {
    const wrapper = mountView(permissions);
    await flushPromises();
    expect(wrapper.text()).toContain('可用渠道均已登记');
    expect(wrapper.find(field('save')).exists()).toBe(false);
    vi.mocked(listMyRecipientEndpoints).mockRejectedValueOnce(Error('offline'));
    await wrapper.get(field('load')).trigger('click');
    await flushPromises();
    expect(wrapper.text()).toContain('无法加载收件端点');
    expect(wrapper.text()).not.toContain('尚未登记');
    expect(wrapper.find(field('delete')).exists()).toBe(false);
    expect(wrapper.find(field('no-profile')).exists()).toBe(false);
  });

  it('拒绝显示其他用户的收件端点', async () => {
    vi.mocked(listMyRecipientEndpoints).mockResolvedValueOnce([{ ...endpoint, userId: otherId }]);
    const wrapper = mountView(permissions);
    await flushPromises();
    expect(wrapper.text()).toContain('无法加载收件端点');
    expect(wrapper.text()).not.toContain(endpoint.maskedValue);
    expect(wrapper.find(field('save')).exists()).toBe(false);
  });

  it('异步校验期间多次登记只提交一次，错配回执不显示成功', async () => {
    vi.mocked(listMyRecipientEndpoints).mockResolvedValueOnce([]);
    vi.mocked(createMyRecipientEndpoint).mockResolvedValueOnce({ ...endpoint, providerProfileVersionId: otherId });
    const wrapper = mountView(permissions);
    await flushPromises();
    await wrapper.get(field('email')).setValue('recipient@example.test');
    const button = wrapper.get(field('save'));
    await Promise.all([button.trigger('click'), button.trigger('click')]);
    await flushPromises();
    expect(createMyRecipientEndpoint).toHaveBeenCalledOnce();
    expect(showProblem).toHaveBeenCalledOnce();
    expect(showSuccess).not.toHaveBeenCalled();
    expect(wrapper.text()).not.toContain(endpoint.maskedValue);
  });

  it('登记表单校验完成前撤权不会提交地址', async () => {
    vi.mocked(listMyRecipientEndpoints).mockResolvedValueOnce([]);
    const wrapper = mountView(permissions);
    await flushPromises();
    await wrapper.get(field('email')).setValue('recipient@example.test');
    const click = wrapper.get(field('save')).trigger('click');
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, permissions: [read] };
    await click;
    await flushPromises();
    expect(createMyRecipientEndpoint).not.toHaveBeenCalled();
    expect(wrapper.find(field('save')).exists()).toBe(false);
  });

  it.each([
    ['sms.aliyun', 'phone', '1234', 'tel'],
    ['im.dingtalk', 'dingtalk-user-id', 'name@wrong', 'text'],
    ['im.wecom', 'wecom-user-id', '-wrong', 'text'],
    ['email.smtp', 'email', 'not-an-email', 'email']
  ])('校验 %s 地址格式，不提交无效值', async (providerTypeKey, name, value, type) => {
    vi.mocked(listMyRecipientEndpoints).mockResolvedValueOnce([]);
    vi.mocked(listNotificationProviderProfiles).mockResolvedValueOnce({
      items: [{ ...profile, providerTypeKey }], page: 1, pageSize: 100, total: 1
    });
    const wrapper = mountView(permissions);
    await flushPromises();
    const input = wrapper.get(field(name));
    expect(input.attributes('type')).toBe(type);
    await input.setValue(value);
    await wrapper.get(field('save')).trigger('click');
    await flushPromises();
    expect(createMyRecipientEndpoint).not.toHaveBeenCalled();
    // 直接核对绑定到地址字段的规则，实际提示的渲染在浏览器用例中验收。
    const rules = wrapper.getComponent(ElForm).props('rules')?.rawValue;
    const rule = Array.isArray(rules) ? rules[0] : rules;
    const feedback = vi.fn();
    rule?.validator?.(rule, value, feedback, { rawValue: value }, {});
    expect(feedback).toHaveBeenCalledWith(new Error('请检查当前渠道的收件地址格式。'));
  });

  it('刷新清空验证码和待删除确认，重新确认后仅删除当前端点', async () => {
    const wrapper = mountView(permissions);
    await flushPromises();
    await wrapper.get(field('code')).setValue('123456');
    await wrapper.get(field('delete')).trigger('click');
    await wrapper.get(field('load')).trigger('click');
    await flushPromises();
    expect(wrapper.get<HTMLInputElement>(field('code')).element.value).toBe('');
    await wrapper.get(field('delete')).trigger('click');
    expect(deleteMyRecipientEndpoint).not.toHaveBeenCalled();
    await wrapper.get(field('delete')).trigger('click');
    await flushPromises();
    expect(deleteMyRecipientEndpoint).toHaveBeenCalledWith(endpoint.id, expect.any(AbortSignal));
    expect(wrapper.find(field('delete')).exists()).toBe(false);
    expect(wrapper.find(field('email')).exists()).toBe(true);
  });

  it('发送期间不能删除，切换租户时取消请求且忽略旧回执', async () => {
    let finish!: (result: { expiresAtUtc: string; resendAvailableAtUtc: string }) => void;
    vi.mocked(sendMyRecipientEndpointVerification).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    const wrapper = mountView(permissions);
    await flushPromises();
    await wrapper.get(field('delete')).trigger('click');
    await wrapper.get(field('send-code')).trigger('click');
    expect(wrapper.get<HTMLButtonElement>(field('delete')).element.disabled).toBe(true);
    const session = useSessionStore();
    session.switching = true;
    expect(vi.mocked(sendMyRecipientEndpointVerification).mock.calls[0]![1]?.aborted).toBe(true);
    vi.mocked(listMyRecipientEndpoints).mockResolvedValueOnce([]);
    session.currentUser = { ...session.currentUser!, tenantId: otherId, scope: 'tenant:' + otherId.replaceAll('-', '') };
    session.switching = false;
    finish({ expiresAtUtc: '2030-01-01T00:15:00Z', resendAvailableAtUtc: '2030-01-01T00:01:00Z' });
    await flushPromises();
    expect(showSuccess).not.toHaveBeenCalled();
    expect(deleteMyRecipientEndpoint).not.toHaveBeenCalled();
    expect(wrapper.text()).not.toContain(endpoint.maskedValue);
  });

  it('非六位数字不发验证请求，错配的已验证回执不替换当前行', async () => {
    vi.mocked(verifyMyRecipientEndpoint).mockResolvedValueOnce({ ...endpoint, id: otherId, verificationStatusKey: 'verified' });
    const wrapper = mountView([read, update]);
    await flushPromises();
    await wrapper.get(field('code')).setValue('12345a');
    expect(wrapper.get<HTMLButtonElement>(field('verify')).element.disabled).toBe(true);
    await wrapper.get(field('verify')).trigger('click');
    expect(verifyMyRecipientEndpoint).not.toHaveBeenCalled();
    await wrapper.get(field('code')).setValue('012345');
    await wrapper.get(field('verify')).trigger('click');
    await flushPromises();
    expect(showProblem).toHaveBeenCalledOnce();
    expect(showSuccess).not.toHaveBeenCalled();
    expect(wrapper.text()).toContain('待验证');
  });

  it('待验证的非短信邮件端点没有验证码入口', async () => {
    vi.mocked(listMyRecipientEndpoints).mockResolvedValueOnce([{ ...endpoint, endpointKindKey: 'wechat_miniprogram' }]);
    const wrapper = mountView([read, update]);
    await flushPromises();
    expect(wrapper.find(field('send-code')).exists()).toBe(false);
    expect(wrapper.find(field('verify')).exists()).toBe(false);
  });
});
