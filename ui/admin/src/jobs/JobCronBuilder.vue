<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { ElButton, ElInput, ElInputNumber, ElOption, ElSelect } from 'element-plus';
import { Calendar } from '@element-plus/icons-vue';
import { useAdminI18n } from '../i18n/adminI18n';
import {
  buildCron, createCronDraft, cronLengthLimit, fields, frequencies, hasPossibleDate,
  minuteIntervals, modesFor, monthlyModes, parseFields, type Frequency
} from './cronBuilder';

const props = defineProps<{ expression: string; disabled: boolean; zone: string }>();
const emit = defineEmits<{ apply: [expression: string]; draft: [expression: string | undefined] }>();
const { t, locale } = useAdminI18n();
const expanded = ref(false);
const draft = ref(createCronDraft(''));
const expression = computed(() => buildCron(draft.value));
const error = computed(() => {
  if (!draft.value.frequency) return t('hostJobs.manualCron');
  if (!expression.value) return t('hostJobs.incompleteCron');
  if (expression.value.length > cronLengthLimit) return t('hostJobs.cronTooLong');
  if (!hasPossibleDate(expression.value)) return t('hostJobs.cronImpossible');
  return '';
});

// undefined 表示未打开，空字符串表示草稿尚不可预览。两者都不能把旧预览当作新结果。
watch(() => expanded.value ? (error.value ? '' : expression.value) : undefined, value => emit('draft', value));

const options = computed(() => {
  const format = new Intl.DateTimeFormat(locale.value, { weekday: 'long', timeZone: 'UTC' });
  return fields.map(field => Array.from({ length: field.max - field.min + 1 }, (_, i) => {
    const value = field.min + i;
    // 周日的两个编号在范围端点含义不同，不能把 1-7 回填为 1-0。
    const label = field.name === 'weekday' ? format.format(Date.UTC(2026, 0, 4 + value)) + ' (' + value + ')' : String(value);
    return { value, label };
  }));
});
const weekdays = computed(() => [1, 2, 3, 4, 5, 6, 0].map(i => options.value[4][i]));

// 月度快捷方式仅显示一个规则；五段、六段自定义方式复用同一组日历控件。
const rows = computed(() => {
  if (draft.value.frequency === 'monthly') {
    return [{ part: draft.value.monthly, index: 2, choices: monthlyModes }];
  }
  if (draft.value.frequency !== 'custom' && draft.value.frequency !== 'secondsCron') return [];
  return draft.value.parts.map((part, index) => ({ part, index, choices: modesFor(fields[index]) }));
});
const calendarHints = computed(() => {
  const hints: string[] = [];
  for (const { part, index } of rows.value) {
    if (part.mode === 'lastBusinessDay' || part.mode === 'nearestWeekday') hints.push(t('hostJobs.weekdayHint'));
    if (part.mode === 'nthWeekday' && part.ordinal === 5) hints.push(t('hostJobs.fifthHint'));
    if (index === 2 && ((part.mode === 'specified' && part.values.some(day => day > 28))
      || (part.mode === 'nearestWeekday' && part.calendarDay > 28))) hints.push(t('hostJobs.skipShortMonth'));
  }
  return hints;
});

function toggle(): void {
  if (!expanded.value) draft.value = createCronDraft(props.expression);
  expanded.value = !expanded.value;
}

function changeFrequency(next: Frequency): void {
  // 切换编辑方式时从当前草稿回填日历字段，六段的秒值单独保留。
  const calendar = expression.value.split(' ').slice(-5).join(' ');
  if (next === 'custom' || next === 'secondsCron') {
    const parts = parseFields(calendar);
    if (parts) draft.value.parts = parts;
  }
  if (next === 'monthly' && draft.value.frequency !== 'monthly') {
    const current = createCronDraft(calendar);
    if (current.frequency === 'monthly') {
      draft.value.monthly = current.monthly;
      draft.value.time = current.time;
    }
  }
  draft.value.frequency = next;
}

function apply(): void {
  if (error.value || props.disabled) return;
  emit('apply', expression.value);
  expanded.value = false;
}
</script>

