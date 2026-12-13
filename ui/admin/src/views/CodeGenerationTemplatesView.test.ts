import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { ElMessageBox } from 'element-plus';
import CodeGenerationTemplatesView from './CodeGenerationTemplatesView.vue';
import { useSessionStore } from '../auth/session';
import {
  createCodeGenerationTemplate,
  deleteCodeGenerationTemplate,
  listCodeGenerationTemplates,
  updateCodeGenerationTemplate
} from '../api/code-generation-templates';

vi.mock('vue-router', () => ({
  useRoute: () => ({
    query: {}
  }),
  useRouter: () => ({
    push: vi.fn()
  })
}));

vi.mock('../api/code-generation-templates', () => ({
  createCodeGenerationTemplate: vi.fn(),
  deleteCodeGenerationTemplate: vi.fn(),
  listCodeGenerationTemplates: vi.fn(),
  updateCodeGenerationTemplate: vi.fn()
}));

vi.mock('../api/code-generation-catalog', () => ({
  listCodeGenerationCatalogTables: vi.fn().mockResolvedValue([]),
  listCodeGenerationCatalogColumns: vi.fn(),
  syncCodeGenerationCatalogColumns: vi.fn()
}));

const listMock = vi.mocked(listCodeGenerationTemplates);
const template = {
  id: '0198f36e-f7a7-7c52-9cbb-774e67411205',
  name: 'Product CRUD',
  description: null,
  schema: {
    ownerKey: 'acme',
    moduleKey: 'catalog',
    entityKey: 'product',
    databaseTableName: 'acme_catalog_product',
    rootNamespace: 'Acme.Modules.Catalog',
    clrTypeName: 'Product',
    apiResourceName: 'products',
    permissionResourceName: 'products',
    dataScope: 'HostOnly' as const,
    hasVersion: true,
    columns: []
  },
  schemaSha256: 'a'.repeat(64),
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
  return mount(CodeGenerationTemplatesView, { global: { plugins: [pinia] } });
}

