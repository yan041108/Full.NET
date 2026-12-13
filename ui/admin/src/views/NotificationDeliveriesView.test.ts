import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import NotificationDeliveriesView from './NotificationDeliveriesView.vue';
import { useSessionStore } from '../auth/session';
import { ElMessageBox } from 'element-plus';
import { getNotificationIntent, revokeNotificationIntent } from '../api/notification-intents';
import {
  getNotificationDelivery,
  listNotificationDeliveries,
  retryNotificationDelivery,
  reconcileNotificationDelivery,
  deadLetterNotificationDelivery,
  getNotificationDeliverySummary,
  type NotificationDeliveryResponse
} from '../api/notification-platform';

vi.mock('../api/notification-intents', () => ({
  getNotificationIntent: vi.fn(), revokeNotificationIntent: vi.fn()
}));

vi.mock('../api/notification-platform', () => ({
  getNotificationDelivery: vi.fn(),
  listNotificationDeliveries: vi.fn(),
  retryNotificationDelivery: vi.fn(),
  getNotificationDeliverySummary: vi.fn().mockResolvedValue([]),
  deadLetterNotificationDelivery: vi.fn(),
  reconcileNotificationDelivery: vi.fn()
}));

const listMock = vi.mocked(listNotificationDeliveries);
const getMock = vi.mocked(getNotificationDelivery);
const intentMock = vi.mocked(getNotificationIntent);

function delivery(statusKey: string, idSuffix = '03', receipts: NotificationDeliveryResponse['receipts'] = []) {
  return {
    id: `0198f36e-f7a7-7c52-9cbb-774e674112${idSuffix}`,
    intentId: '0198f36e-f7a7-7c52-9cbb-774e67411204',
    recipientId: '0198f36e-f7a7-7c52-9cbb-774e67411205',
    channelKey: 'test',
    providerProfileVersionId: null,
    bindingVersionId: null,
    statusKey,
    revision: 2,
    nextAttemptAtUtc: null,
    createdAtUtc: '2026-08-31T00:00:00Z',
    updatedAtUtc: null,
    attempts: statusKey === 'failed'
      ? [{
        id: '0198f36e-f7a7-7c52-9cbb-774e67411207',
        attemptNumber: 1,
        statusKey: 'failed',
        resultCategoryKey: 'permanent',
        providerMessageId: null,
        errorCode: 'permanent',
        startedAtUtc: '2026-08-31T00:00:00Z',
        finishedAtUtc: '2026-08-31T00:00:01Z'
      }]
      : [],
    receipts
  };
}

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
  return mount(NotificationDeliveriesView, { global: { plugins: [pinia], directives: { loading: {} } } });
}

const loadRow = '[data-testid="notification-deliveries-load"]';
const lookup = '[data-testid="notification-intent-id"]';
const readTarget = '[data-testid="notification-intent-load"]';
const revokeLookup = '[data-testid="notification-intent-revoke"]';
const revokeDetail = '[data-testid="notification-delivery-revoke"]';
const retry = '[data-testid="notification-deliveries-retry"]';
const revoker = ['notifications.deliveries.read', 'notifications.intents.read', 'notifications.intents.revoke'];

function intent(id: string, revision = 1) {
  return {
    id, revision, producerKey: 'test', sceneKey: 'test', idempotencyKey: 'test-1',
    templateVersionId: delivery('failed').id, bindingVersionId: null, policyCategoryKey: 'transactional',
    dispatchModeKey: 'single', statusKey: 'accepted', routeSnapshotJson: '{}',
    parameterSnapshotJson: '{}', recipients: [], attachments: [], createdAtUtc: '2026-09-07T00:00:00Z'
  };
}