<template>
  <div class="cron-generator">
    <ElButton type="primary" plain :icon="Calendar" data-testid="cron-builder-toggle"
      :aria-expanded="expanded" :disabled="disabled" @click="toggle">
      {{ expanded ? t('hostJobs.discardCron') : t('hostJobs.cronBuild') }}
    </ElButton>
    <div v-if="expanded" class="builder">
      <div class="quick-fields">
        <label>{{ t('hostJobs.frequency') }}
          <ElSelect :model-value="draft.frequency" data-testid="cron-frequency" @change="changeFrequency">
            <ElOption v-for="choice in frequencies" :key="choice" :label="t(`hostJobs.${choice}`)" :value="choice" />
          </ElSelect>
        </label>
        <template v-if="draft.frequency === 'fixedInterval'">
          <label>{{ t('hostJobs.fixedInterval') }}
            <ElInputNumber v-model="draft.duration" :min="1" :max="Math.floor(31536000 / draft.unit)" :precision="0" data-testid="cron-duration" />
          </label>
          <label>{{ t('hostJobs.intervalUnit') }}
            <ElSelect v-model="draft.unit" data-testid="cron-duration-unit">
              <ElOption :value="1" :label="t('hostJobs.second')" />
              <ElOption :value="60" :label="t('hostJobs.minute')" />
              <ElOption :value="3600" :label="t('hostJobs.hour')" />
            </ElSelect>
          </label>
        </template>
        <label v-else-if="draft.frequency === 'secondsCron'">{{ t('hostJobs.second') }}
          <ElInput v-model="draft.seconds" placeholder="0,15,30,45" data-testid="cron-seconds" />
        </label>
        <label v-else-if="draft.frequency === 'interval'">{{ t('hostJobs.minute') }}
          <ElSelect v-model="draft.step">
            <ElOption v-for="value in minuteIntervals" :key="value" :value="value" />
          </ElSelect>
        </label>
        <label v-else-if="draft.frequency === 'hourly'">{{ t('hostJobs.minute') }}
          <ElSelect v-model="draft.minutes" multiple collapse-tags collapse-tags-tooltip
            :placeholder="t('hostJobs.selectValues')" data-testid="cron-minutes">
            <ElOption v-for="entry in options[0]" :key="entry.value" v-bind="entry" />
          </ElSelect>
        </label>
        <template v-else-if="draft.frequency && draft.frequency !== 'custom'">
          <label v-if="draft.frequency === 'weekly'">{{ t('hostJobs.weekday') }}
            <ElSelect v-model="draft.weekdays" multiple collapse-tags collapse-tags-tooltip
              :placeholder="t('hostJobs.selectValues')" data-testid="cron-weekdays">
              <ElOption v-for="entry in weekdays" :key="entry.value" v-bind="entry" />
            </ElSelect>
          </label>
          <template v-if="draft.frequency === 'yearly'">
            <label>{{ t('hostJobs.month') }}
              <ElSelect v-model="draft.month">
                <ElOption v-for="entry in options[3]" :key="entry.value" v-bind="entry" />
              </ElSelect>
            </label>
            <label>{{ t('hostJobs.day') }}
              <ElSelect v-model="draft.yearDay">
                <ElOption v-for="entry in options[2]" :key="entry.value" v-bind="entry" />
              </ElSelect>
            </label>
          </template>
          <label>{{ t('hostJobs.time') }} · {{ zone }}
            <ElInput v-model="draft.time" type="time" data-testid="cron-time" />
          </label>
        </template>
        <small v-if="draft.frequency === 'custom' || draft.frequency === 'secondsCron'">{{ t('hostJobs.customHint') }}</small>
      </div>
      <div v-for="{ part, index, choices } in rows" :key="fields[index].name" class="part"
        :data-testid="'cron-part-' + fields[index].name">
        <label>{{ draft.frequency === 'monthly' ? t('hostJobs.monthRule') : t(`hostJobs.${fields[index].name}`) }}
          <ElSelect v-model="part.mode" :data-testid="'cron-mode-' + fields[index].name"
            :aria-label="draft.frequency === 'monthly' ? t('hostJobs.monthRule') : t(`hostJobs.${fields[index].name}`)">
            <ElOption v-for="mode in choices" :key="mode" :value="mode"
              :label="draft.frequency === 'monthly' && mode === 'specified' ? t('hostJobs.monthDates') : t(`hostJobs.${mode}`)" />
          </ElSelect>
        </label>
        <ElSelect v-if="part.mode === 'specified'" v-model="part.values" multiple collapse-tags
          :data-testid="draft.frequency === 'monthly' ? 'cron-days' : undefined"
          collapse-tags-tooltip :max-collapse-tags="3" :placeholder="t('hostJobs.selectValues')"
          :aria-label="t('hostJobs.selectValues')">
          <ElOption v-for="entry in options[index]" :key="entry.value" v-bind="entry" />
        </ElSelect>
        <label v-else-if="part.mode === 'nearestWeekday'">{{ t('hostJobs.day') }}
          <ElSelect v-model="part.calendarDay" data-testid="cron-calendar-day">
            <ElOption v-for="entry in options[2]" :key="entry.value" v-bind="entry" />
          </ElSelect>
        </label>
        <div v-else-if="part.mode === 'nthWeekday' || part.mode === 'lastWeekday'" class="range">
          <label v-if="part.mode === 'nthWeekday'">{{ t('hostJobs.ordinal') }}
            <ElSelect v-model="part.ordinal" data-testid="cron-ordinal">
              <ElOption v-for="n in 5" :key="n" :value="n" />
            </ElSelect>
          </label>
          <label>{{ t('hostJobs.weekday') }}
            <ElSelect v-model="part.calendarWeekday" data-testid="cron-calendar-weekday">
              <ElOption v-for="entry in options[4]" :key="entry.value" v-bind="entry" />
            </ElSelect>
          </label>
        </div>
        <div v-else-if="part.mode === 'range' || part.mode === 'stride'" class="range">
          <template v-if="part.mode === 'range'">
            <label>{{ t('hostJobs.rangeFrom') }}
              <ElSelect v-model="part.start">
                <ElOption v-for="entry in options[index]" :key="entry.value" v-bind="entry" />
              </ElSelect>
            </label>
            <label>{{ t('hostJobs.rangeTo') }}
              <ElSelect v-model="part.end">
                <ElOption v-for="entry in options[index]" :key="entry.value" v-bind="entry" />
              </ElSelect>
            </label>
          </template>
          <label>{{ t('hostJobs.stepSize') }}
            <ElSelect v-model="part.step">
              <ElOption v-for="value in fields[index].max" :key="value" :value="value" />
            </ElSelect>
          </label>
        </div>
      </div>
      <small v-for="hint in calendarHints" :key="hint">{{ hint }}</small>
      <small v-if="error" role="status" class="warning">{{ error }}</small>
      <div class="output">
        <code translate="no" data-testid="cron-result">{{ expression || '—' }}</code>
        <ElButton type="primary" :disabled="disabled || !!error" data-testid="cron-apply" @click="apply">
          {{ t('hostJobs.cronApply') }}
        </ElButton>
      </div>
    </div>
  </div>
