import { describe, expect, it } from 'vitest';
import { messages, messageKeys } from '@fullnet/admin-i18n';
import { compactMessagesSource } from '../../compact-messages';

describe('管理端生产字典', () => {
  it('逐项保留各语言的原文、顺序与占位符', async () => {
    const source = compactMessagesSource();
    const path = 'data:text/javascript;charset=utf-8,' + encodeURIComponent(source);
    const actual = await import(/* @vite-ignore */ path);
    expect(actual.messageKeys).toEqual(messageKeys);
    expect(actual.messages).toEqual(messages);
    expect(actual.zhCN).toBe(actual.messages['zh-CN']);
    expect(new TextEncoder().encode(source).length)
      .toBeLessThan(new TextEncoder().encode(JSON.stringify(messages)).length * 0.8);
  });
});
