import { flushPromises, mount } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { expect, it, vi } from 'vitest';
import { ElSelect } from 'element-plus';
import { listWorkflowForms, listWorkflowFormVersions } from '../api/workflow-forms';
import WorkflowVotePolicyEditor from './WorkflowVotePolicyEditor.vue';

vi.mock('../api/workflow-forms', () => ({ listWorkflowForms: vi.fn(), listWorkflowFormVersions: vi.fn() }));

it('投票表单切换立即清除旧版本，新表单加载失败时也不接收迟到的旧响应', async () => {
  type Versions = Awaited<ReturnType<typeof listWorkflowFormVersions>>;
  let resolveOld!: (rows: Versions) => void;
  vi.mocked(listWorkflowForms).mockResolvedValue([]);
  vi.mocked(listWorkflowFormVersions)
    .mockImplementationOnce(() => new Promise<Versions>(resolve => { resolveOld = resolve; }))
    .mockRejectedValueOnce(new Error('unavailable'));
  const wrapper = mount(WorkflowVotePolicyEditor, {
    props: { modelValue: { ballotFormVersionId: 'old', participationPercentage: 100, approvalPercentage: 60 }, resultFields: [] },
    global: { plugins: [createPinia()] }
  });
  try {
    await flushPromises();
    const [form, version] = wrapper.findAllComponents(ElSelect);
    form!.vm.$emit('change', 'first');
    const cleared = wrapper.emitted<[Record<string, unknown>]>('update:modelValue')![0]![0];
    expect(cleared).toEqual({ participationPercentage: 100, approvalPercentage: 60 });
    await wrapper.setProps({ modelValue: cleared });
    expect(version!.props('disabled')).toBe(true);
    form!.vm.$emit('change', 'second');
    await flushPromises();
    resolveOld([{ id: 'old', versionNumber: 1 }] as Versions);
    await flushPromises();
    expect(version!.props('disabled')).toBe(true);
    expect(version!.props('modelValue')).toBe('');
    expect(wrapper.find('[role="alert"]').exists()).toBe(true);
    expect(wrapper.emitted('update:modelValue')).toHaveLength(2);
  } finally { wrapper.unmount(); }
});
