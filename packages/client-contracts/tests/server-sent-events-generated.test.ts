import { describe, expect, it } from 'vitest';
import { readAiStreamChatMessageEvent } from '../src/generated/guards.generated';

describe('生成的聊天 SSE 事件契约', () => {
  it('事件名称可收窄到对应载荷', () => {
    const event = readAiStreamChatMessageEvent({ event: 'delta', data: { delta: 'hello' } });
    expect(event.event).toBe('delta');
    if (event.event === 'delta') expect(event.data.delta).toBe('hello');
  });

  it.each([
    { event: 'unknown', data: { delta: 'hello' } },
    { event: 'delta', data: { delta: 42 } },
    { event: 'done', data: { delta: 'hello' } },
    { event: 'error', data: { message: null } }
  ])('拒绝事件名称与载荷不一致的帧：%j', frame => {
    expect(() => readAiStreamChatMessageEvent(frame)).toThrow('client.invalid_ai_stream_chat_message_event');
  });

  it('完成事件仅归一无精度损失的整数字符串', () => {
    const data = { assistantMessageId: '01912345-6789-7abc-8def-0123456789ab', promptTokens: '42', completionTokens: null };
    const event = readAiStreamChatMessageEvent({ event: 'done', data });
    if (event.event === 'done') {
      expect(event.data.promptTokens).toBe(42);
      expect(event.data.completionTokens).toBeNull();
    }
    expect(() => readAiStreamChatMessageEvent({ event: 'done', data: { ...data, promptTokens: '9007199254740993' } })).toThrow();
  });
});
