import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import SerialNumberRulesView from './SerialNumberRulesView.vue';
import { useSessionStore } from '../auth/session';
import {
  createSerialNumberRule,
  disableSerialNumberRule,
  enableSerialNumberRule,
  listSerialNumberRules,
  previewSerialNumber,
  previewSerialRuleUpdateApproval,
  submitSerialRuleUpdateApproval,
  previewSerialRuleDisableApproval,
  submitSerialRuleDisableApproval,
  updateSerialNumberRule
} from '../api/serial-number-rules';
import { createDataApprovalRequest } from '../api/data-approval-requests';
vi.mock('../api/data-approval-requests', () => ({ createDataApprovalRequest: vi.fn() }));
import { listDataApprovalScenarios } from '../api/data-approval-scenarios';

vi.mock('../api/serial-number-rules', () => ({
  createSerialNumberRule: vi.fn(),
  disableSerialNumberRule: vi.fn(),
  enableSerialNumberRule: vi.fn(),
  listSerialNumberRules: vi.fn(),
  previewSerialNumber: vi.fn(),
  previewSerialRuleUpdateApproval: vi.fn(),
  submitSerialRuleUpdateApproval: vi.fn(),
  previewSerialRuleDisableApproval: vi.fn(),
  submitSerialRuleDisableApproval: vi.fn(),
  updateSerialNumberRule: vi.fn()
}));

vi.mock('../api/data-approval-scenarios', () => ({
  listDataApprovalScenarios: vi.fn()
}));

const listMock = vi.mocked(listSerialNumberRules);
const rule = {
  id: '0198f36e-f7a7-7c52-9cbb-774e67411205',
  ruleKey: 'invoice.host',
  displayName: 'Invoice serial',
  description: null,
  scope: 1 as const,
  resetInterval: 1 as const,
  pattern: 'INV-{utc:yyyy}-{tenant}-{sequence:5}',
  minimumValue: 1,
  maximumValue: 99999,
  displayOrder: 10,
  isEnabled: true,
  createdAtUtc: '2026-07-30T08:00:00Z',
  createdByUserId: '0198f36e-f7a7-7c52-9cbb-774e67411204',
  updatedAtUtc: null,
  updatedByUserId: null,
  version: 1
};

function mountWithPermissions(permissions: string[]) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  session.state = 'authenticated';
  session.currentUser = {
    id: '019bc2b1-2a40-7cc3-8992-a80de51bf296',
    username: 'admin',
    displayName: '管理员',
    tenantId: null,
    actorScope: 'host',
    scope: 'host',
    isSuperAdministrator: false,
    passwordChangeRequired: false,
    permissions,
    sessionId: '019bc2b1-2a40-7cc3-8992-a80de51bf297',
    preferredLocale: 'zh-CN',
    profileVersion: 1
  };
  return mount(SerialNumberRulesView, { global: { plugins: [pinia] } });
}

