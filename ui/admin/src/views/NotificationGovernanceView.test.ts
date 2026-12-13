import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { ElMessageBox, type MessageBoxData } from 'element-plus';
import NotificationGovernanceView from './NotificationGovernanceView.vue';
import { useSessionStore } from '../auth/session';
import * as api from '../api/notification-platform';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';

vi.mock('../api/notification-platform', () => ({
  listNotificationProducerScenes: vi.fn(), createNotificationProducerScene: vi.fn(),
  updateNotificationProducerScene: vi.fn(), setNotificationProducerSceneEnabled: vi.fn(),
  listNotificationQuotaPolicies: vi.fn(), getNotificationQuotaOutstanding: vi.fn(),
  createNotificationQuotaPolicy: vi.fn(), updateNotificationQuotaPolicy: vi.fn(),
  setNotificationQuotaPolicyEnabled: vi.fn()
}));
vi.mock('../feedback/fullNetMessage', () => ({
  showProblem: vi.fn(), showSuccess: vi.fn(), showWarning: vi.fn()
}));

const scene = {
  id: '019bc2b1-2a40-7cc3-8992-a80de51bf299', producerKey: 'orders', sceneKey: 'shipped',
  policyCategoryKey: 'transactional', allowedChannelKeys: ['inbox'],
  emergencyOverrideAllowed: false, isEnabled: true, version: 7,
  createdAtUtc: '2026-10-22T00:00:00Z', updatedAtUtc: '2026-10-22T00:00:00Z'
};
const quota = {
  id: scene.id, dimensionKey: 'provider', dimensionValue: '*', windowSeconds: 60,
  maxCount: 100, isEnabled: true, version: 9,
  createdAtUtc: scene.createdAtUtc, updatedAtUtc: scene.updatedAtUtc
};

function page(kind: 'scenes' | 'quotas', actions: boolean | string[] = false, read = true) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const resource = kind === 'scenes' ? 'producer_scenes' : 'quotas';
  useSessionStore().state = 'authenticated';
  useSessionStore().currentUser = {
    id: scene.id, username: 'admin', displayName: '管理员', tenantId: null,
    actorScope: 'host', scope: 'host', isSuperAdministrator: false,
    passwordChangeRequired: false,
    permissions: [...(read ? [`notifications.${resource}.read`] : []),
      ...(actions === true ? ['create', 'update', 'set_enabled'] : actions || [])
        .map(action => `notifications.${resource}.${action}`)],
    sessionId: scene.id, preferredLocale: 'zh-CN', profileVersion: 1
  };
  return mount(NotificationGovernanceView, { props: { kind }, global: { plugins: [pinia] } });
}

