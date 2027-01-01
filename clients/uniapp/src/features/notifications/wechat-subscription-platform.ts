import { isRecord } from '@fullnet/client-contracts';
import type { SubscriptionChoice } from './wechat-subscription-client';

export interface WeChatSubscriptionPlatform {
  appId(): string;
  loginCode(): Promise<string>;
  choose(templateId: string): Promise<SubscriptionChoice | undefined>;
  authorizationId(): Promise<string>;
}

// 微信原生对象只由 MP-WEIXIN 编译块内的入口传入，其他目标不加载此功能。
type NativeWeChat = Pick<Uni, 'getAccountInfoSync' | 'getRandomValues' | 'login' | 'requestSubscribeMessage'>;

export function createWeChatSubscriptionPlatform(native: NativeWeChat): WeChatSubscriptionPlatform {
  return {
    appId: () => native.getAccountInfoSync().miniProgram.appId,
    loginCode: () => new Promise((resolve, reject) => {
      native.login({
        success: result => result.code ? resolve(result.code) : reject(new Error('Missing WeChat login code.')),
        fail: () => reject(new Error('WeChat login failed.'))
      });
    }),
    choose: templateId => new Promise((resolve, reject) => {
      // Promise 的执行器同步调用原生接口，保留按钮点击所需的用户手势。
      if (typeof native.getRandomValues !== 'function' || typeof native.requestSubscribeMessage !== 'function') {
        reject(new Error('WeChat subscription capabilities unavailable.'));
        return;
      }
      native.requestSubscribeMessage({
        tmplIds: [templateId],
        success: result => {
          const value: unknown = result;
          const choice = isRecord(value) && Object.prototype.hasOwnProperty.call(value, templateId) ? value[templateId] : undefined;
          resolve(choice === 'accept' ? 'accepted' : choice === 'reject' ? 'rejected' : undefined);
        },
        fail: () => reject(new Error('WeChat subscription prompt failed.'))
      });
    }),
    authorizationId: () => new Promise((resolve, reject) => {
      native.getRandomValues({
        length: 16,
        success: result => {
          const bytes = new Uint8Array(result.randomValues);
          if (bytes.length !== 16) {
            reject(new Error('Invalid WeChat random value.'));
            return;
          }
          bytes[6] = (bytes[6]! & 0x0f) | 0x40;
          bytes[8] = (bytes[8]! & 0x3f) | 0x80;
          const hex = Array.from(bytes, byte => byte.toString(16).padStart(2, '0')).join('');
          resolve([hex.slice(0, 8), hex.slice(8, 12), hex.slice(12, 16), hex.slice(16, 20), hex.slice(20)].join('-'));
        },
        fail: () => reject(new Error('WeChat random values unavailable.'))
      });
    })
  };
}
