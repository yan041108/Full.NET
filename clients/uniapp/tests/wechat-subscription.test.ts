import { describe, expect, it, vi } from 'vitest';
import { createWeChatSubscription, readWeChatSubscriptionConfig } from '../src/features/notifications/wechat-subscription';
import { createWeChatSubscriptionClient, type WeChatSubscriptionClient } from '../src/features/notifications/wechat-subscription-client';
import { createWeChatSubscriptionPlatform } from '../src/features/notifications/wechat-subscription-platform';
import type { IdentitySessionSnapshot } from '../src/features/identity/identity-session-types';
import type { HttpClient, HttpRequestOptions } from '../src/api/http';

const userId = '018f0000-0000-7000-8000-000000000010';
const versionId = '018f0000-0000-7000-8000-000000000011';
const authorizationId = '018f0000-0000-4000-8000-000000000012';
const config = { profileKey: 'workflow-mini', templateId: 'template-1' };
const permissions = ['notifications.inbox.read', 'notifications.preferences.read',
  'notifications.wechat_miniprogram_bindings.bind', 'notifications.wechat_miniprogram_bindings.record_subscription'];
const binding = {
  id: '018f0000-0000-7000-8000-000000000013', userId, appId: 'wx-app',
  providerProfileVersionId: versionId, verificationStatusKey: 'verified', recipientEndpointId: userId,
  openIdMask: 'masked', createdAtUtc: '2026-12-28T00:00:00Z', updatedAtUtc: null, subscriptions: []
};
const confirmed = (statusKey = 'accepted') => ({ ...binding, subscriptions: [
  { templateId: config.templateId, statusKey, authorizedAtUtc: binding.createdAtUtc }
] });

function fixture() {
  const currentUser = { id: userId, username: 'reader', displayName: 'reader', scope: 'host', sessionId: userId,
    actorScope: 'host', tenantId: null, permissions, isSuperAdministrator: false, passwordChangeRequired: false,
    preferredLocale: 'zh-CN' as const, profileVersion: 1 };
  let state: IdentitySessionSnapshot = { state: 'authenticated', currentUser };
  let listener: ((value: IdentitySessionSnapshot) => void) | undefined;
  const session = {
    can: (permission: string) => state.currentUser?.permissions.includes(permission) ?? false,
    snapshot: () => state,
    subscribe: (value: (snapshot: IdentitySessionSnapshot) => void) => {
      listener = value;
      return () => { listener = undefined; };
    }
  };
  const update = (snapshot: IdentitySessionSnapshot) => { state = snapshot; listener?.(state); };
  const client = {
    findProfileVersion: vi.fn<WeChatSubscriptionClient['findProfileVersion']>().mockResolvedValue(versionId),
    listMine: vi.fn<WeChatSubscriptionClient['listMine']>().mockResolvedValue([binding]),
    exchange: vi.fn<WeChatSubscriptionClient['exchange']>().mockResolvedValue(binding),
    report: vi.fn<WeChatSubscriptionClient['report']>().mockResolvedValue(confirmed())
  };
  const platform = {
    appId: () => 'wx-app',
    loginCode: vi.fn(async () => 'native-code'),
    choose: vi.fn<(template: string) => Promise<'accepted' | 'rejected' | undefined>>(async () => 'accepted'),
    authorizationId: vi.fn(async () => authorizationId)
  };
  return { flow: createWeChatSubscription(config, session, client, platform), client, platform, update, currentUser };
}