describe('通知治理控制面', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(api.listNotificationProducerScenes).mockResolvedValue({ items: [scene], page: 1, pageSize: 20, total: 1 });
    vi.mocked(api.listNotificationQuotaPolicies).mockResolvedValue({ items: [quota], page: 1, pageSize: 20, total: 1 });
    vi.mocked(api.getNotificationQuotaOutstanding).mockResolvedValue([{ dimensionKey: 'provider', stateKey: 'pending_reconciliation', count: 4 }]);
    vi.mocked(api.updateNotificationProducerScene).mockResolvedValue({ ...scene, version: 8, allowedChannelKeys: ['email', 'inbox'] });
    vi.mocked(api.updateNotificationQuotaPolicy).mockResolvedValue({ ...quota, version: 10 });
    vi.restoreAllMocks();
  });

  it.each(['scenes', 'quotas'] as const)('无读取权限的 %s 页面不请求也不渲染管理入口', async kind => {
    const wrapper = page(kind, true, false);
    await flushPromises();
    expect(api.listNotificationProducerScenes).not.toHaveBeenCalled();
    expect(api.listNotificationQuotaPolicies).not.toHaveBeenCalled();
    expect(api.getNotificationQuotaOutstanding).not.toHaveBeenCalled();
    expect(wrapper.find('[data-testid="governance-create"]').exists()).toBe(false);
  });

  it.each(['scenes', 'quotas'] as const)('只读 %s 页面没有写按钮', async kind => {
    const wrapper = page(kind);
    await flushPromises();
    expect(wrapper.find('[data-testid="governance-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="governance-edit"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="governance-toggle"]').exists()).toBe(false);
  });

  it.each([
    ['scenes', 'create'], ['scenes', 'update'], ['scenes', 'set_enabled'],
    ['quotas', 'create'], ['quotas', 'update'], ['quotas', 'set_enabled']
  ] as const)('%s 的 %s 授权只创建对应操作入口', async (kind, action) => {
    const wrapper = page(kind, [action]);
    await flushPromises();
    expect(wrapper.find('[data-testid="governance-create"]').exists()).toBe(action === 'create');
    expect(wrapper.find('[data-testid="governance-edit"]').exists()).toBe(action === 'update');
    expect(wrapper.find('[data-testid="governance-toggle"]').exists()).toBe(action === 'set_enabled');
  });

  it.each(['scenes', 'quotas'] as const)('编辑期间撤销 %s 更新权限后不能保存', async kind => {
    const wrapper = page(kind, ['update']);
    await flushPromises();
    await wrapper.get('[data-testid="governance-edit"]').trigger('click');
    const resource = kind === 'scenes' ? 'producer_scenes' : 'quotas';
    useSessionStore().currentUser!.permissions = [`notifications.${resource}.read`];
    await flushPromises();
    expect(wrapper.find('[data-testid="governance-save"]').exists()).toBe(false);
    expect(wrapper.getComponent({ name: 'ElDialog' }).props('modelValue')).toBe(false);
    expect(api.updateNotificationProducerScene).not.toHaveBeenCalled();
    expect(api.updateNotificationQuotaPolicy).not.toHaveBeenCalled();
  });

  it('场景编辑携带原版本，不改名业务标识', async () => {
    const wrapper = page('scenes', true);
    await flushPromises();
    await wrapper.get('[data-testid="governance-edit"]').trigger('click');
    await wrapper.get('[data-testid="governance-channels"]').setValue('inbox, email');
    await wrapper.get('[data-testid="governance-save"]').trigger('click');
    await flushPromises();
    expect(api.updateNotificationProducerScene).toHaveBeenCalledWith(scene.id, {
      policyCategoryKey: 'transactional', allowedChannelKeys: ['inbox', 'email'],
      emergencyOverrideAllowed: false, version: 7
    }, expect.any(AbortSignal));
    expect(showSuccess).toHaveBeenCalledOnce();
    expect(api.createNotificationProducerScene).not.toHaveBeenCalled();
  });

  it('重复渠道在发送管理命令前拒绝', async () => {
    const wrapper = page('scenes', true);
    await flushPromises();
    await wrapper.get('[data-testid="governance-edit"]').trigger('click');
    await wrapper.get('[data-testid="governance-channels"]').setValue('inbox, inbox');
    await wrapper.get('[data-testid="governance-save"]').trigger('click');
    expect(api.updateNotificationProducerScene).not.toHaveBeenCalled();
    expect(showWarning).toHaveBeenCalled();
  });

  it('配额编辑只发送额度与版本，台账明确不表示剩余额度', async () => {
    const wrapper = page('quotas', true);
    await flushPromises();
    expect(wrapper.text()).toContain('不是当前窗口剩余额度');
    expect(wrapper.text()).toContain('pending_reconciliation: 4');
    await wrapper.get('[data-testid="governance-edit"]').trigger('click');
    await wrapper.get('[data-testid="governance-save"]').trigger('click');
    await flushPromises();
    expect(api.updateNotificationQuotaPolicy).toHaveBeenCalledWith(quota.id, {
      windowSeconds: 60, maxCount: 100, version: 9
    }, expect.any(AbortSignal));
    expect(showSuccess).toHaveBeenCalledOnce();
  });

  it('版本冲突统一反馈并保留编辑窗口', async () => {
    const problem = { status: 409, title: '政策已变更' };
    vi.mocked(api.updateNotificationProducerScene).mockRejectedValueOnce(problem);
    const wrapper = page('scenes', true);
    await flushPromises();
    await wrapper.get('[data-testid="governance-edit"]').trigger('click');
    await wrapper.get('[data-testid="governance-save"]').trigger('click');
    await flushPromises();
    expect(showProblem).toHaveBeenCalledWith(problem, '治理配置保存未完成。');
    expect(wrapper.findComponent({ name: 'ElDialog' }).props('modelValue')).toBe(true);
    expect(wrapper.find('[data-testid="governance-save"]').exists()).toBe(false);
    await wrapper.get('[data-testid="governance-cancel"]').trigger('click');
    await flushPromises();
    expect(api.listNotificationProducerScenes).toHaveBeenCalledTimes(2);
    expect(api.updateNotificationProducerScene).toHaveBeenCalledOnce();
  });

  it('确认窗口期间撤销权限后不发送启停命令', async () => {
    let confirm!: () => void;
    vi.spyOn(ElMessageBox, 'confirm').mockImplementation(() => new Promise(resolve => {
      confirm = () => resolve('confirm' as MessageBoxData);
    }));
    const wrapper = page('scenes', true);
    await flushPromises();
    await wrapper.get('[data-testid="governance-toggle"]').trigger('click');
    useSessionStore().currentUser!.permissions = ['notifications.producer_scenes.read'];
    confirm();
    await flushPromises();
    expect(api.setNotificationProducerSceneEnabled).not.toHaveBeenCalled();
  });

  it('启停确认期间切换路由不把场景标识提交到配额入口', async () => {
    let confirm!: () => void;
    vi.spyOn(ElMessageBox, 'confirm').mockImplementation(() => new Promise(resolve => {
      confirm = () => resolve('confirm' as MessageBoxData);
    }));
    const wrapper = page('scenes', ['set_enabled']);
    await flushPromises();
    await wrapper.get('[data-testid="governance-toggle"]').trigger('click');
    useSessionStore().currentUser!.permissions = ['notifications.quotas.read', 'notifications.quotas.set_enabled'];
    await wrapper.setProps({ kind: 'quotas' });
    confirm();
    await flushPromises();
    expect(api.setNotificationProducerSceneEnabled).not.toHaveBeenCalled();
    expect(api.setNotificationQuotaPolicyEnabled).not.toHaveBeenCalled();
  });

  it('台账读取失败清除列表并保持可刷新错误状态', async () => {
    vi.mocked(api.getNotificationQuotaOutstanding).mockRejectedValueOnce(Error('offline'));
    const wrapper = page('quotas', true);
    await flushPromises();
    expect(wrapper.text()).toContain('无法加载治理配置');
    expect(wrapper.findComponent({ name: 'ElTable' }).props('data')).toEqual([]);
  });

  it('路由类型切换重新读取配额而不复用场景行', async () => {
    const wrapper = page('scenes', true);
    await flushPromises();
    useSessionStore().currentUser!.permissions = ['notifications.quotas.read'];
    await wrapper.setProps({ kind: 'quotas' });
    await flushPromises();
    expect(api.listNotificationQuotaPolicies).toHaveBeenCalledWith(1, 20, expect.any(AbortSignal));
    expect(wrapper.findComponent({ name: 'ElTable' }).props('data')).toEqual([quota]);
  });

  const field = (name: string) => '[data-testid="governance-' + name + '"]';
  const otherId = '019bc2b1-2a40-7cc3-8992-a80de51bf294';

  it('切换租户同步取消配额与台账读取，迟到结果不能覆盖新租户', async () => {
    let finish!: (rows: typeof quota[]) => void;
    vi.mocked(api.listNotificationQuotaPolicies).mockImplementationOnce(() => new Promise(resolve => {
      finish = items => resolve({ items, total: items.length, page: 1, pageSize: 20 });
    })).mockResolvedValueOnce({ items: [], total: 0, page: 1, pageSize: 20 });
    vi.mocked(api.getNotificationQuotaOutstanding).mockResolvedValueOnce([{ dimensionKey: 'tenant', stateKey: 'pending', count: 10 }])
      .mockResolvedValueOnce([]);
    const wrapper = page('quotas', true);
    const signal = vi.mocked(api.listNotificationQuotaPolicies).mock.calls[0]![2]!;
    expect(api.getNotificationQuotaOutstanding).toHaveBeenCalledWith(signal);
    const session = useSessionStore();
    session.switching = true;
    expect(signal.aborted).toBe(true);
    await flushPromises();
    expect(wrapper.find(field('create')).exists()).toBe(false);
    session.currentUser = { ...session.currentUser!, tenantId: otherId, scope: 'tenant:' + otherId.replaceAll('-', '') };
    session.switching = false;
    await flushPromises();
    finish([quota]);
    await flushPromises();
    expect(wrapper.text()).not.toContain('pending: 10');
    expect(wrapper.find(field('edit')).exists()).toBe(false);
    expect(wrapper.find(field('create')).exists()).toBe(true);
  });

  it('保存中切换会话，旧回执不能关闭新编辑框或提示成功', async () => {
    let finish!: (value: typeof scene) => void;
    vi.mocked(api.updateNotificationProducerScene).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    const wrapper = page('scenes', true);
    await flushPromises();
    await wrapper.get(field('edit')).trigger('click');
    const button = wrapper.get(field('save'));
    await Promise.all([button.trigger('click'), button.trigger('click')]);
    expect(api.updateNotificationProducerScene).toHaveBeenCalledOnce();
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, sessionId: otherId };
    expect(vi.mocked(api.updateNotificationProducerScene).mock.calls[0]![2]?.aborted).toBe(true);
    await flushPromises();
    await wrapper.get(field('create')).trigger('click');
    await wrapper.get(field('producer')).setValue('next');
    finish({ ...scene, version: 8 });
    await flushPromises();
    expect(showSuccess).not.toHaveBeenCalled();
    expect(wrapper.get<HTMLInputElement>(field('producer')).element.value).toBe('next');
    expect(api.listNotificationProducerScenes).toHaveBeenCalledTimes(2);
  });

  it('启停等待确认时阻止重复打开，切换账号再切回也不能复用旧确认', async () => {
    let confirm!: () => void;
    const box = vi.spyOn(ElMessageBox, 'confirm').mockImplementation(() => new Promise(resolve => {
      confirm = () => resolve('confirm' as MessageBoxData);
    }));
    const wrapper = page('quotas', true);
    await flushPromises();
    const toggle = wrapper.get(field('toggle'));
    await Promise.all([toggle.trigger('click'), toggle.trigger('click')]);
    expect(box).toHaveBeenCalledOnce();
    const session = useSessionStore();
    const original = session.currentUser!;
    session.currentUser = { ...original, id: otherId };
    session.currentUser = original;
    confirm();
    await flushPromises();
    expect(api.setNotificationQuotaPolicyEnabled).not.toHaveBeenCalled();
    expect(wrapper.get<HTMLButtonElement>(field('toggle')).element.disabled).toBe(false);
  });

  it('启停回执状态与目标不符时不报告成功，刷新后再操作', async () => {
    vi.spyOn(ElMessageBox, 'confirm').mockResolvedValue('confirm' as MessageBoxData);
    vi.mocked(api.setNotificationQuotaPolicyEnabled).mockResolvedValueOnce({ ...quota, version: 10 });
    const wrapper = page('quotas', true);
    await flushPromises();
    await wrapper.get(field('toggle')).trigger('click');
    await flushPromises();
    expect(api.setNotificationQuotaPolicyEnabled).toHaveBeenCalledWith(quota.id,
      { version: 9, isEnabled: false }, expect.any(AbortSignal));
    expect(showSuccess).not.toHaveBeenCalled();
    expect(showProblem).toHaveBeenCalledOnce();
    expect(api.listNotificationQuotaPolicies).toHaveBeenCalledTimes(2);
  });

  it.each([{ id: otherId }, { version: 9 }, { dimensionValue: 'other' }, { maxCount: 101 }])(
    '拒绝错配或未推进的配额修改回执 %#', async fields => {
      vi.mocked(api.updateNotificationQuotaPolicy).mockResolvedValueOnce({ ...quota, version: 10, ...fields });
      const wrapper = page('quotas', true);
      await flushPromises();
      await wrapper.get(field('edit')).trigger('click');
      await wrapper.get(field('save')).trigger('click');
      await flushPromises();
      expect(showSuccess).not.toHaveBeenCalled();
      expect(showProblem).toHaveBeenCalledOnce();
      expect(api.getNotificationQuotaOutstanding).toHaveBeenCalledTimes(2);
    });

  it('保留输入原文，拒绝小数、越界和空配额，合法边界仍可保存', async () => {
    vi.mocked(api.updateNotificationQuotaPolicy).mockResolvedValueOnce({ ...quota, version: 10, windowSeconds: 1, maxCount: 2147483647 });
    const wrapper = page('quotas', true);
    await flushPromises();
    await wrapper.get(field('edit')).trigger('click');
    for (const value of ['1.5', '0', '-1', '2147483648', '1e3', '']) {
      await wrapper.get(field('window')).setValue(value);
      await wrapper.get(field('save')).trigger('click');
      expect(wrapper.get<HTMLInputElement>(field('window')).element.value).toBe(value);
    }
    expect(api.updateNotificationQuotaPolicy).not.toHaveBeenCalled();
    expect(showWarning).toHaveBeenCalledTimes(6);
    await wrapper.get(field('window')).setValue('1');
    await wrapper.get(field('limit')).setValue('2147483647');
    await wrapper.get(field('save')).trigger('click');
    await flushPromises();
    expect(showSuccess).toHaveBeenCalledOnce();
  });

  it('场景标识按服务端长度和分隔符规则校验，不吞掉渠道空项', async () => {
    const wrapper = page('scenes', true);
    await flushPromises();
    await wrapper.get(field('create')).trigger('click');
    await wrapper.get(field('scene')).setValue('local');
    for (const key of [' ', 'a b', 'a/b', 'a\\b', 'a'.repeat(129)]) {
      await wrapper.get(field('producer')).setValue(key);
      await wrapper.get(field('save')).trigger('click');
    }
    await wrapper.get(field('producer')).setValue('a');
    await wrapper.get(field('channels')).setValue('inbox,,email');
    await wrapper.get(field('save')).trigger('click');
    expect(api.createNotificationProducerScene).not.toHaveBeenCalled();
    expect(showWarning).toHaveBeenCalledTimes(6);
  });

  it('拒绝错页并清空操作，手动刷新恢复', async () => {
    vi.mocked(api.listNotificationProducerScenes).mockResolvedValueOnce({ items: [scene], page: 2, pageSize: 20, total: 40 });
    const wrapper = page('scenes', true);
    await flushPromises();
    expect(wrapper.text()).toContain('无法加载治理配置');
    expect(wrapper.find(field('edit')).exists()).toBe(false);
    expect(wrapper.get<HTMLButtonElement>(field('create')).element.disabled).toBe(true);
    await wrapper.get(field('refresh')).trigger('click');
    await flushPromises();
    expect(wrapper.find(field('edit')).exists()).toBe(true);
  });
});