describe('Vue 投递运维页', () => {
  afterEach(() => vi.restoreAllMocks());
  beforeEach(() => {
    listMock.mockReset().mockResolvedValue({
      items: [delivery('unknown', '03'), delivery('delivered', '08')],
      page: 1,
      pageSize: 20,
      total: 2
    });
    getMock.mockReset().mockResolvedValue(delivery('failed'));
    intentMock.mockReset().mockResolvedValue(intent(delivery('failed').intentId));
    vi.mocked(revokeNotificationIntent).mockReset().mockResolvedValue({ crossedSendBoundary: 0, stoppedDeliveries: 1, revokedInboxMessages: 1 });
    vi.mocked(getNotificationDeliverySummary).mockReset().mockResolvedValue([]);
    vi.mocked(deadLetterNotificationDelivery).mockReset();
    vi.mocked(reconcileNotificationDelivery).mockReset();
    vi.mocked(retryNotificationDelivery).mockReset();
  });

  it('Unknown 不使用成功色，且只读时不显示重试', async () => {
    const wrapper = mountWithPermissions(['notifications.deliveries.read']);
    await flushPromises();

    const unknown = wrapper.get('[data-testid="notification-deliveries-status-unknown"]');
    expect(unknown.classes()).toContain('delivery-status--unknown');
    expect(unknown.classes().join(' ')).not.toContain('success');
    expect(wrapper.find('[data-testid="notification-deliveries-retry"]').exists()).toBe(false);
  });

  it('failed 且拥有 retry 时显示理由输入', async () => {
    const wrapper = mountWithPermissions([
      'notifications.deliveries.read',
      'notifications.deliveries.retry'
    ]);
    await flushPromises();
    await wrapper.get('[data-testid="notification-deliveries-load"]').trigger('click');
    await flushPromises();

    expect(wrapper.find('[data-testid="notification-deliveries-retry-reason"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="notification-deliveries-retry"]').exists()).toBe(true);
  });

  it('在原投递详情说明企业暂停和复核时间，保持待发送及原权限', async () => {
    getMock.mockResolvedValueOnce({
      ...delivery('accepted'),
      suppressionReasonCode: 'notifications.tenant_inactive',
      nextAttemptAtUtc: '2026-11-09T04:30:00Z'
    });
    const wrapper = mountWithPermissions(['notifications.deliveries.read']);
    await flushPromises();
    await wrapper.get('[data-testid="notification-deliveries-load"]').trigger('click');
    await flushPromises();
    const notice = wrapper.get('[data-testid="notification-deliveries-tenant-hold"]');
    expect(notice.text()).toContain('本次未调用外发渠道');
    expect(notice.text()).toContain('再次检查企业状态');
    expect(notice.get('code').text()).toBe('notifications.tenant_inactive');
    expect(wrapper.find('[data-testid="notification-deliveries-detail-status-accepted"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="notification-deliveries-retry"]').exists()).toBe(false);
  });

  it('Unknown 对账独立授权，证据引用及当前 Revision 传到 API', async () => {
    getMock.mockResolvedValueOnce(delivery('unknown'));
    const updated = { ...delivery('sent'), revision: 3 };
    vi.mocked(reconcileNotificationDelivery).mockResolvedValueOnce(updated);
    // 第三方重载在 spy 类型中交叉为字符串与对象；替身保持真实 prompt 的输入结果形状。
    vi.spyOn(ElMessageBox, 'prompt').mockResolvedValueOnce({ value: 'provider-case-1', action: 'confirm' } as never);
    const wrapper = mountWithPermissions(['notifications.deliveries.read', 'notifications.deliveries.reconcile', 'notifications.deliveries.retry']);
    await flushPromises();
    await wrapper.get('[data-testid="notification-deliveries-load"]').trigger('click');
    await flushPromises();
    expect(wrapper.find('[data-testid="notification-deliveries-retry"]').exists()).toBe(false);
    listMock.mockResolvedValueOnce({ items: [updated], total: 1, page: 1, pageSize: 20 });
    await wrapper.get('[data-testid="notification-reconcile-accepted"]').trigger('click');
    await flushPromises();
    expect(reconcileNotificationDelivery).toHaveBeenCalledWith(delivery('unknown').id, 2, 'confirmed_accepted', 'provider-case-1', expect.any(AbortSignal));
    expect(wrapper.find('[data-testid="notification-deliveries-detail-status-sent"]').exists()).toBe(true);
    wrapper.unmount();
    vi.restoreAllMocks();
  });

  it('email 渠道 sent 状态提示不等同于已送达', async () => {
    const sent = delivery('sent', '06');
    sent.channelKey = 'email';
    listMock.mockResolvedValueOnce({
      items: [sent],
      page: 1,
      pageSize: 20,
      total: 1
    });
    getMock.mockResolvedValueOnce(sent);
    const wrapper = mountWithPermissions(['notifications.deliveries.read']);
    await flushPromises();
    await wrapper.get('[data-testid="notification-deliveries-load"]').trigger('click');
    await flushPromises();

    expect(wrapper.get('[data-testid="notification-deliveries-email-sent-notice"]').text())
      .toContain('不等同于已送达');
  });

  it('sms 渠道 sent 状态提示以回执为准', async () => {
    const sent = delivery('sent', '07');
    sent.channelKey = 'sms';
    listMock.mockResolvedValueOnce({
      items: [sent],
      page: 1,
      pageSize: 20,
      total: 1
    });
    getMock.mockResolvedValueOnce(sent);
    const wrapper = mountWithPermissions(['notifications.deliveries.read']);
    await flushPromises();
    await wrapper.get('[data-testid="notification-deliveries-load"]').trigger('click');
    await flushPromises();

    expect(wrapper.get('[data-testid="notification-deliveries-sms-sent-notice"]').text())
      .toContain('验签回执');
  });

  it('详情展示回执时间线与退信原因', async () => {
    getMock.mockResolvedValueOnce(delivery('failed', '03', [{
      id: '0198f36e-f7a7-7c52-9cbb-774e67411209',
      providerTypeKey: 'test.notification',
      providerMessageId: 'msg-1',
      externalStatusKey: 'bounced',
      mappedStatusKey: 'failed',
      processStatusKey: 'processed',
      receivedAtUtc: '2026-08-31T00:05:00Z',
      processedAtUtc: '2026-08-31T00:05:00Z'
    }]));
    const wrapper = mountWithPermissions([
      'notifications.deliveries.read',
      'notifications.deliveries.retry'
    ]);
    await flushPromises();
    await wrapper.get('[data-testid="notification-deliveries-load"]').trigger('click');
    await flushPromises();

    expect(wrapper.find('[data-testid="notification-deliveries-receipt"]').exists()).toBe(true);
    expect(wrapper.get('[data-testid="notification-deliveries-bounce-reason"]').text())
      .toContain('退信');
  });

  it('绑定两套独立的编号和版本，编辑查询框后不能用旧编号撤回', async () => {
    const row = delivery('failed');
    const other = delivery('accepted', '27').id;
    intentMock.mockResolvedValueOnce(intent(row.intentId, 2)).mockResolvedValueOnce(intent(other, 8));
    const wrapper = mountWithPermissions(revoker);
    await flushPromises();
    await wrapper.get(loadRow).trigger('click');
    await flushPromises();
    await wrapper.get(lookup).setValue(other);
    await wrapper.get(readTarget).trigger('click');
    await flushPromises();
    expect(wrapper.get('[data-testid="notification-intent-target"]').text()).toContain(other);
    expect(wrapper.get('[data-testid="notification-delivery-target"]').text()).toContain(row.intentId);
    await wrapper.get(lookup).setValue(row.intentId);
    expect(wrapper.get(revokeLookup).attributes('disabled')).toBeDefined();
    await wrapper.get(revokeLookup).trigger('click');
    expect(revokeNotificationIntent).not.toHaveBeenCalled();
    vi.spyOn(ElMessageBox, 'prompt').mockResolvedValueOnce({ value: '确认撤回', action: 'confirm' } as never);
    await wrapper.get(revokeDetail).trigger('click');
    await flushPromises();
    expect(revokeNotificationIntent).toHaveBeenCalledExactlyOnceWith(row.intentId, 2, '确认撤回', expect.any(AbortSignal));
    expect(wrapper.find(revokeDetail).exists()).toBe(false);
    wrapper.unmount();
  });

  it('只有投递读取权限时不加载意图或提供写入口', async () => {
    const wrapper = mountWithPermissions(['notifications.deliveries.read']);
    await flushPromises();
    await wrapper.get(loadRow).trigger('click');
    await flushPromises();
    expect(intentMock).not.toHaveBeenCalled();
    for (const selector of [lookup, revokeLookup, revokeDetail, retry]) expect(wrapper.find(selector).exists()).toBe(false);
    wrapper.unmount();
  });

  it('缺少投递读取权限时不发起任何查询', async () => {
    const wrapper = mountWithPermissions(['notifications.intents.read', 'notifications.intents.revoke']);
    await flushPromises();
    expect(wrapper.find('section').exists()).toBe(false);
    expect(listMock).not.toHaveBeenCalled();
    expect(getNotificationDeliverySummary).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('拒绝无效编号，查询结果与输入不符、没有版本或已撤回时不能再撤回', async () => {
    const wrapper = mountWithPermissions(revoker);
    await flushPromises();
    for (const value of ['-'.repeat(36), '00000000-0000-0000-0000-000000000000']) {
      await wrapper.get(lookup).setValue(value);
      await wrapper.get(readTarget).trigger('click');
      expect(wrapper.get('[role="alert"]').text()).toContain('UUID');
    }
    expect(intentMock).not.toHaveBeenCalled();
    const id = delivery('unknown').intentId;
    await wrapper.get(lookup).setValue(id);
    for (const result of [intent(delivery('unknown').id), intent(id, 0), { ...intent(id), revision: undefined },
      { ...intent(id), statusKey: 'revoked' }]) {
      intentMock.mockResolvedValueOnce(result);
      await wrapper.get(readTarget).trigger('click');
      await flushPromises();
      expect(wrapper.get(revokeLookup).attributes('disabled')).toBeDefined();
    }
    expect(wrapper.get('[data-testid="notification-intent-target"]').text()).toContain('已撤回');
    wrapper.unmount();
  });

  it('修改编号后作废仍在读取的意图', async () => {
    let finish!: (value: ReturnType<typeof intent>) => void;
    intentMock.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    const wrapper = mountWithPermissions(revoker);
    await flushPromises();
    const row = delivery('failed');
    await wrapper.get(lookup).setValue(row.intentId);
    await wrapper.get(readTarget).trigger('click');
    await wrapper.get(lookup).setValue(row.id);
    expect(intentMock.mock.calls[0][1]?.aborted).toBe(true);
    finish(intent(row.intentId));
    await flushPromises();
    expect(wrapper.get(revokeLookup).attributes('disabled')).toBeDefined();
    expect(wrapper.find('[data-testid="notification-intent-target"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it('先点的行在最后返回时不能覆盖后选详情', async () => {
    let finish!: (value: NotificationDeliveryResponse) => void;
    getMock.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }))
      .mockResolvedValueOnce(delivery('delivered', '08'));
    const wrapper = mountWithPermissions(['notifications.deliveries.read', 'notifications.deliveries.retry']);
    await flushPromises();
    const rows = wrapper.findAll(loadRow);
    await rows[0].trigger('click');
    await rows[1].trigger('click');
    finish(delivery('failed'));
    await flushPromises();
    expect(getMock.mock.calls[0][1]?.aborted).toBe(true);
    expect(wrapper.find('[data-testid="notification-deliveries-detail-status-delivered"]').exists()).toBe(true);
    expect(wrapper.find(retry).exists()).toBe(false);
    wrapper.unmount();
  });

  it('禁止把另一条投递的通知关联到当前详情', async () => {
    getMock.mockResolvedValueOnce({ ...delivery('failed'), intentId: delivery('failed', '28').id });
    const wrapper = mountWithPermissions(revoker);
    await flushPromises();
    await wrapper.get(loadRow).trigger('click');
    await flushPromises();
    expect(intentMock).not.toHaveBeenCalled();
    expect(wrapper.find(revokeDetail).exists()).toBe(false);
    expect(wrapper.get('[role="alert"]').text()).toContain('投递操作未完成');
    wrapper.unmount();
  });

  it('撤回确认期间双击只打开一次，切换账号后不能提交原操作', async () => {
    let accept!: () => void;
    const prompt = vi.spyOn(ElMessageBox, 'prompt').mockImplementationOnce(() =>
      new Promise(resolve => { accept = () => resolve({ value: '撤回', action: 'confirm' } as never); }));
    const wrapper = mountWithPermissions(revoker);
    await flushPromises();
    await wrapper.get(lookup).setValue(delivery('failed').intentId);
    await wrapper.get(readTarget).trigger('click');
    await flushPromises();
    await Promise.all([wrapper.get(revokeLookup).trigger('click'), wrapper.get(revokeLookup).trigger('click')]);
    expect(prompt).toHaveBeenCalledOnce();
    expect(prompt.mock.calls[0][0]).toContain(delivery('failed').intentId);
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, sessionId: 'next' };
    accept();
    await flushPromises();
    expect(revokeNotificationIntent).not.toHaveBeenCalled();
    expect(wrapper.get(revokeLookup).attributes('disabled')).toBeDefined();
    wrapper.unmount();
  });

  it('重试拒绝链接、控制字符和空白，双击只按当前版本提交一次', async () => {
    const wrapper = mountWithPermissions(['notifications.deliveries.read', 'notifications.deliveries.retry']);
    await flushPromises();
    await wrapper.get(loadRow).trigger('click');
    await flushPromises();
    const reason = wrapper.get('[data-testid="notification-deliveries-retry-reason"]');
    for (const value of [' ', 'https://example.invalid', '第一行\n第二行']) {
      await reason.setValue(value);
      await wrapper.get(retry).trigger('click');
      await flushPromises();
    }
    expect(retryNotificationDelivery).not.toHaveBeenCalled();
    const updated = { ...delivery('accepted'), revision: 3 };
    vi.mocked(retryNotificationDelivery).mockResolvedValueOnce(updated);
    listMock.mockResolvedValueOnce({ items: [updated], page: 1, pageSize: 20, total: 1 });
    await reason.setValue(' 业务核对 ');
    await Promise.all([wrapper.get(retry).trigger('click'), wrapper.get(retry).trigger('click')]);
    await flushPromises();
    expect(retryNotificationDelivery).toHaveBeenCalledExactlyOnceWith(updated.id, { revision: 2, reason: '业务核对' }, expect.any(AbortSignal));
    expect(getNotificationDeliverySummary).toHaveBeenCalledTimes(2);
    expect(wrapper.find(retry).exists()).toBe(false);
    wrapper.unmount();
  });

  it('转死信回执编号不符时关闭旧详情，不把错误对象当成操作结果', async () => {
    const wrapper = mountWithPermissions(['notifications.deliveries.read', 'notifications.deliveries.dead_letter']);
    vi.spyOn(ElMessageBox, 'prompt').mockResolvedValueOnce({ value: '停止重试', action: 'confirm' } as never);
    vi.mocked(deadLetterNotificationDelivery).mockResolvedValueOnce({ ...delivery('dead_lettered', '45'), revision: 3 });
    await flushPromises();
    await wrapper.get(loadRow).trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="notification-delivery-dead-letter"]').trigger('click');
    await flushPromises();
    expect(deadLetterNotificationDelivery).toHaveBeenCalledExactlyOnceWith(delivery('failed').id, 2, '停止重试', expect.any(AbortSignal));
    expect(wrapper.find('[data-testid="notification-deliveries-detail-status-dead_lettered"]').exists()).toBe(false);
    expect(wrapper.get('[role="alert"]').text()).toContain('投递操作未完成');
    wrapper.unmount();
  });
});
