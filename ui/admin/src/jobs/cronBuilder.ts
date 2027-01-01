/** 与计划表的 CronExpression 列和调度器的长度限制保持一致。 */
export const cronLengthLimit = 128;
export const frequencies = ['interval', 'hourly', 'daily', 'workdays', 'weekly', 'monthly', 'yearly', 'custom', 'secondsCron', 'fixedInterval'] as const;
export type Frequency = typeof frequencies[number];
// 仅整除一小时的步长才能保证跨小时仍等距。其他步长保留在自定义模式。
export const minuteIntervals = [1, 2, 3, 4, 5, 6, 10, 12, 15, 20, 30];
export const fields = [
  { name: 'minute', min: 0, max: 59 },
  { name: 'hour', min: 0, max: 23 },
  { name: 'day', min: 1, max: 31 },
  { name: 'month', min: 1, max: 12 },
  { name: 'weekday', min: 0, max: 7 }
] as const;
const modes = ['anyValue', 'specified', 'range', 'stride'] as const;
const dayModes = ['lastDay', 'lastBusinessDay', 'nearestWeekday'] as const;
const weekModes = ['nthWeekday', 'lastWeekday'] as const;
export const monthlyModes = ['specified', ...dayModes, ...weekModes] as const;
type Mode = typeof modes[number] | typeof monthlyModes[number];
const weekdayNames = ['sun', 'mon', 'tue', 'wed', 'thu', 'fri', 'sat'];

// 日期修饰符仅用于日字段，星期修饰符仅用于星期字段。
export function modesFor(field: Field): readonly Mode[] {
  if (field.name === 'day') return [...modes, ...dayModes];
  if (field.name === 'weekday') return [...modes, ...weekModes];
  return modes;
}
type Field = typeof fields[number];
type Part = {
  mode: Mode;
  calendarDay: number;
  calendarWeekday: number;
  ordinal: number;
  values: number[];
  start: number;
  end: number;
  step: number;
};

const macros = new Map([
  ['@hourly', '0 * * * *'], ['@daily', '0 0 * * *'], ['@weekly', '0 0 * * 0'],
  ['@monthly', '0 0 1 * *'], ['@yearly', '0 0 1 1 *'], ['@annually', '0 0 1 1 *']
]);

function inRange(n: number, field: Field): boolean {
  return Number.isInteger(n) && n >= field.min && n <= field.max;
}

function serializePart(part: Part, field: Field): string {
  if (!modesFor(field).includes(part.mode)) return '';
  if (part.mode === 'anyValue') return '*';
  if (part.mode === 'lastDay') return 'L';
  if (part.mode === 'lastBusinessDay') return 'LW';
  if (part.mode === 'nearestWeekday') return inRange(part.calendarDay, field) ? part.calendarDay + 'W' : '';
  if (part.mode === 'nthWeekday' || part.mode === 'lastWeekday') {
    if (!inRange(part.calendarWeekday, field)) return '';
    if (part.mode === 'lastWeekday') return part.calendarWeekday + 'L';
    if (!Number.isInteger(part.ordinal) || part.ordinal < 1 || part.ordinal > 5) return '';
    return part.calendarWeekday + '#' + part.ordinal;
  }
  if (part.mode === 'specified') {
    if (!part.values.every(n => inRange(n, field))) return '';
    return [...new Set(part.values)].sort((a, b) => a - b).join(',');
  }
  if (!Number.isInteger(part.step) || part.step < 1 || part.step > field.max) return '';
  if (part.mode === 'stride') return '*/' + part.step;
  if (!inRange(part.start, field) || !inRange(part.end, field) || part.end < part.start) return '';
  return part.start + '-' + part.end + (part.step > 1 ? '/' + part.step : '');
}

