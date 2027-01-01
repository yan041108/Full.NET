import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { ElSelect } from 'element-plus';
import type { WorkflowFormField } from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import WorkflowConnectorCatalog from './WorkflowConnectorCatalog.vue';
import WorkflowConnectorEditor from './WorkflowConnectorEditor.vue';
import WorkflowVue3Designer from './WorkflowVue3Designer.vue';
import { listWorkflowConnectors } from '../api/workflow-connectors';
vi.mock('../api/workflow-connectors', () => ({ listWorkflowConnectors: vi.fn() }));
const configuration = { fieldPolicies: { title: 'readOnly', count: 'editable' }, connectorPolicy: { connectorKey: 'credit.check', connectorVersion: 1, inputFields: { subject: 'title' }, outputFields: { count: 'score' } } };
const fields: WorkflowFormField[] = [{ fieldKey: 'title', fieldTypeKey: 'text', required: true, constraints: {} }, { fieldKey: 'count', fieldTypeKey: 'integer', required: false, constraints: {} }];
beforeEach(() => { vi.clearAllMocks(); vi.mocked(listWorkflowConnectors).mockResolvedValue({ items: [{ connectorKey: 'credit.check', connectorVersion: 1, supportsIdempotency: true, allowNewBindings: true, timeoutSeconds: 10, maximumAttempts: 3,
  inputParameters: [{ parameterKey: 'subject', fieldTypeKey: 'text', required: true, constraints: {} }], outputParameters: [{ parameterKey: 'score', fieldTypeKey: 'integer', required: true, constraints: {} }] }] }); });
