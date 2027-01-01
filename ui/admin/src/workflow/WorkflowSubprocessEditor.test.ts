import { flushPromises, mount } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ElOption, ElSelect, ElSwitch } from 'element-plus';
import type { WorkflowFormField } from '@fullnet/client-contracts';
import { getSubprocessAsset, listSubprocessDefinitions, listSubprocessVersions } from '../api/workflow-subprocesses';
import { useSessionStore } from '../auth/session';
import WorkflowSubprocessEditor from './WorkflowSubprocessEditor.vue';
import WorkflowVue3Designer from './WorkflowVue3Designer.vue';
vi.mock('../api/workflow-subprocesses', () => ({ getSubprocessAsset: vi.fn(), listSubprocessDefinitions: vi.fn(), listSubprocessVersions: vi.fn() }));
const version = '11111111-1111-4111-8111-111111111111'; const definition = '22222222-2222-4222-8222-222222222222';
const field = (fieldKey: string): WorkflowFormField => ({ fieldKey, fieldTypeKey: 'text', required: false, constraints: {} });
const fields = [field('title'), field('result')]; const child: Awaited<ReturnType<typeof getSubprocessAsset>> = { definitionId: definition, versionId: version, fields: [field('subject'), field('answer')] };
const config = { subprocessPolicy: { definitionVersionId: version, inputFields: { subject: 'title' }, outputFields: { result: 'answer' } }, fieldPolicies: { title: 'readOnly', result: 'editable' } };
beforeEach(() => {
  vi.clearAllMocks(); vi.mocked(getSubprocessAsset).mockResolvedValue(child);
  vi.mocked(listSubprocessDefinitions).mockResolvedValue([{ id: definition, definitionKey: 'child', latestPublishedVersionId: version, statusKey: 'active' } as Awaited<ReturnType<typeof listSubprocessDefinitions>>[number]]);
  vi.mocked(listSubprocessVersions).mockResolvedValue([{ id: version, versionNumber: 1 } as Awaited<ReturnType<typeof listSubprocessVersions>>[number]]);
});
describe('子流程配置抽屉', () => {
  it('重开后独立单项附件映射和人员集合发起人仍保留读权限', async () => {
    const docs: WorkflowFormField = { ...field('files'), fieldTypeKey: 'attachment', constraints: { maxCount: 2, maxSizeBytes: 1024, allowedExtensions: ['png'] } };
    const people: WorkflowFormField = { ...field('people'), fieldTypeKey: 'checkbox', constraints: { options: [version, definition] } };
    const modelValue = { ...config, fieldPolicies: { ...config.fieldPolicies, files: 'readOnly', people: 'readOnly' },
      starterPolicy: { source: { kindKey: 'item_field_user', fieldKey: 'people' } },
      multiInstancePolicy: { modeKey: 'serial', requiredPercentage: 100, emptyModeKey: 'reject', outputReducers: { result: 'first' },
        source: { kindKey: 'fixed_count', count: 2, itemSourceFieldKey: 'files', itemFieldKey: 'picture' } } };
    vi.mocked(getSubprocessAsset).mockResolvedValue({ ...child, fields: [...child.fields, { ...docs, fieldKey: 'picture', required: true }] });
    const wrapper = mount(WorkflowSubprocessEditor, { props: { modelValue, fields: [...fields, docs, people], disabled: false }, global: { plugins: [createPinia()] } });
    try {
      await flushPromises();
      const save = wrapper.get('[data-testid="subprocess-save"]');
      expect(save.attributes('disabled')).toBeUndefined();
      await save.trigger('click');
      expect(wrapper.emitted('save')?.[0]?.[0]).toEqual(modelValue);
      await wrapper.setProps({ fields: [...fields, docs] });
      await flushPromises();
      expect(save.attributes('disabled')).toBeDefined();
    } finally { wrapper.unmount(); }
  });
  it('当前流程禁选，旧草稿的自引用不能重新保存', async () => {
    const wrapper = mount(WorkflowSubprocessEditor, { props: { modelValue: config, fields, parentDefinitionId: definition, disabled: false }, global: { plugins: [createPinia()] } });
    try {
      await flushPromises();
      const option = wrapper.findAllComponents(ElOption).find(item => item.props('value') === definition);
      expect(option?.props('disabled')).toBe(true);
      expect(listSubprocessVersions).not.toHaveBeenCalled();
      expect(wrapper.get('[data-testid="subprocess-reference-issue"]').text()).toContain('循环引用');
      expect(wrapper.get('[data-testid="subprocess-save"]').attributes('disabled')).toBeDefined();
      expect(wrapper.emitted('save')).toBeUndefined();
    } finally { wrapper.unmount(); }
  });
  it('需要选人时必须由用户关闭自动跳过发起节点，手动确认随配置保存', async () => {
    vi.mocked(getSubprocessAsset).mockResolvedValue({ ...child, requiresManualStart: true });
    const wrapper = mount(WorkflowSubprocessEditor, { props: { modelValue: config, fields, disabled: false }, global: { plugins: [createPinia()] } });
    try {
      await flushPromises();
      const save = wrapper.get('[data-testid="subprocess-save"]');
      expect(save.attributes('disabled')).toBeDefined();
      expect(wrapper.get('[data-testid="subprocess-confirmation-required"]').text()).toContain('发起人选人');
      wrapper.findAllComponents(ElSwitch).find(item => item.attributes('data-testid') === 'workflow-subprocess-auto-start')!.vm.$emit('update:modelValue', false);
      await flushPromises();
      expect(wrapper.find('[data-testid="subprocess-confirmation-required"]').exists()).toBe(false);
      expect(save.attributes('disabled')).toBeUndefined();
      await save.trigger('click');
      const saved = { ...config, subprocessPolicy: { ...config.subprocessPolicy, manualStart: true } };
      expect(wrapper.emitted('save')?.[0]?.[0]).toEqual(saved);
      await wrapper.setProps({ modelValue: saved });
      await flushPromises();
      expect(save.attributes('disabled')).toBeUndefined();
    } finally { wrapper.unmount(); }
  });
  it.each(['cycle', 'limit', 'rootOnly'] as const)('被拦截的版本允许切换到同一定义的可用版本 %s', async referenceIssue => {
    const parentDefinitionId = '33333333-3333-4333-8333-333333333333';
    const other = '44444444-4444-4444-8444-444444444444';
    vi.mocked(getSubprocessAsset).mockResolvedValueOnce({ ...child, fields: [], referenceIssue })
      .mockResolvedValueOnce({ ...child, versionId: other });
    vi.mocked(listSubprocessVersions).mockResolvedValueOnce([version, other].map((id, index) =>
      ({ id, versionNumber: index + 1 } as Awaited<ReturnType<typeof listSubprocessVersions>>[number])));
    const wrapper = mount(WorkflowSubprocessEditor, { props: { modelValue: config, fields, parentDefinitionId, disabled: false }, global: { plugins: [createPinia()] } });
    try {
      await flushPromises();
      expect(wrapper.get('[data-testid="subprocess-reference-issue"]').text()).toContain({ cycle: '循环引用', limit: '8 层', rootOnly: '主流程' }[referenceIssue]);
      expect(wrapper.get('[data-testid="subprocess-save"]').attributes('disabled')).toBeDefined();
      wrapper.findAllComponents(ElSelect).find(item => item.props('modelValue') === version)!.vm.$emit('update:modelValue', other);
      await flushPromises();
      expect(getSubprocessAsset).toHaveBeenLastCalledWith(other, expect.any(AbortSignal), parentDefinitionId);
      expect(wrapper.find('[data-testid="subprocess-reference-issue"]').exists()).toBe(false);
      const save = wrapper.get('[data-testid="subprocess-save"]');
      expect(save.attributes('disabled')).toBeUndefined();
      await save.trigger('click');
      expect(wrapper.emitted('save')?.[0]?.[0]).toMatchObject({ subprocessPolicy: { definitionVersionId: other } });
    } finally { wrapper.unmount(); }
  });
  it('父流程切换后取消旧引用校验，忽略迟到的合法结果', async () => {
    let finish!: (asset: typeof child) => void;
    vi.mocked(getSubprocessAsset).mockImplementationOnce(() => new Promise(done => { finish = done; }));
    const wrapper = mount(WorkflowSubprocessEditor, { props: { modelValue: config, fields, disabled: false }, global: { plugins: [createPinia()] } });
    try {
      await flushPromises();
      const signal = vi.mocked(getSubprocessAsset).mock.calls[0][1];
      await wrapper.setProps({ parentDefinitionId: definition });
      await flushPromises();
      expect(signal?.aborted).toBe(true);
      finish(child);
      await flushPromises();
      expect(wrapper.get('[data-testid="subprocess-save"]').attributes('disabled')).toBeDefined();
      expect(wrapper.find('[data-testid="subprocess-reference-issue"]').exists()).toBe(true);
    } finally { wrapper.unmount(); }
  });
  it('异名明细列必须映射到同类型来源，保存后回显双向配置', async () => {
    const table = (fieldKey: string, columnKey: string): WorkflowFormField => ({ fieldKey, fieldTypeKey: 'subtable', required: false,
      constraints: { maxRows: 4, columns: [{ columnKey, fieldTypeKey: 'text', required: true, constraints: {} }] } });
    vi.mocked(getSubprocessAsset).mockResolvedValue({ ...child, fields: [table('details', 'subject')] });
    const initial = { subprocessPolicy: { definitionVersionId: version, inputFields: { details: 'rows' }, outputFields: { rows: 'details' } },
      fieldPolicies: { rows: 'editable' } };
    const wrapper = mount(WorkflowSubprocessEditor, { props: { modelValue: initial, fields: [table('rows', 'label')], disabled: false }, global: { plugins: [createPinia()] } });
    try {
      await flushPromises();
      const save = wrapper.get('[data-testid="subprocess-save"]');
      expect(save.attributes('disabled')).toBeDefined();
      const select = (id: string) => wrapper.findAllComponents(ElSelect).find(item => item.attributes('data-testid') === id)!;
      select('subprocess-input-column-details-subject').vm.$emit('update:modelValue', 'label');
      select('subprocess-output-column-rows-label').vm.$emit('update:modelValue', 'subject');
      await flushPromises();
      await save.trigger('click');
      const expected = { ...initial, subprocessPolicy: { ...initial.subprocessPolicy, inputColumns: { details: { subject: 'label' } }, outputColumns: { rows: { label: 'subject' } } } };
      expect(wrapper.emitted('save')?.[0]?.[0]).toEqual(expected);
      await wrapper.setProps({ modelValue: expected });
      await flushPromises();
      expect(select('subprocess-input-column-details-subject').props('modelValue')).toBe('label');
      expect(select('subprocess-output-column-rows-label').props('modelValue')).toBe('subject');
    } finally { wrapper.unmount(); }
  });
  it('读取真实版本并保存明确映射，禁用时不可提交', async () => {
    const wrapper = mount(WorkflowSubprocessEditor, { props: { modelValue: config, fields, disabled: false }, global: { plugins: [createPinia()] } });
    try { await flushPromises(); await wrapper.get('[data-testid="subprocess-save"]').trigger('click'); expect(wrapper.emitted('save')?.[0]?.[0]).toEqual(config);
      await wrapper.setProps({ disabled: true }); expect(wrapper.get('[data-testid="subprocess-save"]').attributes('disabled')).toBeDefined();
    } finally { wrapper.unmount(); }
  });
  it('真实选择并行集合后保存明确门槛及归约，切回单项移除多实例策略', async () => {
    const wrapper = mount(WorkflowSubprocessEditor, { props: { modelValue: config, fields, disabled: false }, global: { plugins: [createPinia()] } });
    try {
      await flushPromises();
      wrapper.findAllComponents(ElSelect).find(select => select.attributes('data-testid') === 'subprocess-multi-mode')!.vm.$emit('update:modelValue', 'parallel');
      await flushPromises(); expect(wrapper.get('[data-testid="subprocess-save"]').attributes('disabled')).toBeUndefined();
      await wrapper.get('[data-testid="subprocess-save"]').trigger('click');
      expect(wrapper.emitted('save')?.at(-1)?.[0]).toEqual({ ...config, multiInstancePolicy: { modeKey: 'parallel', source: { kindKey: 'fixed_count', count: 2 }, requiredPercentage: 100, emptyModeKey: 'reject', outputReducers: { result: 'first' } } });
      wrapper.findAllComponents(ElSelect).find(select => select.attributes('data-testid') === 'subprocess-multi-mode')!.vm.$emit('update:modelValue', 'single');
      await flushPromises(); await wrapper.get('[data-testid="subprocess-save"]').trigger('click'); expect(wrapper.emitted('save')?.at(-1)?.[0]).toEqual(config);
    } finally { wrapper.unmount(); }
  });
  it('无法读取资产或定义已停用时拒绝保存', async () => {
    vi.mocked(getSubprocessAsset).mockRejectedValueOnce(new Error('denied'));
    const wrapper = mount(WorkflowSubprocessEditor, { props: { modelValue: config, fields, disabled: false }, global: { plugins: [createPinia()] } });
    try { await flushPromises(); expect(wrapper.find('[role="alert"]').exists()).toBe(true); expect(wrapper.get('[data-testid="subprocess-save"]').attributes('disabled')).toBeDefined(); }
    finally { wrapper.unmount(); }
    vi.mocked(listSubprocessDefinitions).mockResolvedValueOnce([]);
    const missing = mount(WorkflowSubprocessEditor, { props: { modelValue: config, fields, disabled: false }, global: { plugins: [createPinia()] } });
    try { await flushPromises(); expect(missing.get('[data-testid="subprocess-save"]').attributes('disabled')).toBeDefined(); } finally { missing.unmount(); }
  });
  it('身份切换使迟到的子资产失效', async () => {
    let resolve!: (value: Awaited<ReturnType<typeof getSubprocessAsset>>) => void;
    vi.mocked(getSubprocessAsset).mockImplementationOnce(() => new Promise(done => { resolve = done; }));
    const pinia = createPinia(); const wrapper = mount(WorkflowSubprocessEditor, { props: { modelValue: config, fields, disabled: false }, global: { plugins: [pinia] } });
    try { await flushPromises(); const session = useSessionStore(pinia); session.switching = true; await flushPromises(); resolve(child); await flushPromises();
      expect(wrapper.get('[data-testid="subprocess-save"]').attributes('disabled')).toBeDefined();
      vi.mocked(listSubprocessDefinitions).mockResolvedValueOnce([]); session.switching = false; await flushPromises();
      expect(wrapper.get('[data-testid="subprocess-save"]').attributes('disabled')).toBeDefined();
    } finally { wrapper.unmount(); }
  });
  it('身份切换后迟到的定义目录不能重新出现', async () => {
    let resolve!: (value: Awaited<ReturnType<typeof listSubprocessDefinitions>>) => void;
    vi.mocked(listSubprocessDefinitions).mockImplementationOnce(() => new Promise(done => { resolve = done; }));
    const pinia = createPinia(); const wrapper = mount(WorkflowSubprocessEditor, { props: { fields, disabled: false }, global: { plugins: [pinia] } });
    try { const session = useSessionStore(pinia); session.switching = true; await flushPromises();
      resolve([{ id: definition, definitionKey: 'old-host' } as Awaited<ReturnType<typeof listSubprocessDefinitions>>[number]]); await flushPromises();
      expect(wrapper.findAllComponents(ElOption)).toHaveLength(0);
    } finally { wrapper.unmount(); }
  });
  it('真实子流程节点打开专用抽屉并保存回树', async () => {
    const tree = { id: 'start', type: 0, childNode: { id: 'child', type: 9, ...config, childNode: null } };
    const definitionId = '33333333-3333-4333-8333-333333333333';
    const wrapper = mount(WorkflowVue3Designer, { props: { modelValue: tree, definitionId, gatewayFields: fields, disabled: false, enabledNodeTypes: ['start', 'process.subprocess', 'end'] }, global: { plugins: [createPinia()] } });
    try { await flushPromises(); const node = wrapper.findAll('.node-wrap-box').find(item => item.text().includes(version)); expect(node).toBeDefined();
      await node!.trigger('click'); await flushPromises(); const editor = wrapper.findComponent(WorkflowSubprocessEditor); expect(editor.exists()).toBe(true);
      expect(getSubprocessAsset).toHaveBeenCalledWith(version, expect.any(AbortSignal), definitionId);
      editor.findAllComponents(ElSelect).find(select => select.props('modelValue') === 'answer')!.vm.$emit('update:modelValue', 'subject'); await flushPromises();
      expect(editor.get('[data-testid="subprocess-save"]').attributes('disabled'), editor.text()).toBeUndefined();
      await editor.get('[data-testid="subprocess-save"]').trigger('click'); await flushPromises();
      expect(editor.emitted('save')).toHaveLength(1);
      expect(wrapper.emitted('validation-error')).toBeUndefined();
      expect(wrapper.emitted('update:modelValue')).toBeDefined();
      const saved = wrapper.emitted('update:modelValue')?.at(-1)?.[0] as typeof tree;
      expect(saved.childNode.subprocessPolicy.outputFields).toEqual({ result: 'subject' });
    } finally { wrapper.unmount(); }
  });
});
