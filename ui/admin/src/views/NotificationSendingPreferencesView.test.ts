import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import NotificationSendingPreferencesView from './NotificationSendingPreferencesView.vue';
import { useSessionStore } from '../auth/session';
import {
  listMyNotificationPreferences, listMyNotificationPreferenceChannels, updateMyNotificationPreference
} from '../api/notification-platform';
import { showProblem, showSuccess } from '../feedback/fullNetMessage';

vi.mock('../api/notification-platform', () => ({
  listMyNotificationPreferences: vi.fn(),
  listMyNotificationPreferenceChannels: vi.fn(),
  updateMyNotificationPreference: vi.fn()
}));
vi.mock('../feedback/fullNetMessage', () => ({
  showProblem: vi.fn(), showSuccess: vi.fn(), showWarning: vi.fn()
}));

const saved = {
  id: '019bc2b1-2a40-7cc3-8992-a80de51bf299',
  userId: '019bc2b1-2a40-7cc3-8992-a80de51bf296',
  channelKey: 'email',
  channelOptedOut: true,
  marketingConsentGranted: false,
  quietHoursJson: null,
  updatedAtUtc: '2026-10-22T00:00:00Z',
  version: 3
};

function page(permissions: string[]) {
  const pinia = createPinia();
  setActivePinia(pinia);
  useSessionStore().state = 'authenticated';
  useSessionStore().currentUser = {
    id: saved.userId, username: 'admin', displayName: '管理员', tenantId: null,
    actorScope: 'host', scope: 'host', isSuperAdministrator: false,
    passwordChangeRequired: false, permissions,
    sessionId: '019bc2b1-2a40-7cc3-8992-a80de51bf297',
    preferredLocale: 'zh-CN', profileVersion: 1
  };
  return mount(NotificationSendingPreferencesView, { global: { plugins: [pinia] } });
}

