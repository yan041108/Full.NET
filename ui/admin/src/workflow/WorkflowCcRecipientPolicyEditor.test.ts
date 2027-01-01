import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { ElOption, ElPagination, ElSelect } from 'element-plus';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { useSessionStore } from '../auth/session';
import { listWorkflowRecipientCandidates } from '../api/workflow-definitions';
import WorkflowConditionEditor from './WorkflowConditionEditor.vue';
import { readWorkflowCondition, projectWorkflowCondition } from './workflow-conditions';
import { readInitiatorScope, readStartAccess } from './workflow-vue3-adapter';
import WorkflowCcRecipientPolicyEditor from './WorkflowCcRecipientPolicyEditor.vue';
import { fromWorkflowVue3Tree, readCcRecipientPolicy, toWorkflowVue3Tree } from './workflow-vue3-adapter';
vi.mock('../api/workflow-definitions', () => ({ listWorkflowRecipientCandidates: vi.fn(), listWorkflowRoleCandidates: vi.fn(), listWorkflowOrganizationUnitCandidates: vi.fn(), listWorkflowPositionCandidates: vi.fn() }));
const first = '01912345-6789-7abc-8def-0123456789ab'; const second = '01912345-6789-7abc-8def-0123456789ac';
const candidate = { id: first, username: 'first', displayName: 'First' };
beforeEach(() => { vi.clearAllMocks(); vi.mocked(listWorkflowRecipientCandidates).mockResolvedValue({ items: [candidate], page: 1, pageSize: 20, total: 21 }); });
describe('发起人条件', () => {
  it('仅网关支持发起人范围，组合叶子拒绝用户提交的匹配结果和表单人员', () => {
    const initiatorScope = { sources: [{ resolverKindKey: 'specified_users', userIds: [first] },
      { resolverKindKey: 'position_members', positionIds: [second] }, { resolverKindKey: 'organization_unit_members', unitId: first },
      { resolverKindKey: 'role_members', roleIds: [second] }] };
    const leader = { sources: [{ resolverKindKey: 'initiator_primary_unit_leader' }] };
    expect(readInitiatorScope(leader)).toEqual(leader);
    expect(() => readStartAccess(leader)).toThrow();
    const leaf = { operator: 'notIn', initiatorScope };
    const group = { operator: 'or', conditions: [leaf, { fieldKey: 'amount', operator: 'isEmpty' }] };
    expect(projectWorkflowCondition(leaf)).toEqual({ condition: leaf });
    expect(readWorkflowCondition(group, 0, readStartAccess)).toEqual(group);
    expect(() => readWorkflowCondition(group)).toThrow();
    for (const bad of [{ ...leaf, matched: true }, { ...leaf, fieldKey: 'user' }, { ...leaf, operator: 'equals' },
      { ...leaf, initiatorScope: { sources: [{ resolverKindKey: 'form_users', fieldKey: 'users' }] } }])
      expect(() => readWorkflowCondition(bad, 0, readStartAccess)).toThrow();
  });

  it('宿主账号切入有效租户可选择部门，租户范围失配后立即清空候选', async () => {
    const pinia = createPinia(); setActivePinia(pinia);
    const session = useSessionStore();
    session.state = 'authenticated';
    session.currentUser = { id: first, username: 'first', displayName: 'First', tenantId: second, scope: 'tenant:' + second.replaceAll('-', ''),
      actorScope: 'host', isSuperAdministrator: false, passwordChangeRequired: false, permissions: ['workflow.definitions.update'],
      sessionId: first, preferredLocale: 'zh-CN', profileVersion: 1 };
    const wrapper = mount(WorkflowCcRecipientPolicyEditor, { props: { startAccess: true, conditionScope: true,
      modelValue: { sources: [{ resolverKindKey: 'specified_users', userIds: [first] }] }, fields: [], previousNodes: [], disabled: false },
      global: { plugins: [pinia] } });
    await flushPromises();
    const unit = wrapper.findAllComponents(ElOption).find(option => option.props('value') === 'organization_unit_members');
    expect(unit?.props('disabled')).toBe(false);
    session.currentUser = { ...session.currentUser, scope: 'host' };
    await flushPromises();
    expect(wrapper.find('.cc-policy').exists()).toBe(false);
    expect(wrapper.emitted('save')).toBeUndefined();
    wrapper.unmount();
  });

  it('编辑人员范围同步外层，清空后不能继续使用旧范围', async () => {
    const wrapper = mount(WorkflowConditionEditor, { props: { fields: [], allowInitiator: true,
      modelValue: { operator: 'notIn', initiatorScope: { sources: [{ resolverKindKey: 'specified_users', userIds: [first] }] } } },
      global: { plugins: [createPinia()] } });
    await flushPromises();
    const editor = wrapper.getComponent(WorkflowCcRecipientPolicyEditor);
    expect(editor.find('[data-testid="workflow-cc-policy-save"]').exists()).toBe(false);
    const picker = editor.findAllComponents(ElSelect)[1]!;
    picker.vm.$emit('update:modelValue', [second]); await flushPromises();
    expect(wrapper.emitted('update:modelValue')?.at(-1)?.[0]).toEqual({ operator: 'notIn',
      initiatorScope: { sources: [{ resolverKindKey: 'specified_users', userIds: [second] }] } });
    picker.vm.$emit('update:modelValue', []); await flushPromises();
    expect(() => readWorkflowCondition(wrapper.emitted('update:modelValue')?.at(-1)?.[0], 0, readStartAccess)).toThrow();
    wrapper.unmount();
  });
});

