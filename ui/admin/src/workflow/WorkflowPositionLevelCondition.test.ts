import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { ElButton, ElPagination, ElSelect } from 'element-plus';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { useSessionStore } from '../auth/session';
import { listOrganizationPositionLevels } from '../api/org-position-levels';
import WorkflowPositionLevelCondition from './WorkflowPositionLevelCondition.vue';
import { projectWorkflowCondition, readLevelRule, readWorkflowCondition } from './workflow-conditions';
import { readInitiatorScope } from './workflow-vue3-adapter';

vi.mock('../api/org-position-levels', () => ({ listOrganizationPositionLevels: vi.fn() }));
const low = '01912345-6789-7abc-8def-0123456789ab';
const mid = '01912345-6789-7abc-8def-0123456789ac';
const high = '01912345-6789-7abc-8def-0123456789ad';
const levelIds = [low, mid, high];
const range = { levelIds, boundaryId: low, upperId: high, includeLower: false, includeUpper: false };
const row = (id: string, isActive = true) => ({ id, name: '名称' + id, code: 'grade', displayOrder: 1, isActive, version: 1,
  createdAtUtc: '2026-09-20T00:00:00Z', updatedAtUtc: null });
function setup() {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.state = 'authenticated';
  session.currentUser = { id: low, username: 'actor', displayName: 'Actor', tenantId: mid, scope: 'tenant:' + mid.replaceAll('-', ''), actorScope: 'host',
    isSuperAdministrator: false, passwordChangeRequired: false, permissions: ['organization.position_levels.read'],
    sessionId: high, preferredLocale: 'zh-CN', profileVersion: 1 };
  const wrapper = mount(WorkflowPositionLevelCondition, { props: { rule: range, operator: 'between' }, global: { plugins: [pinia] } });
  return { session, wrapper };
}
beforeEach(() => vi.resetAllMocks());

describe('主岗位职级判断', () => {
  it('职称顺序仅用于网关，拒绝未列出的边界、重复值与多余身份', () => {
    const titles = ['助理工程师', '工程师', '高级工程师'];
    const rule = { titles, boundary: titles[0], upper: titles[2], includeLower: false, includeUpper: false };
    const leaf = { operator: 'between', initiatorTitle: rule };
    expect(readWorkflowCondition(leaf, 0, readInitiatorScope)).toEqual(leaf);
    expect(projectWorkflowCondition(readWorkflowCondition(leaf, 0, readInitiatorScope))).toEqual({ condition: leaf });
    expect(() => readWorkflowCondition(leaf)).toThrow();
    for (const patch of [{ boundary: '讲师' }, { upper: titles[1] }, { titles: [titles[0], ...titles] },
      { titles: [...titles, ' 违规'] }, { titles: [...titles, 'x'.repeat(33)] }, { userId: low }]) {
      expect(() => readWorkflowCondition({ ...leaf, initiatorTitle: { ...rule, ...patch } }, 0, readInitiatorScope)).toThrow();
    }
    expect(() => readWorkflowCondition({ operator: 'greaterThan', initiatorTitle: { titles, boundary: titles[2] } }, 0, readInitiatorScope)).toThrow();
  });

  it('允许网关组合并保留顺序，其他表达式不接受人员职级', () => {
    const leaf = { operator: 'between', initiatorLevel: range };
    const group = { operator: 'and', conditions: [leaf, { operator: 'isEmpty', fieldKey: 'note' }] };
    expect(readWorkflowCondition(group, 0, readInitiatorScope)).toEqual(group);
    expect(projectWorkflowCondition(leaf)).toEqual({ condition: leaf });
    expect(() => readWorkflowCondition(group)).toThrow();
    expect(() => readWorkflowCondition({ ...leaf, fieldKey: 'note' }, 0, readInitiatorScope)).toThrow();
  });

  it('拒绝重复标识、空区间、失效边界、扩展参数和无解比较', () => {
    for (const candidate of [{ ...range, upperId: mid }, { ...range, boundaryId: high },
      { ...range, levelIds: [low, mid, low.toUpperCase(), high] }, { ...range, upperId: 'x' },
      { ...range, levelIds: [mid, high] }, { ...range, displayOrder: 0 }])
      expect(() => readLevelRule('between', candidate)).toThrow();
    expect(() => readLevelRule('greaterThan', { levelIds, boundaryId: high })).toThrow();
    expect(() => readLevelRule('lessThan', { levelIds, boundaryId: low })).toThrow();
    expect(readLevelRule('equals', { levelIds: [low], boundaryId: low }).boundaryId).toBe(low);
  });

  it('排序保留上下限所选标识，删除边界时清空并要求重新指定', async () => {
    vi.mocked(listOrganizationPositionLevels).mockResolvedValue({ items: levelIds.map(id => row(id)), page: 1, pageSize: 50, total: 3 });
    const { wrapper } = setup();
    await flushPromises();
    const actions = wrapper.findAllComponents(ElButton);
    await actions[1]!.trigger('click');
    expect(wrapper.emitted('update')?.at(-1)?.[0]).toEqual({ operator: 'between', initiatorLevel: { ...range, levelIds: [mid, low, high] } });
    await actions[2]!.trigger('click');
    expect(wrapper.emitted('update')?.at(-1)?.[0]).toEqual({ operator: 'between', initiatorLevel: { ...range, levelIds: [mid, high], boundaryId: '' } });
    wrapper.findComponent(ElSelect).vm.$emit('update:modelValue', 'equals');
    expect(wrapper.emitted('update')?.at(-1)?.[0]).toEqual({ operator: 'equals', initiatorLevel: { levelIds, boundaryId: low } });
    wrapper.unmount();
  });

  it('换租户后拒绝接收上一页候选和回显旧名称', async () => {
    let finish!: (value: Awaited<ReturnType<typeof listOrganizationPositionLevels>>) => void;
    vi.mocked(listOrganizationPositionLevels).mockResolvedValueOnce({ items: [row(low)], page: 1, pageSize: 50, total: 51 })
      .mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    const { session, wrapper } = setup();
    await flushPromises();
    expect(wrapper.text()).toContain('名称' + low);
    wrapper.getComponent(ElPagination).vm.$emit('current-change', 2);
    session.currentUser = { ...session.currentUser!, tenantId: high };
    finish({ items: [row(high)], page: 2, pageSize: 50, total: 51 });
    await flushPromises();
    expect(wrapper.find('.level-editor').exists()).toBe(false);
    wrapper.unmount();
  });
});