describe('Vue 代码生成模板页', () => {
  beforeEach(() => {
    listMock.mockReset().mockResolvedValue({
      items: [template],
      page: 1,
      pageSize: 20,
      total: 1
    });
    vi.mocked(createCodeGenerationTemplate).mockReset();
    vi.mocked(updateCodeGenerationTemplate).mockReset();
    vi.mocked(deleteCodeGenerationTemplate).mockReset();
    vi.spyOn(ElMessageBox, 'confirm').mockResolvedValue(undefined as never);
  });

  it('删除模板前要求用户明确确认', async () => {
    vi.mocked(deleteCodeGenerationTemplate).mockResolvedValue(undefined);
    const wrapper = mountWithPermissions(['codegen.templates.read', 'codegen.templates.delete']);
    await flushPromises();
    await wrapper.get('[data-testid="codegen-template-load"]').trigger('click');
    await wrapper.get('[data-testid="codegen-template-delete"]').trigger('click');
    await flushPromises();

    expect(ElMessageBox.confirm).toHaveBeenCalledOnce();
    expect(deleteCodeGenerationTemplate).toHaveBeenCalledWith(template.id, template.version, expect.any(AbortSignal));
  });

  it('删除末页唯一模板后向服务端补读上一页，不重复删除', async () => {
    const previous = { ...template, id: '0198f36e-f7a7-7c52-9cbb-774e67411206', name: '上页模板' };
    listMock.mockResolvedValueOnce({ items: [template], page: 1, pageSize: 20, total: 21 })
      .mockResolvedValueOnce({ items: [template], page: 2, pageSize: 20, total: 21 })
      .mockResolvedValueOnce({ items: [], page: 2, pageSize: 20, total: 20 })
      .mockResolvedValue({ items: [previous], page: 1, pageSize: 20, total: 20 });
    const wrapper = mountWithPermissions(['codegen.templates.read', 'codegen.templates.delete']);
    await flushPromises();
    await wrapper.get('.btn-next').trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="codegen-template-load"]').trigger('click');
    await wrapper.get('[data-testid="codegen-template-delete"]').trigger('click');
    await flushPromises();
    expect(deleteCodeGenerationTemplate).toHaveBeenCalledOnce();
    expect(listMock.mock.calls.map(args => args[0])).toEqual([1, 2, 2, 1]);
    expect(wrapper.get('[data-testid="codegen-template-table"]').text()).toContain('上页模板');
    wrapper.unmount();
  });

  it('复制成功后刷新失败只重读目录，未提交筛选草稿不改变查询', async () => {
    const copy = { ...template, id: '0198f36e-f7a7-7c52-9cbb-774e67411206', name: 'Product CRUD (copy)' };
    vi.mocked(createCodeGenerationTemplate).mockResolvedValueOnce(copy);
    const wrapper = mountWithPermissions(['codegen.templates.read', 'codegen.templates.create']);
    await flushPromises();
    const field = wrapper.get('[data-testid="codegen-template-filter-name"]');
    await field.setValue('Product');
    await wrapper.get('[data-testid="codegen-template-filter-search"]').trigger('click');
    await flushPromises();
    await field.setValue('尚未查询');
    listMock.mockRejectedValueOnce(new Error('catalog unavailable'));
    await wrapper.get('[data-testid="codegen-template-copy"]').trigger('click');
    await flushPromises();
    expect(wrapper.get('[role="alert"]').text()).toContain('无需重复提交');
    expect(wrapper.find('[data-testid="codegen-template-copy"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="codegen-template-detail"]').exists()).toBe(true);
    listMock.mockResolvedValueOnce({ items: [copy, template], page: 1, pageSize: 20, total: 2 });
    await wrapper.get('[role="alert"] button').trigger('click');
    await flushPromises();
    expect(listMock.mock.calls.slice(1).map(args => args[2]?.name)).toEqual(['Product', 'Product', 'Product']);
    expect(createCodeGenerationTemplate).toHaveBeenCalledOnce();
    expect(wrapper.get('[data-testid="codegen-template-table"]').text()).toContain(copy.name);
    wrapper.unmount();
  });

  it('取消删除确认时不调用删除接口', async () => {
    vi.mocked(ElMessageBox.confirm).mockRejectedValueOnce('cancel');
    const wrapper = mountWithPermissions(['codegen.templates.read', 'codegen.templates.delete']);
    await flushPromises();
    await wrapper.get('[data-testid="codegen-template-load"]').trigger('click');
    await wrapper.get('[data-testid="codegen-template-delete"]').trigger('click');
    await flushPromises();

    expect(deleteCodeGenerationTemplate).not.toHaveBeenCalled();
    expect(wrapper.find('[role="alert"]').exists()).toBe(false);
  });

  it('删除确认未结束时拒绝重复打开确认框', async () => {
    let resolveConfirm!: () => void;
    vi.mocked(ElMessageBox.confirm).mockImplementationOnce(() => new Promise(resolve => {
      resolveConfirm = () => resolve(undefined as never);
    }));
    vi.mocked(deleteCodeGenerationTemplate).mockResolvedValue(undefined);
    const wrapper = mountWithPermissions(['codegen.templates.read', 'codegen.templates.delete']);
    await flushPromises();
    await wrapper.get('[data-testid="codegen-template-load"]').trigger('click');
    const deleteButton = wrapper.get('[data-testid="codegen-template-delete"]');
    await deleteButton.trigger('click');
    await deleteButton.trigger('click');

    expect(ElMessageBox.confirm).toHaveBeenCalledOnce();
    resolveConfirm();
    await flushPromises();
    expect(deleteCodeGenerationTemplate).toHaveBeenCalledOnce();
  });

  it('仅有 read 时不显示写入操作', async () => {
    const wrapper = mountWithPermissions(['codegen.templates.read']);
    await flushPromises();
    expect(wrapper.find('[data-testid="codegen-template-save"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="codegen-template-update"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="codegen-template-delete"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="codegen-template-preview-link"]').exists()).toBe(false);
    await wrapper.get('[data-testid="codegen-template-load"]').trigger('click');
    const details = wrapper.get<HTMLTextAreaElement>('[data-testid="codegen-template-detail"]');
    expect(details.element.readOnly).toBe(true);
    expect(JSON.parse(details.element.value)).toEqual(template.schema);
    expect(wrapper.find('[data-testid="codegen-template-name"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it('筛选期间停用复制与跳转，列表更新后恢复已授权的操作', async () => {
    const wrapper = mountWithPermissions(['codegen.templates.read', 'codegen.templates.create', 'codegen.previews.read']);
    await flushPromises();
    let finish!: (page: Awaited<ReturnType<typeof listCodeGenerationTemplates>>) => void;
    listMock.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    await wrapper.get('[data-testid="codegen-template-filter-search"]').trigger('click');
    const copy = () => wrapper.get<HTMLButtonElement>('[data-testid="codegen-template-copy"]').element;
    const preview = () => wrapper.get<HTMLButtonElement>('[data-testid="codegen-template-preview-link"]').element;
    expect(copy().disabled).toBe(true);
    expect(preview().disabled).toBe(true);
    finish({ items: [template], page: 1, pageSize: 20, total: 1 });
    await flushPromises();
    expect(copy().disabled).toBe(false);
    expect(preview().disabled).toBe(false);
    wrapper.unmount();
  });

  it('create-only 只显示保存按钮', async () => {
    const wrapper = mountWithPermissions(['codegen.templates.read', 'codegen.templates.create']);
    await flushPromises();
    expect(wrapper.find('[data-testid="codegen-template-save"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="codegen-template-update"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="codegen-template-delete"]').exists()).toBe(false);
  });

  it('update-only 在选中模板后只显示更新按钮', async () => {
    const wrapper = mountWithPermissions(['codegen.templates.read', 'codegen.templates.update']);
    await flushPromises();
    await wrapper.get('[data-testid="codegen-template-load"]').trigger('click');
    expect(wrapper.find('[data-testid="codegen-template-save"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="codegen-template-update"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="codegen-template-delete"]').exists()).toBe(false);
  });

  it('delete-only 在选中模板后只显示删除按钮', async () => {
    const wrapper = mountWithPermissions(['codegen.templates.read', 'codegen.templates.delete']);
    await flushPromises();
    await wrapper.get('[data-testid="codegen-template-load"]').trigger('click');
    expect(wrapper.find('[data-testid="codegen-template-delete"]').exists()).toBe(true);
    expect(wrapper.get<HTMLTextAreaElement>('[data-testid="codegen-template-detail"]').element.readOnly).toBe(true);
    expect(wrapper.find('[data-testid="codegen-template-save"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="codegen-template-update"]').exists()).toBe(false);
  });

  it('列表加载失败时向用户显示稳定错误码', async () => {
    listMock.mockRejectedValue({
      type: 'about:blank',
      status: 503,
      code: 'codegen.templates.unavailable',
      title: 'Templates unavailable'
    });

    const wrapper = mountWithPermissions(['codegen.templates.read']);
    await flushPromises();

    expect(wrapper.get('[role="alert"]').text()).toContain('codegen.templates.unavailable');
  });

  it('切换标签时保留无效 JSON，不能静默保存之前的模型', async () => {
    const wrapper = mountWithPermissions(['codegen.templates.read', 'codegen.templates.create']);
    await flushPromises();
    const selectTab = async (name: string) => {
      const tab = wrapper.findAll('[role="tab"]').find(item => item.text() === name);
      expect(tab).toBeDefined();
      await tab!.trigger('click');
      await flushPromises();
    };
    await wrapper.get('[data-testid="codegen-template-name"]').setValue('模板草稿');
    await selectTab('高级 JSON');
    const editor = wrapper.get('[data-testid="codegen-template-schema"]');
    const initial = JSON.parse((editor.element as HTMLTextAreaElement).value);
    await editor.setValue('{"unfinished":');
    await selectTab('基础');
    expect(wrapper.get('[role="alert"]').text()).toContain('client.codegen_invalid_json');
    expect((wrapper.get('[data-testid="codegen-template-schema"]').element as HTMLTextAreaElement).value)
      .toBe('{"unfinished":');
    await wrapper.get('[data-testid="codegen-template-save"]').trigger('click');
    expect(createCodeGenerationTemplate).not.toHaveBeenCalled();
    await editor.setValue(JSON.stringify({ ...initial, entityKey: 'other' }));
    await selectTab('基础');
    expect(wrapper.find('[data-testid="codegen-template-schema"]').exists()).toBe(false);
    vi.mocked(createCodeGenerationTemplate).mockResolvedValueOnce({
      ...template, id: '0198f36e-f7a7-7c52-9cbb-774e67411206', name: '模板草稿',
      schema: { ...initial, entityKey: 'other' }
    });
    await wrapper.get('[data-testid="codegen-template-save"]').trigger('click');
    await flushPromises();
    expect(vi.mocked(createCodeGenerationTemplate).mock.calls[0][0].schema.entityKey).toBe('other');
    expect(wrapper.get('[data-testid="codegen-template-outside-page"]').text()).toContain('模板已保存');
    wrapper.unmount();
  });

  it.each(['session', 'password'])('%s 发生变化后原确认框不能删除模板', async mode => {
    let accept!: () => void;
    vi.mocked(ElMessageBox.confirm).mockImplementationOnce(() =>
      new Promise(resolve => { accept = () => resolve('confirm' as never); }));
    const wrapper = mountWithPermissions(['codegen.templates.read', 'codegen.templates.delete']);
    await flushPromises();
    await wrapper.get('[data-testid="codegen-template-load"]').trigger('click');
    await wrapper.get('[data-testid="codegen-template-delete"]').trigger('click');
    const session = useSessionStore();
    if (mode === 'session') session.currentUser = { ...session.currentUser!, sessionId: 'next' };
    else session.currentUser!.passwordChangeRequired = true;
    accept();
    await flushPromises();
    expect(deleteCodeGenerationTemplate).not.toHaveBeenCalled();
    expect(wrapper.find('[data-testid="codegen-template-delete"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it('原用户的模板列表不能写入租户页面', async () => {
    let finish!: (page: Awaited<ReturnType<typeof listCodeGenerationTemplates>>) => void;
    listMock.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    const wrapper = mountWithPermissions(['codegen.templates.read']);
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, tenantId: template.id, scope: 'tenant:other' };
    finish({ items: [template], total: 1, page: 1, pageSize: 20 });
    await flushPromises();
    expect(listMock.mock.calls[0][3]?.aborted).toBe(true);
    expect(wrapper.find('section').exists()).toBe(false);
    wrapper.unmount();
  });
});
