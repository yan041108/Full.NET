import { computed, ref } from 'vue';
import type { WeChatMiniProgramBindingResponse } from '@fullnet/client-contracts';
import type { IdentitySessionController } from '../identity/identity-session-types';
import type { SubscriptionChoice, WeChatSubscriptionClient } from './wechat-subscription-client';
import type { WeChatSubscriptionPlatform } from './wechat-subscription-platform';

const readPermission = 'notifications.preferences.read';
const bindPermission = 'notifications.wechat_miniprogram_bindings.bind';
const reportPermission = 'notifications.wechat_miniprogram_bindings.record_subscription';

export interface WeChatSubscriptionConfig {
  profileKey: string;
  templateId: string;
}

export function readWeChatSubscriptionConfig(profileKey: unknown, templateId: unknown): WeChatSubscriptionConfig | undefined {
  if (typeof profileKey !== 'string' || !/^[a-zA-Z0-9._-]{1,128}$/.test(profileKey) ||
    typeof templateId !== 'string' || !/^[a-zA-Z0-9_-]{1,128}$/.test(templateId)) return undefined;
  return { profileKey, templateId };
}

type Notice = 'unavailable' | 'failed' | 'bound' | 'accepted' | 'rejected' | 'noChoice' | 'retry' | 'bindingChanged';
type Target = {
  appId: string;
  versionId: string;
  binding?: WeChatMiniProgramBindingResponse;
};

