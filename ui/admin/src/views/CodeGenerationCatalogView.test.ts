import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { ElMessage } from 'element-plus';
import { createOutputSession, deferred } from '../test/data-output-fixtures';
import * as catalog from '../api/code-generation-catalog';
import View from './CodeGenerationCatalogView.vue';

vi.mock('../api/code-generation-catalog', () => ({
  listCodeGenerationCatalogObjects: vi.fn(),
  getCodeGenerationCatalogMetadata: vi.fn(),
  generateCodeGenerationCatalogMigrationDraft: vi.fn()
}));

const list = vi.mocked(catalog.listCodeGenerationCatalogObjects);
const metadata = vi.mocked(catalog.getCodeGenerationCatalogMetadata);
const draft = vi.mocked(catalog.generateCodeGenerationCatalogMigrationDraft);
const table = { objectName: 'fn_example_alpha', objectKind: 'table' } as const;
const view = { objectName: 'fn_example_beta', objectKind: 'view' } as const;
const sql = { tableName: table.objectName, warnings: [], sqlServerDraft: 'SQL A', mySqlDraft: 'SQL B', postgreSqlDraft: 'SQL C', oracleDraft: 'SQL D' };
let wrapper: VueWrapper;
function vm() {
  return wrapper.vm as unknown as {
    selectObject(name: string): Promise<void>; generateDraft(): Promise<void>; loadObjects(): Promise<void>;
    search: string; draftLoading: boolean; metadataLoading: boolean; canGenerateDraft: boolean;
  };
}
async function setup(allowed = true, host = true) {
  const context = createOutputSession(allowed ? ['codegen.catalog.read'] : []);
  if (host) Object.assign(context.session.currentUser!, { scope: 'host', actorScope: 'host', tenantId: null });
  wrapper = mount(View, { global: { plugins: [context.pinia] } });
  await flushPromises();
  return context.session;
}

beforeEach(() => {
  vi.resetAllMocks();
  list.mockResolvedValue([table, view]);
  metadata.mockImplementation(async name => ({ ...(name === table.objectName ? table : view), columns: [] }));
  draft.mockResolvedValue(sql);
});
afterEach(() => { wrapper?.unmount(); vi.restoreAllMocks(); });

describe('代码生成目录归属', () => {
  it.each([[true, false], [false, true]])('权限 %s、Host %s 不完整时不读取目录', async (allowed, host) => {
    await setup(allowed, host);
    await vm().selectObject(table.objectName); await vm().generateDraft();
    expect(list).not.toHaveBeenCalled();
    expect(metadata).not.toHaveBeenCalled();
    expect(draft).not.toHaveBeenCalled();
  });

  it('快速切换对象后只展示最新元数据，视图不可生成草案', async () => {
    await setup();
    const pending = deferred<Awaited<ReturnType<typeof metadata>>>();
    metadata.mockReturnValueOnce(pending.promise);
    const first = vm().selectObject(table.objectName);
    await vm().selectObject(view.objectName);
    expect(metadata.mock.calls[0]![1]?.aborted).toBe(true);
    pending.resolve({ ...table, columns: [] }); await first;
    await vm().generateDraft();
    expect(wrapper.get('h2').text()).toBe(view.objectName);
    expect(draft).not.toHaveBeenCalled();
  });

  it('筛选隐藏对象后取消草案并丢弃迟到的成功消息', async () => {
    await setup();
    const success = vi.spyOn(ElMessage, 'success');
    const pending = deferred<typeof sql>();
    draft.mockReturnValueOnce(pending.promise);
    await vm().selectObject(table.objectName);
    const first = vm().generateDraft();
    await vm().generateDraft();
    expect(draft).toHaveBeenCalledOnce();
    vm().search = 'beta';
    expect(draft.mock.calls[0]![1]?.aborted).toBe(true);
    pending.resolve(sql); await first; await flushPromises();
    expect(wrapper.find('h2').exists()).toBe(false);
    expect(wrapper.text()).not.toContain(sql.sqlServerDraft);
    expect(success).not.toHaveBeenCalled();
  });

  it('元数据和迁移草案均须与当前选择匹配，错误时不可继续使用旧结果', async () => {
    await setup();
    metadata.mockResolvedValueOnce({ ...view, columns: [] });
    await vm().selectObject(table.objectName);
    expect(wrapper.find('[role="alert"]').exists()).toBe(true);
    expect(vm().canGenerateDraft).toBe(false);
    await vm().selectObject(table.objectName);
    await vm().generateDraft();
    expect(wrapper.text()).toContain(sql.sqlServerDraft);
    draft.mockResolvedValueOnce({ ...sql, tableName: view.objectName });
    await vm().generateDraft();
    expect(wrapper.find('[role="alert"]').exists()).toBe(true);
    expect(wrapper.find('pre').exists()).toBe(false);
  });

  it.each(['password', 'switching', 'permission'])('%s 变化后撤销旧读取并清除草案', async reason => {
    const session = await setup();
    await vm().selectObject(table.objectName); await vm().generateDraft();
    const pending = deferred<typeof table[]>();
    list.mockReturnValueOnce(pending.promise);
    const loading = vm().loadObjects();
    if (reason === 'password') session.currentUser!.passwordChangeRequired = true;
    else if (reason === 'switching') session.switching = true;
    else session.currentUser!.permissions = [];
    expect(list.mock.calls.at(-1)?.[0]?.aborted).toBe(true);
    pending.resolve([table]); await loading; await flushPromises();
    expect(wrapper.find('.code-generation-catalog-view').exists()).toBe(false);
    expect(wrapper.text()).not.toContain(sql.sqlServerDraft);
  });
});