function parsePart(value: string, field: Field): Part | undefined {
  const part: Part = {
    mode: 'anyValue', values: [], start: field.min, end: field.max, step: 1,
    calendarDay: 1, calendarWeekday: 1, ordinal: 1
  };
  if (value === '*') return part;
  if (field.name === 'day') {
    if (value === 'l' || value === 'lw') return { ...part, mode: value === 'l' ? 'lastDay' : 'lastBusinessDay' };
    const nearest = /^([1-9]|[12]\d|3[01])w$/.exec(value);
    if (nearest) return { ...part, mode: 'nearestWeekday', calendarDay: Number(nearest[1]) };
  }
  if (field.name === 'weekday') {
    const relative = /^([0-7]|sun|mon|tue|wed|thu|fri|sat)(l|#([1-5]))$/.exec(value);
    if (relative) return {
      ...part, mode: relative[2] === 'l' ? 'lastWeekday' : 'nthWeekday',
      calendarWeekday: relative[1].length === 1 ? Number(relative[1]) : weekdayNames.indexOf(relative[1]),
      ordinal: Number(relative[3] ?? 1)
    };
  }
  if (/^\d{1,2}(,\d{1,2})*$/.test(value)) {
    part.mode = 'specified';
    part.values = value.split(',').map(Number);
  } else {
    const match = /^(\*|(\d{1,2})-(\d{1,2}))(?:\/(\d{1,2}))?$/.exec(value);
    if (!match) return;
    part.mode = match[1] === '*' ? 'stride' : 'range';
    if (part.mode === 'range') {
      part.start = Number(match[2]);
      part.end = Number(match[3]);
    }
    part.step = Number(match[4] ?? 1);
  }
  return serializePart(part, field) ? part : undefined;
}

export function parseFields(expression: string): Part[] | undefined {
  const parts = expression.trim().toLowerCase().split(/\s+/);
  if (parts.length !== fields.length) return;
  const result: Part[] = [];
  for (const [index, field] of fields.entries()) {
    const part = parsePart(parts[index], field);
    if (!part) return;
    result.push(part);
  }
  return result;
}

function detectFrequency(parts: Part[]): Frequency {
  const [minute, hour, day, month, weekday] = parts;
  const any = (part: Part) => part.mode === 'anyValue';
  const single = (part: Part) => part.mode === 'specified' && part.values.length === 1;
  if (any(hour) && any(day) && any(month) && any(weekday)) {
    if (any(minute) || (minute.mode === 'stride' && minuteIntervals.includes(minute.step))) return 'interval';
    if (minute.mode === 'specified') return 'hourly';
  }
  if (!single(hour) || !single(minute)) return 'custom';
  if (any(day) && any(month)) {
    if (any(weekday)) return 'daily';
    if (weekday.mode === 'nthWeekday' || weekday.mode === 'lastWeekday') return 'monthly';
    if (weekday.mode === 'range' && weekday.start === 1 && weekday.end === 5 && weekday.step === 1) return 'workdays';
    if (weekday.mode === 'specified') return 'weekly';
  }
  if (any(month) && any(weekday) && dayModes.some(mode => mode === day.mode)) return 'monthly';
  if (day.mode === 'specified' && any(weekday)) {
    if (any(month)) return 'monthly';
    if (single(month) && single(day)) return 'yearly';
  }
  return 'custom';
}

/** 无法完整解析时不猜测执行时间，等待用户自行选择替换方式。 */
export function createCronDraft(raw: string) {
  const input = raw.trim().toLowerCase();
  const fixed = /^@every ([1-9]\d{0,7})s$/.exec(input);
  const segments = input.split(/\s+/);
  const six = segments.length === 6 && !!parsePart(segments[0], fields[0]);
  const parsed = parseFields(six ? segments.slice(1).join(' ') : macros.get(input) ?? (input || '0 9 * * *'));
  const frequency: Frequency | undefined = fixed && Number(fixed[1]) <= 31536000 ? 'fixedInterval'
    : parsed ? (six ? 'secondsCron' : detectFrequency(parsed)) : undefined;
  const parts = parsed ?? fields.map(field => parsePart('*', field)!);
  const [minute, hour, day, month, weekday] = parts;
  // 月度快捷方式和自定义字段分别持有草稿，切换时避免联动修改旧规则。
  const monthly: Part = {
    ...day, mode: weekModes.some(mode => mode === weekday.mode) ? weekday.mode
      : dayModes.some(mode => mode === day.mode) ? day.mode : 'specified',
    values: day.values.length ? [...day.values] : [1],
    calendarWeekday: weekday.calendarWeekday, ordinal: weekday.ordinal
  };
  const padded = (n: number) => String(n).padStart(2, '0');
  return {
    frequency,
    seconds: six ? segments[0] : '0',
    duration: fixed ? Number(fixed[1]) : 30,
    unit: 1,
    parts,
    step: minute.mode === 'stride' && minuteIntervals.includes(minute.step) ? minute.step : minute.mode === 'anyValue' ? 1 : 5,
    time: padded(hour.values[0] ?? 9) + ':' + padded(minute.values[0] ?? 0),
    minutes: minute.values.length ? [...minute.values] : [0],
    monthly,
    yearDay: day.values[0] ?? 1,
    month: month.values[0] ?? 1,
    // 周日可以写成 0 或 7，快捷模式只展示一个周日。
    weekdays: weekday.values.length ? [...new Set(weekday.values.map(n => n % 7))] : [1]
  };
}

export function buildCron(draft: ReturnType<typeof createCronDraft>): string {
  const { frequency, time, parts, step } = draft;
  if (!frequency) return '';
  if (frequency === 'fixedInterval') {
    const seconds = draft.duration * draft.unit;
    return Number.isInteger(seconds) && seconds >= 1 && seconds <= 31536000 ? '@every ' + seconds + 's' : '';
  }
  if (frequency === 'custom' || frequency === 'secondsCron') {
    const values = fields.map((field, i) => serializePart(parts[i], field));
    if (frequency === 'secondsCron') {
      const seconds = parsePart(draft.seconds.trim(), fields[0]);
      if (!seconds) return '';
      values.unshift(serializePart(seconds, fields[0]));
    }
    return values.every(Boolean) ? values.join(' ') : '';
  }
  if (frequency === 'interval') return minuteIntervals.includes(step) ? '*/' + step + ' * * * *' : '';
  const list = (values: number[], index: number) =>
    serializePart({ ...parts[index], mode: 'specified', values }, fields[index]);
  if (frequency === 'hourly') {
    const minutes = list(draft.minutes, 0);
    return minutes ? minutes + ' * * * *' : '';
  }
  if (!/^([01]\d|2[0-3]):[0-5]\d$/.test(time)) return '';
  const [hour, minute] = time.split(':').map(Number);
  if (frequency === 'monthly') {
    const { monthly } = draft;
    if (!monthlyModes.some(mode => mode === monthly.mode)) return '';
    const byWeekday = weekModes.some(mode => mode === monthly.mode);
    const rule = serializePart(monthly, fields[byWeekday ? 4 : 2]);
    if (!rule) return '';
    return [minute, hour, byWeekday ? '*' : rule, '*', byWeekday ? rule : '*'].join(' ');
  }
  if (frequency === 'yearly' && (!inRange(draft.yearDay, fields[2]) || !inRange(draft.month, fields[3]))) return '';
  const day = frequency === 'yearly' ? draft.yearDay : '*';
  const month = frequency === 'yearly' ? draft.month : '*';
  const weekday = frequency === 'weekly' ? list(draft.weekdays, 4) : frequency === 'workdays' ? '1-5' : '*';
  if (!day || !month || !weekday) return '';
  return [minute, hour, day, month, weekday].join(' ');
}

/** 一个月只有七种起始星期。检查所有可能的月历，避免把“本月无触发”误判为永远不会触发。 */
export function hasPossibleDate(expression: string): boolean {
  if (!expression.trim()) return false;
  const { frequency, parts } = createCronDraft(expression);
  if (!frequency) return false;
  if (frequency === 'fixedInterval') return true;
  const [, , day, month, weekday] = parts;
  const includes = (part: Part, value: number) => {
    if (part.mode === 'specified') return part.values.includes(value);
    return value >= part.start && value <= part.end && (value - part.start) % part.step === 0;
  };
  const lengths = new Set<number>();
  for (let m = 1; m <= 12; m++) {
    if (!includes(month, m)) continue;
    lengths.add(new Date(Date.UTC(2024, m, 0)).getUTCDate());
    if (m === 2) lengths.add(28);
  }
  for (const length of lengths) {
    for (let first = 0; first < 7; first++) {
      const weekdayOf = (date: number) => (first + date - 1) % 7;
      const target = day.mode === 'lastBusinessDay' ? length : day.calendarDay;
      if (day.mode === 'nearestWeekday' && target > length) continue;
      // W 不跨月，月初周六顺延到周一，月末周日提前到周五。
      const nearest = weekdayOf(target) === 6 ? (target === 1 ? 3 : target - 1)
        : weekdayOf(target) === 0 ? (target === length ? target - 2 : target + 1) : target;
      for (let date = 1; date <= length; date++) {
        const matches = day.mode === 'lastDay' ? date === length
          : day.mode === 'nearestWeekday' || day.mode === 'lastBusinessDay' ? date === nearest
          : includes(day, date);
        if (!matches) continue;
        const dow = weekdayOf(date);
        if (weekday.mode === 'nthWeekday' || weekday.mode === 'lastWeekday') {
          if (dow !== weekday.calendarWeekday % 7) continue;
          if (weekday.mode === 'lastWeekday' ? date + 7 > length : Math.ceil(date / 7) === weekday.ordinal) return true;
        } else if (includes(weekday, dow) || (dow === 0 && includes(weekday, 7))) return true;
      }
    }
  }
  return false;
}