describe('发送偏好页面', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(listMyNotificationPreferences).mockReset().mockResolvedValue([saved]);
    vi.mocked(listMyNotificationPreferenceChannels).mockReset().mockResolvedValue(['email', 'inbox']);
    vi.mocked(updateMyNotificationPreference).mockReset().mockResolvedValue({ ...saved, version: 4 });
  });

  it('无读取权限不发请求也不渲染保存', async () => {
    const wrapper = page([]);
    await flushPromises();
    expect(listMyNotificationPreferences).not.toHaveBeenCalled();
    expect(listMyNotificationPreferenceChannels).not.toHaveBeenCalled();
    expect(wrapper.find('[data-testid="preference-save"]').exists()).toBe(false);
  });

  it('只读会话看见渠道与已保存偏好，不渲染写入口', async () => {
    const wrapper = page(['notifications.preferences.read']);
    await flushPromises();
    expect(wrapper.find('[data-channel="email"]').exists()).toBe(true);
    expect(wrapper.find('[data-channel="inbox"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="preference-save"]').exists()).toBe(false);
    expect(updateMyNotificationPreference).not.toHaveBeenCalled();
  });

  it('保存只发送当前渠道发送意愿，成功使用权威响应刷新', async () => {
    const wrapper = page(['notifications.preferences.read', 'notifications.preferences.update']);
    await flushPromises();
    await wrapper.get('[data-channel="email"] [data-testid="preference-save"]').trigger('click');
    await flushPromises();
    expect(updateMyNotificationPreference).toHaveBeenCalledWith('email', {
      channelKey: 'email', channelOptedOut: true, marketingConsentGranted: false, quietHoursJson: null
    }, expect.any(AbortSignal));
    expect(showSuccess).toHaveBeenCalledOnce();
  });

  it('服务端拒绝统一反馈，保留可重试表单', async () => {
    const problem = { status: 409, code: 'notifications.binding_concurrency_conflict', title: '偏好已变更' };
    vi.mocked(updateMyNotificationPreference).mockRejectedValueOnce(problem);
    const wrapper = page(['notifications.preferences.read', 'notifications.preferences.update']);
    await flushPromises();
    await wrapper.get('[data-channel="email"] [data-testid="preference-save"]').trigger('click');
    await flushPromises();
    expect(showProblem).toHaveBeenCalledWith(problem, '发送偏好保存未完成。');
    expect(wrapper.find('[data-channel="email"]').exists()).toBe(true);
  });

  it('加载失败不伪造空成功或保留可编辑旧数据', async () => {
    vi.mocked(listMyNotificationPreferences).mockRejectedValueOnce(Error('offline'));
    const wrapper = page(['notifications.preferences.read', 'notifications.preferences.update']);
    await flushPromises();
    expect(wrapper.text()).toContain('无法加载发送偏好');
    expect(wrapper.find('[data-testid="preference-save"]').exists()).toBe(false);
  });

  const read = 'notifications.preferences.read';
  const update = 'notifications.preferences.update';
  const otherId = '019bc2b1-2a40-7cc3-8992-a80de51bf298';
  const emailSave = '[data-channel="email"] [data-testid="preference-save"]';

  it('切换账号取消旧目录和偏好读取，忽略迟到的旧渠道', async () => {
    let finish!: (items: typeof saved[]) => void;
    vi.mocked(listMyNotificationPreferences).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }))
      .mockResolvedValueOnce([]);
    vi.mocked(listMyNotificationPreferenceChannels).mockResolvedValueOnce(['email']).mockResolvedValueOnce(['inbox']);
    const wrapper = page([read, update]);
    const signal = vi.mocked(listMyNotificationPreferences).mock.calls[0]![0]!;
    expect(listMyNotificationPreferenceChannels).toHaveBeenCalledWith(signal);
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, id: otherId };
    expect(signal.aborted).toBe(true);
    await flushPromises();
    finish([saved]);
    await flushPromises();
    expect(wrapper.find('[data-channel="inbox"]').exists()).toBe(true);
    expect(wrapper.find(emailSave).exists()).toBe(false);
    expect(wrapper.text()).not.toContain('无法加载发送偏好');
  });

  it('保存期间禁止重复提交，切换租户后旧回执不影响新表单', async () => {
    let finish!: (item: typeof saved) => void;
    vi.mocked(updateMyNotificationPreference).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    const wrapper = page([read, update]);
    await flushPromises();
    const button = wrapper.get(emailSave);
    await Promise.all([button.trigger('click'), button.trigger('click')]);
    expect(updateMyNotificationPreference).toHaveBeenCalledOnce();
    const session = useSessionStore();
    session.switching = true;
    expect(vi.mocked(updateMyNotificationPreference).mock.calls[0]![2]?.aborted).toBe(true);
    await flushPromises();
    expect(wrapper.find(emailSave).exists()).toBe(false);
    vi.mocked(listMyNotificationPreferences).mockResolvedValueOnce([]);
    session.currentUser = { ...session.currentUser!, tenantId: otherId, scope: 'tenant:' + otherId.replaceAll('-', '') };
    session.switching = false;
    await flushPromises();
    finish({ ...saved, version: 4 });
    await flushPromises();
    expect(showSuccess).not.toHaveBeenCalled();
    expect(showProblem).not.toHaveBeenCalled();
    await wrapper.get(emailSave).trigger('click');
    await flushPromises();
    expect(updateMyNotificationPreference).toHaveBeenLastCalledWith('email',
      expect.objectContaining({ channelOptedOut: false }), expect.any(AbortSignal));
  });

  it('撤销读取权限后立即移除渠道，迟到的保存错误不再提示', async () => {
    let fail!: (error: Error) => void;
    vi.mocked(updateMyNotificationPreference).mockImplementationOnce(() => new Promise((_, reject) => { fail = reject; }));
    const wrapper = page([read, update]);
    await flushPromises();
    await wrapper.get(emailSave).trigger('click');
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, permissions: [update] };
    fail(new Error('offline'));
    await flushPromises();
    expect(wrapper.find('[data-channel]').exists()).toBe(false);
    expect(showProblem).not.toHaveBeenCalled();
  });

  it('刷新后即使服务端值未变也重置未保存的营销选择', async () => {
    const wrapper = page([read, update]);
    await flushPromises();
    const check = '[data-channel="email"] input[type="checkbox"]';
    await wrapper.get(check).setValue(true);
    expect(wrapper.get<HTMLInputElement>(check).element.checked).toBe(true);
    await wrapper.get('[data-testid="preferences-refresh"]').trigger('click');
    await flushPromises();
    expect(wrapper.get<HTMLInputElement>(check).element.checked).toBe(false);
    expect(updateMyNotificationPreference).not.toHaveBeenCalled();
  });

  it.each([
    { items: [{ ...saved, userId: otherId }], channels: ['email'] },
    { items: [saved, saved], channels: ['email'] },
    { items: [saved], channels: ['email', 'email'] }
  ])('拒绝其他账号或重复的渠道数据 %#', async ({ items, channels }) => {
    vi.mocked(listMyNotificationPreferences).mockResolvedValueOnce(items);
    vi.mocked(listMyNotificationPreferenceChannels).mockResolvedValueOnce(channels);
    const wrapper = page([read, update]);
    await flushPromises();
    expect(wrapper.text()).toContain('无法加载发送偏好');
    expect(wrapper.find('[data-channel]').exists()).toBe(false);
  });

  it.each([{ userId: otherId }, { channelKey: 'inbox' }, { id: otherId }, { version: 3 }])(
    '拒绝错配或版本未推进的保存回执 %#', async fields => {
      vi.mocked(updateMyNotificationPreference).mockResolvedValueOnce({ ...saved, version: 4, ...fields });
      const wrapper = page([read, update]);
      await flushPromises();
      await wrapper.get(emailSave).trigger('click');
      await flushPromises();
      expect(showSuccess).not.toHaveBeenCalled();
      expect(showProblem).toHaveBeenCalledOnce();
    });
});