describe('连接器配置抽屉', () => {
  it('停止新绑定后禁止保存旧版本，切换到可用版本必须重新选择字段', async () => {
    const entry = (await listWorkflowConnectors()).items[0]!;
    vi.mocked(listWorkflowConnectors).mockResolvedValueOnce({ items: [{ ...entry, allowNewBindings: false }, { ...entry, connectorVersion: 2 }] });
    const wrapper = mount(WorkflowConnectorEditor, { props: { modelValue: configuration, fields, disabled: false }, global: { plugins: [createPinia()] } });
    try {
      await flushPromises();
      expect(wrapper.get('[data-testid="connector-save"]').attributes('disabled')).toBeDefined();
      wrapper.findAllComponents(ElSelect)[0]!.vm.$emit('update:modelValue', 'credit.check@2');
      await flushPromises();
      expect(wrapper.get('[data-testid="connector-save"]').attributes('disabled')).toBeDefined();
      wrapper.findAllComponents(ElSelect)[1]!.vm.$emit('update:modelValue', 'title');
      await flushPromises();
      await wrapper.get('[data-testid="connector-save"]').trigger('click');
      expect(wrapper.emitted('save')?.[0]?.[0]).toEqual({ fieldPolicies: { title: 'readOnly' }, connectorPolicy: {
        connectorKey: 'credit.check', connectorVersion: 2, inputFields: { subject: 'title' }, outputFields: {} } });
    } finally { wrapper.unmount(); }
  });
  it('固定值与字段来源互斥，重开保留固定值并允许切回字段', async () => {
    const wrapper = mount(WorkflowConnectorEditor, { props: { modelValue: configuration, fields, disabled: false }, global: { plugins: [createPinia()] } });
    try {
      await flushPromises();
      const toggle = () => wrapper.get('[data-testid="connector-fixed-subject"] input');
      await toggle().setValue(true);
      const save = wrapper.get('[data-testid="connector-save"]');
      expect(save.attributes('disabled')).toBeDefined();
      await wrapper.get('input[data-testid="connector-literal-subject"]').setValue('approved');
      await save.trigger('click');
      const changed = wrapper.emitted('save')?.[0]?.[0];
      expect(changed).toMatchObject({ connectorPolicy: { inputConstants: { subject: 'approved' } } });
      expect(changed).not.toHaveProperty('connectorPolicy.inputFields.subject');
      await wrapper.setProps({ modelValue: changed });
      await toggle().setValue(false);
      expect(save.attributes('disabled')).toBeDefined();
      wrapper.findAllComponents(ElSelect)[1]!.vm.$emit('update:modelValue', 'title');
      await flushPromises();
      await save.trigger('click');
      expect(wrapper.emitted('save')?.[1]?.[0]).toEqual(configuration);
    } finally { wrapper.unmount(); }
  });
  it('节点超时不能超出版本上限，业务码去重且字段必须来自整数返回参数', async () => {
    const withPolicy = (extra: Record<string, unknown>) => ({ ...configuration, connectorPolicy: { ...configuration.connectorPolicy,
      timeoutSeconds: 5, codePath: 'score', acceptedCodes: [0, 200], ...extra } });
    const wrapper = mount(WorkflowConnectorEditor, { props: { modelValue: withPolicy({}), fields, disabled: false }, global: { plugins: [createPinia()] } });
    try {
      await flushPromises();
      const save = wrapper.get('[data-testid="connector-save"]');
      await save.trigger('click');
      expect(wrapper.emitted('save')?.[0]?.[0]).toEqual(withPolicy({}));
      await wrapper.get('[data-testid="connector-ignored-codes"]').setValue('409, 410');
      await save.trigger('click');
      expect(wrapper.emitted('save')?.[1]?.[0]).toEqual(withPolicy({ ignoredCodes: [409, 410] }));
      await wrapper.get('[data-testid="connector-terminate-codes"]').setValue('409');
      expect(save.attributes('disabled')).toBeDefined();
      await wrapper.get('[data-testid="connector-terminate-codes"]').setValue('451');
      await save.trigger('click');
      expect(wrapper.emitted('save')?.[2]?.[0]).toEqual(withPolicy({ ignoredCodes: [409, 410], terminateCodes: [451] }));
      await wrapper.setProps({ asynchronous: true });
      expect(wrapper.find('[data-testid="connector-terminate-codes"]').exists()).toBe(false);
      expect(save.attributes('disabled')).toBeDefined();
      await wrapper.setProps({ asynchronous: false });
      await wrapper.get('[data-testid="connector-ignored-codes"]').setValue('200');
      expect(save.attributes('disabled')).toBeDefined();
      await wrapper.get('[data-testid="connector-ignored-codes"]').setValue('');
      await wrapper.get('[data-testid="connector-codes"]').setValue('0, 0');
      expect(save.attributes('disabled')).toBeDefined();
      await wrapper.setProps({ modelValue: withPolicy({ timeoutSeconds: 11 }) });
      expect(save.attributes('disabled')).toBeDefined();
      await wrapper.setProps({ modelValue: withPolicy({ codePath: 'absent' }) });
      expect(save.attributes('disabled')).toBeDefined();
    } finally { wrapper.unmount(); }
  });
  it('更换身份后不会接纳旧目录响应', async () => {
    const original = await listWorkflowConnectors();
    let finish!: (catalog: typeof original) => void;
    vi.mocked(listWorkflowConnectors).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    const pinia = createPinia();
    const wrapper = mount(WorkflowConnectorEditor, { props: { modelValue: configuration, fields, disabled: false }, global: { plugins: [pinia] } });
    try {
      useSessionStore(pinia).switching = true;
      finish(original); await flushPromises();
      expect(wrapper.get('[data-testid="connector-save"]').attributes('disabled')).toBeDefined();
      expect(wrapper.findAllComponents(ElSelect)).toHaveLength(1);
    } finally { wrapper.unmount(); }
  });
  it('目录按参数和发布状态筛选，关闭后不保留旧作用域数据', async () => {
    const pinia = createPinia();
    const session = useSessionStore(pinia);
    const access = vi.spyOn(session, 'can').mockReturnValue(true);
    const wrapper = mount(WorkflowConnectorCatalog, { props: { disabled: false }, global: { plugins: [pinia] } });
    try {
      await wrapper.get('[data-testid="workflow-connector-directory"]').trigger('click'); await flushPromises();
      const drawer = wrapper.getComponent({ name: 'ElDrawer' });
      expect(drawer.text()).toContain('credit.check');
      drawer.getComponent({ name: 'ElInput' }).vm.$emit('update:modelValue', 'SCORE'); await flushPromises();
      expect(drawer.findAll('details')).toHaveLength(1);
      drawer.getComponent(ElSelect).vm.$emit('update:modelValue', 'retired'); await flushPromises();
      expect(drawer.findAll('details')).toHaveLength(0);
      session.switching = true; await flushPromises();
      expect(drawer.props('modelValue')).toBe(false);
    } finally { access.mockRestore(); wrapper.unmount(); }
  });
  it('从当前作用域目录回显版本并保存精确映射', async () => {
    const wrapper = mount(WorkflowConnectorEditor, { props: { modelValue: configuration, fields, disabled: false }, global: { plugins: [createPinia()] } });
    try { await flushPromises(); expect(wrapper.get('[data-testid="connector-save"]').attributes('disabled')).toBeUndefined();
      await wrapper.get('[data-testid="connector-save"]').trigger('click'); expect(wrapper.emitted('save')?.[0]?.[0]).toEqual(configuration);
      const selects = wrapper.findAllComponents(ElSelect); selects[1]!.vm.$emit('update:modelValue', 'count'); await flushPromises();
      expect(wrapper.get('[data-testid="connector-save"]').attributes('disabled')).toBeDefined();
    } finally { wrapper.unmount(); }
  });
  it('目录读取失败、版本失效或只读时阻止保存', async () => {
    vi.mocked(listWorkflowConnectors).mockRejectedValueOnce(new Error('unavailable'));
    const wrapper = mount(WorkflowConnectorEditor, { props: { modelValue: configuration, fields, disabled: false }, global: { plugins: [createPinia()] } });
    try { await flushPromises(); expect(wrapper.get('[data-testid="connector-save"]').attributes('disabled')).toBeDefined();
      expect(wrapper.find('[role="alert"]').exists()).toBe(true);
      await wrapper.setProps({ disabled: true }); expect(wrapper.get('[data-testid="connector-save"]').attributes('disabled')).toBeDefined();
    } finally { wrapper.unmount(); }
  });
  it('接通真实节点抽屉，保存后移除已失效的服务器绑定摘要', async () => {
    const modelValue = { id: 'start', type: 0, workflowKindKey: 'automation', childNode: { id: 'call', type: 6, ...configuration, boundConnectorHash: 'a'.repeat(64), childNode: null } };
    const wrapper = mount(WorkflowVue3Designer, { props: { modelValue, gatewayFields: fields, disabled: false, enabledNodeTypes: ['integration.trigger'] }, global: { plugins: [createPinia()] } });
    try { await flushPromises(); await wrapper.findAll('.node-wrap-box').at(1)!.trigger('click'); await flushPromises();
      expect(wrapper.findComponent(WorkflowConnectorEditor).exists()).toBe(true);
      wrapper.findComponent(WorkflowConnectorEditor).vm.$emit('save', configuration); await flushPromises();
      expect(wrapper.emitted('validation-error')).toBeUndefined();
      const saved = wrapper.emitted('update:modelValue')?.at(-1)?.[0] as typeof modelValue;
      expect(saved.childNode.connectorPolicy).toEqual(configuration.connectorPolicy); expect(saved.childNode).not.toHaveProperty('boundConnectorHash');
    } finally { wrapper.unmount(); }
  });
});
