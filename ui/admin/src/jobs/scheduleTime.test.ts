import { describe, expect, it } from 'vitest';
import { possibleInstants, scheduleClock, useScheduleTimes } from './scheduleTime';

describe('任务计划的绝对时刻与时区', () => {
  it.each([
    ['UTC', '2099-03-01T00:00', ['2099-03-01T00:00:00Z']],
    ['Asia/Shanghai', '2099-03-01T00:00:01', ['2099-02-28T16:00:01Z']],
    ['Asia/Kathmandu', '2028-02-29T05:45', ['2028-02-29T00:00:00Z']],
    ['America/New_York', '2026-03-08T02:30', []],
    ['America/New_York', '2026-11-01T01:30', ['2026-11-01T05:30:00Z', '2026-11-01T06:30:00Z']],
    ['Australia/Lord_Howe', '2026-04-05T01:45', ['2026-04-04T14:45:00Z', '2026-04-04T15:15:00Z']],
    ['Australia/Lord_Howe', '2026-10-04T02:15', []],
    ['Pacific/Apia', '2011-12-30T09:00', []],
    ['UTC', '2099-02-29T09:00', []],
    ['UTC', '2099-02-28T24:00', []]
  ] as const)('按 %s 的日历换算 %s', (zone, input, expected) => {
    expect(possibleInstants(input, scheduleClock(zone)!)).toEqual(expected);
  });

  it('窗口跨越回拨时，两个相同的钟面时间保留各自的绝对时刻和精度', () => {
    const times = useScheduleTimes();
    times.start.reset('2026-11-01T01:30:00.3333333-04:00');
    times.end.reset('2026-11-01T06:30:00.6789123Z');
    times.switchClock('America/New_York', true);
    expect(times.start.input).toBe(times.end.input);
    expect(times.start.choice).toBe('2026-11-01T05:30:00Z');
    expect(times.end.choice).toBe('2026-11-01T06:30:00Z');
    expect(times.invalid.value).toBe(false);
    times.switchClock('Asia/Shanghai', true);
    expect(times.start.input).toBe('2026-11-01T13:30:00');
    expect(times.end.input).toBe('2026-11-01T14:30:00');
    times.switchClock('UTC', false);
    expect(times.start.utc).toBe('2026-11-01T01:30:00.3333333-04:00');
    expect(times.end.utc).toBe('2026-11-01T06:30:00.6789123Z');
  });

  it('重新输入重复时段必须重新选择，未消歧前不能切换时区', () => {
    const times = useScheduleTimes();
    times.switchClock('America/New_York', true);
    times.once.change('2026-11-01T01:30');
    expect(times.invalid.value).toBe(true);
    times.switchClock('UTC', false);
    expect(times.local.value).toBe(true);
    times.once.choice = times.once.options[1];
    expect(times.once.utc).toBe('2026-11-01T06:30:00Z');
    times.once.change('2026-11-01T01:31');
    expect(times.once.utc).toBeNull();
    times.once.change('');
    expect(times.invalid.value).toBe(false);
    times.reset();
    expect(times.local.value).toBe(false);
    expect(times.timeZoneId.value).toBe('UTC');
  });

  it('浏览器无法识别计划时区时回退 UTC，保留提交给服务器的时区名', () => {
    const times = useScheduleTimes();
    times.switchClock('Asia/Shanghai', true);
    times.start.change('2099-05-02T08:30');
    times.switchClock('FullNET/Unknown', true);
    expect(times.local.value).toBe(false);
    expect(times.start.input).toBe('2099-05-02T00:30:00');
    expect(times.timeZoneId.value).toBe('FullNET/Unknown');
  });
});