describe('微信订阅提醒', () => {
  it('先按当前 App 和已发布版本绑定，再由同一次点击同步调用弹窗', async () => {
    const { flow, client, platform } = fixture();
    client.listMine.mockResolvedValue([{ ...binding, providerProfileVersionId: userId }]);
    await flow.load();
    expect(flow.isBound.value).toBe(false);
    await flow.authorize();
    expect(platform.choose).not.toHaveBeenCalled();
    await flow.bind();
    expect(client.exchange).toHaveBeenCalledWith(versionId, 'native-code');
    const click = flow.authorize();
    expect(platform.choose).toHaveBeenCalledWith(config.templateId);
    await click;
    expect(flow.notice.value).toBe('accepted');
    flow.dispose();
  });

  it('网络失败后复用同一次结果与授权号，重试不再打开弹窗', async () => {
    const { flow, client, platform } = fixture();
    client.report.mockRejectedValueOnce(new Error('network'));
    await flow.load();
    await flow.authorize();
    expect(flow.notice.value).toBe('retry');
    await flow.authorize();
    expect(client.report.mock.calls).toEqual(Array.from({ length: 2 }, () => [
      'wx-app', { templateId: config.templateId, statusKey: 'accepted', authorizationId }
    ]));
    expect(platform.choose).toHaveBeenCalledOnce();
    expect(platform.authorizationId).toHaveBeenCalledOnce();
    expect(flow.needsRetry.value).toBe(false);
    flow.dispose();
  });

  it('离开页面时继续确认本次上报，重进后以原编号重试', async () => {
    const { flow, client, platform } = fixture();
    let rejectReport!: (error: Error) => void;
    client.report.mockReturnValueOnce(new Promise((_resolve, reject) => { rejectReport = reject; }));
    const leave = flow.attach();
    await vi.waitFor(() => expect(flow.isBound.value).toBe(true));
    const tap = flow.authorize();
    await vi.waitFor(() => expect(client.report).toHaveBeenCalledOnce());
    leave();
    const leaveAgain = flow.attach();
    expect(flow.busy.value).toBe(true);
    await flow.authorize();
    expect(client.report).toHaveBeenCalledOnce();
    rejectReport(new Error('network'));
    await tap;
    expect(flow.notice.value).toBe('retry');
    await flow.authorize();
    expect(platform.choose).toHaveBeenCalledOnce();
    expect(client.report.mock.calls[1]).toEqual(client.report.mock.calls[0]);
    expect(flow.notice.value).toBe('accepted');
    leaveAgain();
    flow.dispose();
  });

  it.each(['rebind', 'profile-version'])('离开期间绑定或渠道版本变化后，不再上报旧的授权选择 (%s)', async change => {
    const { flow, client, platform } = fixture();
    client.report.mockRejectedValueOnce(new Error('network'));
    const leave = flow.attach();
    await vi.waitFor(() => expect(flow.isBound.value).toBe(true));
    await flow.authorize();
    leave();
    if (change === 'rebind') {
      client.listMine.mockResolvedValue([{ ...binding, updatedAtUtc: '2026-12-29T00:00:00Z' }]);
    } else {
      client.findProfileVersion.mockResolvedValue(userId);
    }
    flow.attach();
    await flow.authorize();
    expect(client.report).toHaveBeenCalledOnce();
    expect(platform.choose).toHaveBeenCalledOnce();
    expect(flow.notice.value).toBe('bindingChanged');
    expect(flow.needsRetry.value).toBe(false);
    if (change === 'profile-version') {
      expect(flow.isBound.value).toBe(false);
      client.exchange.mockResolvedValue({ ...binding, providerProfileVersionId: userId });
      await flow.bind();
      expect(client.exchange).toHaveBeenCalledWith(userId, 'native-code');
    }
    flow.dispose();
  });

  it('离开页面再退出登录会清空旧授权，并且不预读下一个账号的目录', async () => {
    const { flow, client, update, currentUser } = fixture();
    const leave = flow.attach();
    await vi.waitFor(() => expect(flow.isBound.value).toBe(true));
    client.report.mockRejectedValueOnce(new Error('network'));
    await flow.authorize();
    leave();
    update({ state: 'anonymous' });
    update({ state: 'authenticated', currentUser: { ...currentUser, sessionId: versionId } });
    expect(client.findProfileVersion).toHaveBeenCalledOnce();
    expect(flow.needsRetry.value).toBe(false);
    expect(flow.isBound.value).toBe(false);
    flow.dispose();
  });

  it('仅登记明确拒绝，未知或取消结果不调用上报 API', async () => {
    const { flow, client, platform } = fixture();
    platform.choose.mockResolvedValueOnce(undefined).mockResolvedValueOnce('rejected');
    client.report.mockResolvedValue(confirmed('rejected'));
    await flow.load();
    await flow.authorize();
    expect(flow.notice.value).toBe('noChoice');
    expect(client.report).not.toHaveBeenCalled();
    await flow.authorize();
    expect(client.report.mock.calls[0]?.[1].statusKey).toBe('rejected');
    expect(flow.notice.value).toBe('rejected');
    flow.dispose();
  });

  it('退出会话期间到达的原生回调不会上报，撤权后不会加载目录', async () => {
    const { flow, client, platform, update, currentUser } = fixture();
    let finish!: (value: 'accepted') => void;
    platform.choose.mockReturnValueOnce(new Promise(resolve => { finish = resolve; }));
    await flow.load();
    const click = flow.authorize();
    update({ state: 'anonymous' });
    finish('accepted');
    await click;
    expect(client.report).not.toHaveBeenCalled();
    update({ state: 'authenticated', currentUser: { ...currentUser, permissions: [] } });
    expect(flow.visible.value).toBe(false);
    expect(client.findProfileVersion).toHaveBeenCalledOnce();
    flow.dispose();
  });

  it('缺少授权上报权限时跳过原生弹窗', async () => {
    const { flow, platform, update, currentUser } = fixture();
    update({ state: 'authenticated', currentUser: { ...currentUser, permissions: permissions.slice(0, 3) } });
    await flow.load();
    await vi.waitFor(() => expect(flow.isBound.value).toBe(true));
    await flow.authorize();
    expect(flow.canReport.value).toBe(false);
    expect(platform.choose).not.toHaveBeenCalled();
    flow.dispose();
  });

  it('从微信模板键读取选择并生成一次性交互 GUID', async () => {
    const request = vi.fn<Pick<Uni, 'requestSubscribeMessage'>['requestSubscribeMessage']>();
    request.mockImplementation(options => {
      options.success?.({ errMsg: 'requestSubscribeMessage:ok', [config.templateId]: 'ban' });
    });
    const platform = createWeChatSubscriptionPlatform({
      getAccountInfoSync: vi.fn(),
      login: vi.fn(),
      requestSubscribeMessage: request,
      getRandomValues: ({ success }) => success?.({ errMsg: 'getRandomValues:ok', randomValues: new Uint8Array(16).buffer })
    });
    const action = platform.choose(config.templateId);
    expect(request).toHaveBeenCalledWith(expect.objectContaining({ tmplIds: [config.templateId] }));
    await expect(action).resolves.toBeUndefined();
    await expect(platform.authorizationId()).resolves.toBe('00000000-0000-4000-8000-000000000000');
  });

  it('读取已发布的本人登记目录并只采用匹配提供程序的版本', async () => {
    const calls: HttpRequestOptions[] = [];
    const profile = { id: userId, profileKey: config.profileKey, providerTypeKey: 'im.wechat_miniprogram', latestPublishedVersionId: versionId };
    const responses = [
      { items: Array.from({ length: 100 }, () => ({ ...profile, providerTypeKey: 'im.wecom' })), page: 1, pageSize: 100, total: 101 },
      { items: [profile], page: 2, pageSize: 100, total: 101 }
    ];
    const http: HttpClient = { async request<T>(options: HttpRequestOptions) {
      calls.push(options);
      return responses.shift() as T;
    } };
    const client = createWeChatSubscriptionClient(http);
    await expect(client.findProfileVersion(config.profileKey, () => true)).resolves.toBe(versionId);
    expect(calls.map(call => call.path)).toEqual([
      '/api/v1/notifications/my/registration-profiles?page=1&pageSize=100',
      '/api/v1/notifications/my/registration-profiles?page=2&pageSize=100'
    ]);
    expect(readWeChatSubscriptionConfig(undefined, config.templateId)).toBeUndefined();
  });
});