</template>

<style scoped>
.cron-generator { container-type: inline-size; }
.builder { display: grid; grid-template-columns: minmax(0, 1fr); gap: 12px; margin-top: 8px; padding: 14px; border: 1px solid var(--el-border-color); border-radius: 8px; }
/* 表达式长度变化不能反向改变选择器宽度，否则组件的尺寸监听会重复触发布局。 */
.quick-fields, .part, .range { display: grid; gap: 10px; align-items: end; }
/* 下拉框收起时仍要测量弹层。固定重复方式所在的列宽，切换选项不随同排控件数伸缩。 */
.quick-fields { grid-template-columns: repeat(auto-fill, minmax(min(100%, 192px), 1fr)); }
.quick-fields small { grid-column: 2 / -1; align-self: center; }
.part { grid-template-columns: 242px minmax(0, 1fr); }
.range { grid-template-columns: repeat(auto-fit, minmax(min(100%, 100px), 1fr)); }
.builder label { display: grid; grid-template-columns: minmax(0, 1fr); min-width: 0; gap: 4px; }
.output { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 8px; border-top: 1px solid var(--el-border-color-lighter); padding-top: 12px; }
.output code { color: var(--el-color-primary); font-size: 15px; overflow-wrap: anywhere; }
.builder small { color: var(--el-text-color-secondary); }
.builder .warning { color: var(--el-color-danger); }
@container (min-width: 640px) {
  .builder .part > label { grid-template-columns: 90px minmax(0, 1fr); align-items: center; }
}
@container (max-width: 639px) {
  .part { grid-template-columns: minmax(0, 1fr); }
  .builder .part > label { grid-template-columns: minmax(0, 1fr) minmax(110px, 55%); align-items: center; }
  .quick-fields small { grid-column: 1 / -1; }
}
</style>
