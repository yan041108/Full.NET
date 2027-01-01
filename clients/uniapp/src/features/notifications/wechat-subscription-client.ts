import {
  isGuid,
  isWeChatMiniProgramBindingResponse,
  readPagedResultOfNotificationRegistrationProfileResponse,
  type WeChatMiniProgramBindingResponse
} from '@fullnet/client-contracts';
import type { HttpClient } from '../../api/http';

const base = '/api/v1/notifications/wechat-miniprogram/bindings';
const channel = 'im.wechat_miniprogram';

export type SubscriptionChoice = 'accepted' | 'rejected';
export interface SubscriptionReport {
  readonly templateId: string;
  readonly statusKey: SubscriptionChoice;
  readonly authorizationId: string;
}

function readBinding(value: unknown): WeChatMiniProgramBindingResponse {
  if (!isWeChatMiniProgramBindingResponse(value)) throw new TypeError('Invalid WeChat binding response.');
  return value;
}

export function createWeChatSubscriptionClient(http: HttpClient) {
  return {
    async findProfileVersion(profileKey: string, current: () => boolean): Promise<string | undefined> {
      const size = 100;
      let total: number | undefined;
      for (let page = 1; current(); page++) {
        const result = readPagedResultOfNotificationRegistrationProfileResponse(await http.request<unknown>({
          path: `/api/v1/notifications/my/registration-profiles?page=${page}&pageSize=${size}`
        }));
        total ??= result.total;
        if (total < 0 || result.page !== page || result.pageSize !== size || result.total !== total ||
          result.items.length !== Math.min(size, total - (page - 1) * size)) {
          throw new TypeError('Invalid registration profile page.');
        }
        const match = result.items.find(row => row.profileKey === profileKey && row.providerTypeKey === channel);
        if (match) {
          if (!isGuid(match.latestPublishedVersionId)) throw new TypeError('Invalid registration profile version.');
          return match.latestPublishedVersionId;
        }
        if (page * size >= total) return undefined;
      }
      return undefined;
    },
    async listMine(): Promise<WeChatMiniProgramBindingResponse[]> {
      const value = await http.request<unknown>({ path: base + '/mine' });
      if (!Array.isArray(value)) throw new TypeError('Invalid WeChat binding list.');
      return value.map(readBinding);
    },
    async exchange(providerProfileVersionId: string, jsCode: string): Promise<WeChatMiniProgramBindingResponse> {
      return readBinding(await http.request<unknown>({
        path: base + '/exchange',
        method: 'POST',
        data: { providerProfileVersionId, jsCode },
        retryUnauthorized: false
      }));
    },
    async report(appId: string, data: SubscriptionReport): Promise<WeChatMiniProgramBindingResponse> {
      return readBinding(await http.request<unknown>({
        path: `${base}/${encodeURIComponent(appId)}/subscriptions`,
        method: 'POST',
        data,
        retryUnauthorized: false
      }));
    }
  };
}

export type WeChatSubscriptionClient = ReturnType<typeof createWeChatSubscriptionClient>;
