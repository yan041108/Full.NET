import { computed, reactive, ref } from 'vue';
import type { HostJobSchedule } from '@fullnet/client-contracts';

// datetime-local 只承载数字。所有解析都显式指定时区，不能借用操作员电脑的本地时区。
const utcSeconds = (ms: number) => new Date(ms).toISOString().slice(0, 19);
type Clock = (ms: number) => string;

export function scheduleClock(zone: string): Clock | undefined {
  if (zone === 'UTC') return utcSeconds;
  try {
    const formatter = new Intl.DateTimeFormat('en-GB', {
      timeZone: zone, calendar: 'iso8601', numberingSystem: 'latn', hourCycle: 'h23',
      year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit'
    });
    return ms => {
      const p = Object.fromEntries(formatter.formatToParts(ms).map(({ type, value }) => [type, value]));
      return p.year.padStart(4, '0') + '-' + p.month + '-' + p.day + 'T' + p.hour + ':' + p.minute + ':' + p.second;
    };
  } catch {
    // 服务端可能接受浏览器不支持的时区名称。仍允许按 UTC 操作。
    return undefined;
  }
}

/** 取换日两侧的实际偏移，逐一反向核对。跳时返回零项，回拨保留两个时刻，兼容半小时变更。 */
export function possibleInstants(input: string, clock: Clock): string[] {
  if (!/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(:\d{2}(\.0+)?)?$/.test(input)) return [];
  const wall = input.length === 16 ? input + ':00' : input.slice(0, 19);
  const base = Date.parse(wall + 'Z');
  if (!Number.isFinite(base) || utcSeconds(base) !== wall || wall.startsWith('0000')) return [];
  if (clock === utcSeconds) return [wall + 'Z'];
  const matches = new Set<string>();
  const day = 86_400_000;
  for (const probe of [base - day, base, base + day]) {
    const offset = Date.parse(clock(probe) + 'Z') - probe;
    const candidate = base - offset;
    if (Number.isFinite(candidate) && clock(candidate) === wall && new Date(candidate).getUTCFullYear() >= 1
      && new Date(candidate).getUTCFullYear() <= 9999) matches.add(utcSeconds(candidate) + 'Z');
  }
  return [...matches].sort();
}

function timeField(clock: () => Clock) {
  const input = ref('');
  const original = ref<string | null>(null);
  const choice = ref('');
  const options = computed(() => input.value ? possibleInstants(input.value, clock()) : []);
  const utc = computed(() => {
    const candidates = options.value;
    const selected = candidates.length === 1 ? candidates[0] : choice.value;
    if (!selected || !candidates.includes(selected)) return null;
    // 控件只精确到秒。未修改时保留服务端原始偏移及小数秒，包括回拨的第二个时刻。
    if (original.value && utcSeconds(Date.parse(original.value)) + 'Z' === selected) return original.value;
    return selected;
  });
  const invalid = computed(() => !!input.value && !utc.value);

  function display(value: string | null) {
    input.value = value ? clock()(Date.parse(value)) : '';
    choice.value = value ? utcSeconds(Date.parse(value)) + 'Z' : '';
  }

  function reset(value?: string | null) {
    original.value = value ?? null;
    display(original.value);
  }

  function change(value: string) {
    input.value = value;
    choice.value = '';
  }

  return reactive({ input, choice, options, utc, invalid, reset, display, change });
}

export type ScheduleTimeField = ReturnType<typeof timeField>;

export function useScheduleTimes() {
  const timeZoneId = ref('UTC');
  const local = ref(false);
  const planClock = computed(() => scheduleClock(timeZoneId.value.trim()));
  const inputClock = () => local.value && planClock.value ? planClock.value : utcSeconds;
  const once = timeField(inputClock);
  const start = timeField(inputClock);
  const end = timeField(inputClock);
  const fields = [once, start, end];
  const invalid = computed(() => fields.some(field => field.invalid));

  // 先冻结三个绝对时刻，再切换显示坐标。不能让原来的表单数字被新时区重新解释。
  function switchClock(zone: string, useLocal: boolean) {
    if (invalid.value) return;
    const values = fields.map(field => field.utc);
    timeZoneId.value = zone.trim();
    local.value = useLocal && timeZoneId.value !== 'UTC' && !!planClock.value;
    fields.forEach((field, i) => field.display(values[i]));
  }

  function reset(item?: HostJobSchedule) {
    local.value = false;
    timeZoneId.value = item?.timeZoneId ?? 'UTC';
    once.reset(item?.oneTimeAtUtc);
    start.reset(item?.startTime);
    end.reset(item?.endTime);
  }

  return { timeZoneId, local, planClock, once, start, end, invalid, switchClock, reset };
}