describe('Vue 流水号规则页', () => {
  beforeEach(() => {
    listMock.mockReset().mockResolvedValue({
      items: [rule],
      page: 1,
      pageSize: 20,
      total: 1
    });
    vi.mocked(listDataApprovalScenarios).mockReset().mockResolvedValue([]);
    vi.mocked(createSerialNumberRule).mockReset();
    vi.mocked(updateSerialNumberRule).mockReset();
    vi.mocked(enableSerialNumberRule).mockReset();
    vi.mocked(disableSerialNumberRule).mockReset();
    vi.mocked(previewSerialNumber).mockReset();
    vi.mocked(previewSerialRuleUpdateApproval).mockReset();
    vi.mocked(submitSerialRuleUpdateApproval).mockReset();
    vi.mocked(previewSerialRuleDisableApproval).mockReset();
    vi.mocked(submitSerialRuleDisableApproval).mockReset();
  });

  it('启用审批绑定后使用原版本提交审批请求，不能直接启用', async () => {
    listMock.mockResolvedValue({ items: [{ ...rule, isEnabled: false }], page: 1, pageSize: 20, total: 1 });
    vi.mocked(listDataApprovalScenarios).mockResolvedValue([{ scenarioKey: 'serial_numbers.host_rule.enable',
      scopeKey: 'host', isRegistered: true, isEnabled: true, workflowDefinitionKey: 'enable',
      workflowDefinitionVersionId: '0198f36e-f7a7-7c52-9cbb-774e67411208', version: 1 }]);
    const wrapper = mountWithPermissions(['serial_numbers.rules.read', 'serial_numbers.rules.enable', 'data_approvals.requests.create']);
    try {
      await flushPromises();
      await wrapper.get('[data-testid="serial-rule-load"]').trigger('click');
      expect(wrapper.find('[data-testid="serial-rule-enable"]').exists()).toBe(false);
      await wrapper.get('[data-testid="serial-rule-submit-enable-approval"]').trigger('click');
      await flushPromises();
      await wrapper.get('[data-testid="serial-rule-enable-approval-confirm"]').trigger('click');
      expect(createDataApprovalRequest).toHaveBeenCalledWith({ scenarioKey: 'serial_numbers.host_rule.enable',
        targetEntityId: rule.id, proposedChangeJson: '{"version":1}', idempotencyKey: expect.any(String) });
      expect(enableSerialNumberRule).not.toHaveBeenCalled();
    } finally { wrapper.unmount(); }
  });

  it('禁用审批策略启用时显示提交禁用审批按钮而非直接禁用', async () => {
    vi.mocked(listDataApprovalScenarios).mockResolvedValue([{
      scenarioKey: 'serial_numbers.host_rule.disable',
      scopeKey: 'host',
      isRegistered: true,
      isEnabled: true,
      workflowDefinitionKey: 'serial-rule-disable',
      workflowDefinitionVersionId: '0198f36e-f7a7-7c52-9cbb-774e67411208',
      version: 1
    }]);
    const wrapper = mountWithPermissions([
      'serial_numbers.rules.read',
      'serial_numbers.rules.disable',
      'serial_numbers.rules.submit_disable_approval'
    ]);
    await flushPromises();
    await wrapper.get('[data-testid="serial-rule-load"]').trigger('click');
    expect(wrapper.find('[data-testid="serial-rule-disable"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="serial-rule-submit-disable-approval"]').exists()).toBe(true);
  });

  it('审批策略启用时显示提交审批按钮而非保存', async () => {
    vi.mocked(listDataApprovalScenarios).mockResolvedValue([{
      scenarioKey: 'serial_numbers.host_rule.update',
      scopeKey: 'host',
      isRegistered: true,
      isEnabled: true,
      workflowDefinitionKey: 'serial-rule-update',
      workflowDefinitionVersionId: '0198f36e-f7a7-7c52-9cbb-774e67411207',
      version: 1
    }]);
    const wrapper = mountWithPermissions([
      'serial_numbers.rules.read',
      'serial_numbers.rules.update',
      'serial_numbers.rules.submit_update_approval'
    ]);
    await flushPromises();
    await wrapper.get('[data-testid="serial-rule-load"]').trigger('click');
    expect(wrapper.find('[data-testid="serial-rule-save"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="serial-rule-submit-approval"]').exists()).toBe(true);
  });

  it('仅有 read 时不显示写入与预览操作', async () => {
    const wrapper = mountWithPermissions(['serial_numbers.rules.read']);
    await flushPromises();
    expect(wrapper.find('[data-testid="serial-rule-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="serial-rule-save"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="serial-rule-disable"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="serial-rule-preview"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="serial-rule-load"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="serial-rule-pattern-hint"]').exists()).toBe(false);
  });

  it('create-only 只显示创建按钮与边界提示', async () => {
    const wrapper = mountWithPermissions(['serial_numbers.rules.read', 'serial_numbers.rules.create']);
    await flushPromises();
    expect(wrapper.find('[data-testid="serial-rule-create"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="serial-rule-save"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="serial-rule-pattern-hint"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="serial-rule-reset-hint"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="serial-rule-range-hint"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="serial-rule-sequence-hint"]').exists()).toBe(true);
  });

  it('update-only 在选中规则后只显示保存按钮', async () => {
    const wrapper = mountWithPermissions(['serial_numbers.rules.read', 'serial_numbers.rules.update']);
    await flushPromises();
    await wrapper.get('[data-testid="serial-rule-load"]').trigger('click');
    expect(wrapper.find('[data-testid="serial-rule-save"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="serial-rule-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="serial-rule-disable"]').exists()).toBe(false);
  });

  it('disable-only 在选中规则后只显示禁用按钮', async () => {
    const wrapper = mountWithPermissions(['serial_numbers.rules.read', 'serial_numbers.rules.disable']);
    await flushPromises();
    await wrapper.get('[data-testid="serial-rule-load"]').trigger('click');
    expect(wrapper.find('[data-testid="serial-rule-disable"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="serial-rule-save"]').exists()).toBe(false);
  });

  it('preview-only 只显示预览按钮', async () => {
    const wrapper = mountWithPermissions(['serial_numbers.rules.read', 'serial_numbers.rules.preview']);
    await flushPromises();
    expect(wrapper.find('[data-testid="serial-rule-preview"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="serial-rule-create"]').exists()).toBe(false);
  });

  it('预览时间提供稳定容器并包含真实可填写输入框', async () => {
    const wrapper = mountWithPermissions([
      'serial_numbers.rules.read',
      'serial_numbers.rules.preview'
    ]);
    await flushPromises();

    const field = wrapper.get('[data-testid="serial-rule-preview-at"]');
    expect(field.element.tagName).toBe('DIV');
    expect(field.find('input').exists()).toBe(true);
  });

  it('查询时把名称/键/状态/作用域/重置周期与稳定排序参数发给服务端', async () => {
    const wrapper = mountWithPermissions(['serial_numbers.rules.read']);
    await flushPromises();
    await wrapper.get('[data-testid="serial-rule-filter-name"]').setValue('发票');
    await wrapper.get('[data-testid="serial-rule-filter-key"]').setValue('invoice');
    await wrapper
      .get('[data-testid="serial-rule-filter-scope"]')
      .findComponent({ name: 'ElSelect' })
      .setValue(1);
    await wrapper
      .get('[data-testid="serial-rule-filter-reset-interval"]')
      .findComponent({ name: 'ElSelect' })
      .setValue(2);
    await wrapper.get('[data-testid="serial-rule-filter-apply"]').trigger('click');
    await flushPromises();
    expect(listMock).toHaveBeenLastCalledWith(
      expect.objectContaining({
        page: 1,
        pageSize: 20,
        name: '发票',
        key: 'invoice',
        scope: 1,
        resetInterval: 2,
        sortBy: 'displayOrder',
        sortDirection: 'asc'
      })
    );
  });

  it('预览成功后展示重置桶与序列值', async () => {
    vi.mocked(previewSerialNumber).mockResolvedValue({
      value: 'INV-2026-acme-00042',
      resetBucket: '20260730',
      sequenceValue: 42
    });
    const wrapper = mountWithPermissions([
      'serial_numbers.rules.read',
      'serial_numbers.rules.preview'
    ]);
    await flushPromises();
    await wrapper.get('[data-testid="serial-rule-preview"]').trigger('click');
    await flushPromises();
    expect(wrapper.get('[data-testid="serial-rule-preview-value"]').text())
      .toBe('INV-2026-acme-00042');
    expect(wrapper.get('[data-testid="serial-rule-preview-bucket"]').text())
      .toContain('20260730');
    expect(wrapper.get('[data-testid="serial-rule-preview-sequence-value"]').text())
      .toContain('42');
  });

  it('列表加载失败时向用户显示稳定错误码', async () => {
    listMock.mockRejectedValue({
      type: 'about:blank',
      status: 503,
      code: 'serial_numbers.rules.unavailable',
      title: 'Rules unavailable'
    });

    const wrapper = mountWithPermissions(['serial_numbers.rules.read']);
    await flushPromises();

    expect(wrapper.get('[role="alert"]').text()).toContain('serial_numbers.rules.unavailable');
  });
});