export function createWeChatSubscription(
  config: WeChatSubscriptionConfig,
  session: Pick<IdentitySessionController, 'can' | 'snapshot' | 'subscribe'>,
  client: WeChatSubscriptionClient,
  platform: WeChatSubscriptionPlatform
) {
  const visible = ref(false);
  const canReport = ref(false);
  const busy = ref(false);
  const notice = ref<Notice>();
  const target = ref<Target>();
  const pending = ref<{ statusKey: SubscriptionChoice; authorizationId?: string }>();
  const isBound = computed(() => !!target.value?.binding);
  const ready = computed(() => !!target.value);
  const needsRetry = computed(() => !!pending.value);
  let generation = 0;
  let disposed = false;
  let attachedViews = 0;

  const user = () => session.snapshot().currentUser;
  const mayRead = () => session.can('notifications.inbox.read') && session.can(readPermission) && session.can(bindPermission);
  function capture(report = false) {
    const stamp = generation;
    const who = user();
    return {
      userId: who?.id,
      current: () => !disposed && generation === stamp && !!who && user()?.id === who.id &&
        user()?.sessionId === who.sessionId && user()?.scope === who.scope && mayRead() &&
        (!report || session.can(reportPermission))
    };
  }

  function owns(binding: WeChatMiniProgramBindingResponse, current: Target, userId?: string): boolean {
    return binding.appId === current.appId && binding.providerProfileVersionId.toLowerCase() === current.versionId.toLowerCase() &&
      binding.userId.toLowerCase() === userId?.toLowerCase() && binding.verificationStatusKey === 'verified' &&
      binding.recipientEndpointId !== null;
  }

  function sameBinding(previous: WeChatMiniProgramBindingResponse | undefined, latest: WeChatMiniProgramBindingResponse): boolean {
    return previous?.id === latest.id && previous.recipientEndpointId === latest.recipientEndpointId &&
      previous.updatedAtUtc === latest.updatedAtUtc;
  }

  async function load() {
    if (disposed || busy.value || pending.value) return;
    visible.value = mayRead();
    canReport.value = session.can(reportPermission);
    if (!visible.value) return;
    const scope = capture();
    busy.value = true;
    target.value = undefined;
    notice.value = undefined;
    try {
      const appId = platform.appId();
      const versionId = await client.findProfileVersion(config.profileKey, scope.current);
      if (!scope.current()) return;
      if (!versionId || !appId) {
        notice.value = 'unavailable';
        return;
      }
      const selected: Target = { appId, versionId };
      const bindings = await client.listMine();
      if (!scope.current()) return;
      selected.binding = bindings.find(binding => owns(binding, selected, scope.userId));
      target.value = selected;
    } catch {
      if (scope.current()) notice.value = 'failed';
    } finally {
      if (scope.current()) busy.value = false;
    }
  }

  async function bind() {
    const selected = target.value;
    const scope = capture();
    if (!selected || selected.binding || busy.value || !scope.current()) return;
    busy.value = true;
    notice.value = undefined;
    try {
      const code = await platform.loginCode();
      if (!scope.current()) return;
      const bound = await client.exchange(selected.versionId, code);
      if (!scope.current()) return;
      if (!owns(bound, selected, scope.userId)) throw new Error('WeChat binding does not match this app and profile.');
      target.value = { ...selected, binding: bound };
      notice.value = 'bound';
    } catch {
      if (scope.current()) notice.value = 'failed';
    } finally {
      if (scope.current()) busy.value = false;
    }
  }

  async function submit(selected: Target, scope: ReturnType<typeof capture>, retrying: boolean) {
    const report = pending.value;
    if (!report || !scope.current()) return;
    // 重试前重读绑定，避免把旧微信账号的选择提交到已重新绑定的端点。
    if (retrying) {
      const versionId = await client.findProfileVersion(config.profileKey, scope.current);
      if (!scope.current()) return;
      if (!versionId) {
        pending.value = undefined;
        target.value = undefined;
        notice.value = 'unavailable';
        return;
      }
      const current: Target = { appId: selected.appId, versionId };
      const bindings = await client.listMine();
      if (!scope.current()) return;
      const latest = bindings.find(binding => owns(binding, current, scope.userId));
      if (!latest || versionId !== selected.versionId || !sameBinding(selected.binding, latest)) {
        pending.value = undefined;
        target.value = { ...current, binding: latest };
        notice.value = 'bindingChanged';
        return;
      }
    }
    const authorizationId = report.authorizationId ?? await platform.authorizationId();
    if (!scope.current()) return;
    pending.value = { ...report, authorizationId };
    const response = await client.report(selected.appId, { templateId: config.templateId, statusKey: report.statusKey, authorizationId });
    if (!scope.current()) return;
    if (!owns(response, selected, scope.userId) || !sameBinding(selected.binding, response)) {
      throw new Error('WeChat subscription report does not match this binding.');
    }
    const status = response.subscriptions.find(item => item.templateId === config.templateId)?.statusKey;
    if (status !== 'accepted' && status !== 'rejected') throw new Error('Missing subscription status.');
    pending.value = undefined;
    target.value = { ...selected, binding: response };
    notice.value = status;
  }

  async function authorize() {
    const selected = target.value;
    const scope = capture(true);
    if (!selected?.binding || busy.value || !scope.current()) return;
    busy.value = true;
    notice.value = undefined;
    try {
      const retrying = !!pending.value;
      if (!retrying) {
        const result = await platform.choose(config.templateId);
        if (!scope.current()) return;
        if (!result) {
          notice.value = 'noChoice';
          return;
        }
        pending.value = { statusKey: result };
      }
      await submit(selected, scope, retrying);
    } catch {
      if (scope.current()) notice.value = pending.value ? 'retry' : 'failed';
    } finally {
      if (scope.current()) busy.value = false;
    }
  }

  // 会话切换后不再使用旧绑定、弹窗结果或待重试的授权。
  const stop = session.subscribe(() => {
    generation++;
    visible.value = false;
    canReport.value = false;
    busy.value = false;
    pending.value = undefined;
    target.value = undefined;
    notice.value = undefined;
    if (attachedViews > 0) void load();
  });
  function attach() {
    attachedViews++;
    void load();
    let attached = true;
    return () => {
      if (!attached) return;
      attached = false;
      attachedViews--;
    };
  }

  function dispose() {
    disposed = true;
    generation++;
    stop();
  }

  return { visible, canReport, busy, ready, isBound, notice, needsRetry, load, bind, authorize, attach, dispose };
}
