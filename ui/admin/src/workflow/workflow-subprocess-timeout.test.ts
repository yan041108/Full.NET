import { mount } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { ElInputNumber, ElSelect } from 'element-plus';
import { nextTick } from 'vue';
import WorkflowSubprocessTimeoutEditor from './WorkflowSubprocessTimeoutEditor.vue';
import { describe, expect, it } from 'vitest';
import { readWorkflowSubprocessTimeout } from './workflow-subprocess';

describe('子流程超时闭合配置', () => {
  it('小时与天换算为分钟，回传时不重置单位，超限拒绝保存', async () => {
    const policy = { dueAfterMinutes: 120, pauseModeKey: 'freeze' as const, actionKey: 'continue' as const };
    const wrapper = mount(WorkflowSubprocessTimeoutEditor, { props: { modelValue: policy, disabled: false, targets: [] },
      global: { plugins: [createPinia()] } });
    try {
      const unit = wrapper.getComponent(ElSelect);
      const duration = wrapper.getComponent(ElInputNumber);
      expect(unit.props('modelValue')).toBe('hour');
      expect(duration.props('modelValue')).toBe(2);
      duration.vm.$emit('update:modelValue', 24);
      await nextTick();
      expect(wrapper.emitted('update:modelValue')?.at(-1)).toEqual([{ ...policy, dueAfterMinutes: 1440 }]);
      await wrapper.setProps({ modelValue: { ...policy, dueAfterMinutes: 1440 } });
      expect(unit.props('modelValue')).toBe('hour');
      unit.vm.$emit('update:modelValue', 'day');
      await nextTick();
      expect(wrapper.emitted('update:modelValue')?.at(-1)).toEqual([{ ...policy, dueAfterMinutes: 34560 }]);
      duration.vm.$emit('update:modelValue', 366);
      await nextTick();
      expect(wrapper.emitted('update:modelValue')?.at(-1)).toEqual([null]);
      expect(wrapper.get('[role="alert"]').text()).toContain('365');
      await wrapper.setProps({ modelValue: { ...policy, dueAfterMinutes: 2880 } });
      expect(unit.props('modelValue')).toBe('day');
      expect(duration.props('modelValue')).toBe(2);
      await wrapper.setProps({ modelValue: { ...policy, dueAfterMinutes: 61 } });
      expect(unit.props('modelValue')).toBe('minute');
      expect(duration.props('modelValue')).toBe(61);
    } finally { wrapper.unmount(); }
  });
  it('保留显式暂停方式及静态后继', () => {
    const value = { dueAfterMinutes: 60, pauseModeKey: 'freeze', actionKey: 'route', nextNodeKey: 'fallback' };
    expect(readWorkflowSubprocessTimeout(value)).toEqual(value);
    expect(readWorkflowSubprocessTimeout({ dueAfterMinutes: 1, pauseModeKey: 'elapsed', actionKey: 'continue' }).actionKey).toBe('continue');
  });
  it('拒绝缺失目标、隐式暂停语义、越界与额外属性', () => {
    for (const value of [
      { dueAfterMinutes: 0, pauseModeKey: 'freeze', actionKey: 'continue' },
      { dueAfterMinutes: 1, actionKey: 'continue' },
      { dueAfterMinutes: 1, pauseModeKey: 'freeze', actionKey: 'route' },
      { dueAfterMinutes: 1, pauseModeKey: 'freeze', actionKey: 'continue', nextNodeKey: 'fallback' },
      { dueAfterMinutes: 1, pauseModeKey: 'freeze', actionKey: 'continue', tenantId: 'host' }
    ]) expect(() => readWorkflowSubprocessTimeout(value)).toThrow();
  });
});
