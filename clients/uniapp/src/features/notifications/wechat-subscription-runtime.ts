import { httpClient, identitySession } from '../identity/application-session';
import { createWeChatSubscriptionClient } from './wechat-subscription-client';
import { createWeChatSubscription, type WeChatSubscriptionConfig } from './wechat-subscription';
import { createWeChatSubscriptionPlatform } from './wechat-subscription-platform';

declare const wx: Pick<Uni, 'getAccountInfoSync' | 'getRandomValues' | 'login' | 'requestSubscribeMessage'>;

let subscription: ReturnType<typeof createWeChatSubscription> | undefined;

/** 仅微信编译目标加载，保留当前会话的上报状态，离开收件箱时不写入设备缓存。 */
export function getWeChatSubscription(config: WeChatSubscriptionConfig) {
  return subscription ??= createWeChatSubscription(config, identitySession,
    createWeChatSubscriptionClient(httpClient), createWeChatSubscriptionPlatform(wx));
}