describe('动态抄送收件来源', () => {
  it('标签按名称往返，拒绝越权附加字段、错误标签和用作发起权限', () => {
    const source = { resolverKindKey: 'tag_members', tagName: '审查组-A_1' };
    const recipientPolicy = { sources: [source] };
    const tree = { id: 'start', type: 0, workflowKindKey: 'automation', childNode: { id: 'cc', type: 2, recipientPolicy, childNode: null } };
    expect(toWorkflowVue3Tree(fromWorkflowVue3Tree(tree))).toMatchObject(tree);
    expect(() => readStartAccess(recipientPolicy)).toThrow();
    for (const tagName of ['', ' QA', 'a'.repeat(33), 'a,b', 'qa%', null, 1])
      expect(() => readCcRecipientPolicy({ sources: [{ ...source, tagName }] })).toThrow();
    expect(() => readCcRecipientPolicy({ sources: [{ ...source, tenantId: first }] })).toThrow();
  });
  it('策略往返保留且拒绝混用静态名单和人工无人策略', () => {
    const recipientPolicy = { sources: [{ resolverKindKey: 'flow_administrators' }] };
    const tree = { id: 'start', type: 0, workflowKindKey: 'automation', administratorUserIds: [first], childNode: { id: 'cc', type: 2, recipientPolicy, childNode: null } };
    expect(toWorkflowVue3Tree(fromWorkflowVue3Tree(tree))).toMatchObject(tree);
    expect(() => fromWorkflowVue3Tree({ ...tree, childNode: { ...tree.childNode, recipientUserIds: [first] } })).toThrow();
    expect(() => readCcRecipientPolicy({ ...recipientPolicy, handling: { whenEmpty: { actionKey: 'auto_pass' } } })).toThrow();
    expect(() => readCcRecipientPolicy({ sources: [{ resolverKindKey: 'initiator', tenantId: second }] })).toThrow();
  });
  it('参与人只引用前序活动，禁止自带人员名单或用于发起范围', async () => {
    const source = { resolverKindKey: 'previous_node_participants', nodeKey: 'task' };
    const policy = { sources: [source] };
    expect(() => readCcRecipientPolicy({ sources: [{ ...source, userIds: [first] }] })).toThrow();
    expect(() => readStartAccess(policy)).toThrow();
    const wrapper = mount(WorkflowCcRecipientPolicyEditor, { props: {
      modelValue: policy, fields: [], previousNodes: [{ key: 'task', label: '已完成的办理' }], disabled: false
    }, global: { plugins: [createPinia()] } });
    try {
      await wrapper.get('[data-testid="workflow-cc-policy-save"]').trigger('click');
      expect(wrapper.emitted('save')?.[0]).toEqual([policy]);
    } finally { wrapper.unmount(); }
  });
  it('真实分页保留屏外选择并保存完整来源', async () => {
    const pinia = createPinia(); vi.mocked(listWorkflowRecipientCandidates).mockResolvedValueOnce({ items: [candidate], page: 1, pageSize: 20, total: 21 })
      .mockResolvedValueOnce({ items: [{ id: second, username: 'second', displayName: 'Second' }], page: 2, pageSize: 20, total: 21 });
    const wrapper = mount(WorkflowCcRecipientPolicyEditor, { props: { modelValue: { sources: [{ resolverKindKey: 'specified_users', userIds: [first] }] }, fields: [], previousNodes: [], disabled: false }, global: { plugins: [pinia] } });
    await flushPromises(); wrapper.findComponent(ElPagination).vm.$emit('current-change', 2); await flushPromises();
    expect(listWorkflowRecipientCandidates).toHaveBeenLastCalledWith(2, 20, expect.any(AbortSignal));
    const picker = wrapper.findAllComponents(ElSelect)[1]!; expect(picker.props('modelValue')).toEqual([first]);
    picker.vm.$emit('update:modelValue', [first, second]); await flushPromises(); await wrapper.get('[data-testid="workflow-cc-policy-save"]').trigger('click');
    expect(wrapper.emitted('save')?.[0]).toEqual([{ sources: [{ resolverKindKey: 'specified_users', userIds: [first, second] }] }]); wrapper.unmount();
  });
  it('不存在的前序绑定不能保存，身份变化丢弃旧候选响应', async () => {
    const pinia = createPinia(); setActivePinia(pinia); const session = useSessionStore();
    session.currentUser = { id: first, username: 'first', displayName: 'First', tenantId: null, scope: 'host', actorScope: 'host', isSuperAdministrator: false,
      passwordChangeRequired: false, permissions: ['workflow.definitions.update'], sessionId: first, preferredLocale: 'zh-CN', profileVersion: 1 };
    const invalid = mount(WorkflowCcRecipientPolicyEditor, { props: { modelValue: { sources: [{ resolverKindKey: 'previous_node_actors', nodeKey: 'missing' }] }, fields: [], previousNodes: [], disabled: false }, global: { plugins: [pinia] } });
    await invalid.get('[data-testid="workflow-cc-policy-save"]').trigger('click'); expect(invalid.emitted('save')).toBeUndefined(); invalid.unmount();
    let resolve!: (value: Awaited<ReturnType<typeof listWorkflowRecipientCandidates>>) => void;
    vi.mocked(listWorkflowRecipientCandidates).mockImplementationOnce(() => new Promise(done => { resolve = done; }));
    const wrapper = mount(WorkflowCcRecipientPolicyEditor, { props: { modelValue: { sources: [{ resolverKindKey: 'specified_users', userIds: [first] }] }, fields: [], previousNodes: [], disabled: false }, global: { plugins: [pinia] } });
    session.currentUser = { ...session.currentUser, tenantId: second }; resolve({ items: [candidate], page: 1, pageSize: 20, total: 1 }); await flushPromises();
    expect(wrapper.emitted('cancel')).toHaveLength(1); expect(wrapper.find('[data-testid="workflow-cc-policy-save"]').exists()).toBe(false); wrapper.unmount();
  });
});
