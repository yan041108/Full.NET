import { describe, expect, it } from 'vitest';
import { buildCron, createCronDraft, hasPossibleDate } from './cronBuilder';

describe('任务计划 Cron 生成器', () => {
  it.each([
    ['@every 90s', 'fixedInterval'], ['*/15 * * * * *', 'secondsCron'], ['0,15,30,45 0 9 * * 1-5', 'secondsCron'],
    ['*/15 * * * *', 'interval'], ['0,20,45 * * * *', 'hourly'],
    ['25 8 * * *', 'daily'], ['15 10 * * 1-5', 'workdays'],
    ['30 8 * * 1,3,5', 'weekly'], ['0 12 1,15,31 * *', 'monthly'],
    ['0 9 L * *', 'monthly'], ['5 16 LW * *', 'monthly'], ['0 9 15W * *', 'monthly'],
    ['0 9 * * 1#2', 'monthly'], ['30 8 * * 5L', 'monthly'], ['5 9 * * 7L', 'monthly'],
    ['0 9 L 1,3,6 *', 'custom'], ['0 12 1W * 1-5', 'custom'], ['0 12 * 2 1#5', 'custom'],
    ['15 0 9 LW * *', 'secondsCron'], ['*/5 0 9 * * 0#3', 'secondsCron'],
    ['5 9 29 2 *', 'yearly'], ['0,30 8,17 * * 1,3,5', 'custom'],
    ['*/7 8-18/2 1-15 1,3,6 1-7', 'custom'], ['15 8 * * 1-5/2', 'custom']
  ])('从 %s 回填并再次生成', (expression, mode) => {
    const draft = createCronDraft(expression);
    expect(draft.frequency).toBe(mode);
    expect(buildCron(draft)).toBe(expression);
  });

  it.each([
    ['@hourly', '0 * * * *'], ['@daily', '0 0 * * *'], ['@weekly', '0 0 * * 0'],
    ['@monthly', '0 0 1 * *'], ['@yearly', '0 0 1 1 *'], [' @ANNUALLY ', '0 0 1 1 *'],
    ['0 0 * * MON#2', '0 0 * * 1#2'], ['0 0 * * FriL', '0 0 * * 5L'],
    ['0 9 lw * *', '0 9 LW * *'], ['0 9 1w * *', '0 9 1W * *'],
    [' 05  09 * * 7,1,0 ', '5 9 * * 0,1']
  ])('按服务端规则展开 %s', (raw, expression) => {
    expect(buildCron(createCronDraft(raw))).toBe(expression);
  });

  it.each([
    '0 0 L-2 * *', '0 0 * * MON#0', '0 0 * * 0#6', '0 0 * * 8L', '0 0 * * 1#2,3',
    '0 0 0W * *', '0 0 32W * *', '0 0 * LW *', '0 0 * * W', '0 0 1#2 * *', '0 0 9 * * ?', '@unknown', '0 24 * * *',
    '60 * * * *', '0 9 0 * *', '0 9 * 13 *', '0 9 * * 8', '*/0 * * * *', '0 9-4 * * *'
  ])('无法完整回填 %s 时不提供默认替代值', raw => {
    const draft = createCronDraft(raw);
    expect(draft.frequency).toBeUndefined();
    expect(buildCron(draft)).toBe('');
  });

  it('清空多选和时间后不能悄悄切换为任意时间', () => {
    const draft = createCronDraft('0 9 * * 1,3');
    draft.weekdays = [];
    expect(buildCron(draft)).toBe('');
    draft.weekdays = [5, 2];
    expect(buildCron(draft)).toBe('0 9 * * 2,5');
    draft.time = '';
    expect(buildCron(draft)).toBe('');
    draft.frequency = 'custom';
    draft.parts[0].values = [];
    expect(buildCron(draft)).toBe('');
  });

  it('自定义修饰符只接受对应字段，并校验序号与目标日期', () => {
    const draft = createCronDraft('0 9 * * 1#2');
    draft.monthly.ordinal = 6;
    expect(buildCron(draft)).toBe('');
    draft.monthly.mode = 'nearestWeekday';
    draft.monthly.calendarDay = 32;
    expect(buildCron(draft)).toBe('');
    draft.frequency = 'custom';
    draft.parts[0].mode = 'lastDay';
    expect(buildCron(draft)).toBe('');
  });

  it.each([
    ['0 9 31W 2 *', false], ['0 9 29W 2 *', true], ['0 9 * 2 1#5', true],
    ['0 9 L * 1#3', false], ['0 9 L * 5L', true], ['0 9 15W * 0,7', false],
    ['0 9 LW * 1#1', false], ['0 9 1W * 1', true], ['0 9 31 * 1#5', true],
    ['0 9 1-7 * 5L', false], ['0 9 1 * 7', true], ['0 9 29 2 4#5', true]
  ])('判断月历组合 %s 是否可能执行', (expression, possible) => {
    expect(hasPossibleDate(expression)).toBe(possible);
  });

  it('日期在至少一个所选月份可达，允许闰年', () => {
    expect(hasPossibleDate('0 9 29 2 *')).toBe(true);
    expect(hasPossibleDate('0 9 30 2 *')).toBe(false);
    expect(hasPossibleDate('0 9 31 2,4,6 *')).toBe(false);
    expect(hasPossibleDate('0 9 30-31 2-4/2 *')).toBe(true);
  });
});
