import { defineComponent } from 'vue';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { ElMessage, ElMessageBox } from 'element-plus';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { SettingsDictItem, SettingsDictType } from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import * as host from '../api/dict-types';
import * as tenant from '../api/tenant-dict-types';
import { useDictionaryDirectory } from './useDictionaryDirectory';

vi.mock('../api/dict-types');
vi.mock('../api/tenant-dict-types');

const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf297';
const first: SettingsDictType = {
  id: '019bc2b1-2a40-7cc3-8992-a80de51bf298', code: 'first', name: '第一组',
  description: null, displayOrder: 1, isActive: true, version: 2,
  createdAtUtc: '2026-12-01T00:00:00Z', updatedAtUtc: null
};
const second = { ...first, id: '019bc2b1-2a40-7cc3-8992-a80de51bf299', code: 'second', name: '第二组' };
function item(type: SettingsDictType): SettingsDictItem {
  return {
    id: '019bc2b1-2a40-7cc3-8992-a80de51bf290', dictTypeId: type.id, label: type.name, value: type.code,
    color: null, isActive: true, displayOrder: 1, version: 3, createdAtUtc: first.createdAtUtc, updatedAtUtc: null
  };
}
function page<T>(...items: T[]) {
  return { items, page: 1, pageSize: 20, total: items.length };
}
function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>(accept => { resolve = accept; });
  return { promise, resolve };
}

// Element Plus 将输入框结果与按钮动作声明为交叉类型，确认框实际只返回动作。
type Confirmation = Awaited<ReturnType<typeof ElMessageBox.confirm>>;
const confirmed = 'confirm' as Confirmation;

let unmount: () => void;
function display(mode: 'host' | 'tenant', actions = ['read', 'create', 'update', 'disable', 'delete']) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const session = useSessionStore();
  const prefix = mode === 'host' ? 'settings.dict_types.' : 'settings.tenant_dict_types.';
  session.state = 'authenticated';
  session.currentUser = {
    id: '019bc2b1-2a40-7cc3-8992-a80de51bf291', username: 'admin', displayName: 'admin',
    tenantId: mode === 'host' ? null : tenantId, actorScope: 'host',
    scope: mode === 'host' ? 'host' : 'tenant:' + tenantId.replaceAll('-', ''),
    isSuperAdministrator: false, passwordChangeRequired: false, permissions: actions.map(action => prefix + action),
    sessionId: '019bc2b1-2a40-7cc3-8992-a80de51bf292', preferredLocale: 'zh-CN', profileVersion: 1
  };
  let view!: ReturnType<typeof useDictionaryDirectory>;
  const wrapper = mount(defineComponent({
    setup() { view = useDictionaryDirectory(mode); return () => null; }
  }), { global: { plugins: [pinia] } });
  unmount = () => wrapper.unmount();
  return { view, session };
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(tenant.listSettingsTenantDictTypes).mockResolvedValue(page(first, second));
  vi.mocked(host.listSettingsDictTypes).mockResolvedValue(page(first, second));
  vi.spyOn(ElMessage, 'success').mockReturnValue({ close: vi.fn() });
});
afterEach(() => {
  unmount();
  vi.restoreAllMocks();
});

describe.each(['host', 'tenant'] as const)('%s 字典目录', mode => {
  const listItems = mode === 'host' ? vi.mocked(host.listSettingsDictItems) : vi.mocked(tenant.listSettingsTenantDictItems);

  it('切换类型后仅接纳最后一次请求，原响应不能覆盖新面板', async () => {
    const slow = deferred<ReturnType<typeof page<SettingsDictItem>>>();
    listItems.mockReturnValueOnce(slow.promise).mockResolvedValueOnce(page(item(second)));
    const { view } = display(mode);
    await flushPromises();
    view.openItems(view.pagedDictTypes.value[0]);
    view.openItems(view.pagedDictTypes.value[1]);
    await flushPromises();
    expect(listItems).toHaveBeenCalledTimes(2);
    expect(listItems.mock.calls[0][3]?.aborted).toBe(true);
    slow.resolve(page(item(first)));
    await flushPromises();
    expect(view.pagedDictItems.value).toEqual([item(second)]);
    expect(view.itemsLoading.value).toBe(false);
  });

  it('关闭后迟到的字典项不能重新出现，错误父级回执也不能呈现', async () => {
    const slow = deferred<ReturnType<typeof page<SettingsDictItem>>>();
    listItems.mockReturnValueOnce(slow.promise).mockResolvedValueOnce(page(item(first)));
    const { view } = display(mode);
    await flushPromises();
    view.openItems(view.pagedDictTypes.value[0]);
    view.closeItems();
    slow.resolve(page(item(first)));
    await flushPromises();
    expect(view.pagedDictItems.value).toEqual([]);
    view.openItems(view.pagedDictTypes.value[1]);
    await flushPromises();
    expect(view.problem.value?.code).toBe('client.settings_dict_type_failed');
    expect(view.pagedDictItems.value).toEqual([]);
  });

  it('重复点击只产生一次确认，换号后原确认不能禁用', async () => {
    const pending = deferred<Confirmation>();
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockReturnValue(pending.promise);
    const { view, session } = display(mode);
    await flushPromises();
    const row = view.pagedDictTypes.value[0];
    const action = view.changeType(row, 'disable');
    await view.changeType(row, 'disable');
    expect(confirm).toHaveBeenCalledOnce();
    session.currentUser = { ...session.currentUser!, sessionId: 'another' };
    pending.resolve(confirmed);
    await action;
    expect(host.disableSettingsDictType).not.toHaveBeenCalled();
    expect(tenant.disableSettingsTenantDictType).not.toHaveBeenCalled();
  });

  it('删除确认期间目录重新加载，不能删除已被替换的字典项', async () => {
    const disabled = { ...item(first), isActive: false };
    listItems.mockResolvedValueOnce(page(disabled)).mockResolvedValueOnce(page({ ...disabled, version: 4 }));
    const pending = deferred<Confirmation>();
    vi.spyOn(ElMessageBox, 'confirm').mockReturnValue(pending.promise);
    const { view } = display(mode);
    await flushPromises();
    view.openItems(view.pagedDictTypes.value[0]);
    await flushPromises();
    const action = view.changeItem(view.pagedDictItems.value[0], 'delete');
    await view.loadItems(first.id);
    pending.resolve(confirmed);
    await action;
    expect(view.pagedDictItems.value[0].version).toBe(4);
    expect(host.deleteSettingsDictItem).not.toHaveBeenCalled();
    expect(tenant.deleteSettingsTenantDictItem).not.toHaveBeenCalled();
    expect(view.changing.value).toBe(false);
  });

  it('已禁用的项确认删除使用原始版本，并刷新当前字典', async () => {
    listItems.mockResolvedValueOnce(page({ ...item(first), isActive: false })).mockResolvedValueOnce(page());
    vi.spyOn(ElMessageBox, 'confirm').mockResolvedValue(confirmed);
    const { view } = display(mode);
    await flushPromises();
    view.openItems(view.pagedDictTypes.value[0]);
    await flushPromises();
    const row = view.pagedDictItems.value[0];
    await view.changeItem(row, 'delete');
    const remove = mode === 'host' ? host.deleteSettingsDictItem : tenant.deleteSettingsTenantDictItem;
    expect(remove).toHaveBeenCalledExactlyOnceWith(row.id, row.version, expect.any(AbortSignal));
    expect(listItems).toHaveBeenCalledTimes(2);
    expect(view.pagedDictItems.value).toEqual([]);
  });

  it('只读用户即使触发操作也不会弹出确认或编辑器', async () => {
    const confirm = vi.spyOn(ElMessageBox, 'confirm');
    const { view } = display(mode, ['read']);
    await flushPromises();
    const row = view.pagedDictTypes.value[0];
    view.openTypeCreate();
    view.openTypeEdit(row);
    await view.changeType(row, 'disable');
    expect(view.typeEditorOpen.value).toBe(false);
    expect(confirm).not.toHaveBeenCalled();
  });

  it('排序只接纳完整的 Int32 字符串，编辑时沿用打开时的版本', async () => {
    const update = mode === 'host' ? vi.mocked(host.updateSettingsDictType) : vi.mocked(tenant.updateSettingsTenantDictType);
    update.mockResolvedValue({ ...first, version: 3 });
    const { view } = display(mode);
    await flushPromises();
    view.openTypeEdit(view.pagedDictTypes.value[0]);
    for (const value of ['1.5', '3e2', '', '-2147483649', '2147483648']) {
      view.typeEditorForm.displayOrder = value;
      await view.submitTypeEditor();
      expect(view.typeFieldErrors.displayOrder).not.toBe('');
    }
    expect(update).not.toHaveBeenCalled();
    view.typeEditorForm.displayOrder = '-2147483648';
    await view.submitTypeEditor();
    expect(update).toHaveBeenCalledWith(first.id, first.name, null, -2147483648, first.version, expect.any(AbortSignal));
    expect(view.typeEditorOpen.value).toBe(false);
  });
});

it('租户切换中取消旧目录分页，不再读取下一页或保留草稿', async () => {
  const slow = deferred<ReturnType<typeof page<SettingsDictType>>>();
  const list = vi.mocked(tenant.listSettingsTenantDictTypes);
  const { view, session } = display('tenant');
  await flushPromises();
  view.openTypeCreate();
  view.typeEditorForm.name = '旧租户草稿';
  list.mockReturnValueOnce(slow.promise);
  const request = view.load();
  session.switching = true;
  slow.resolve({ ...page(first), total: 101 });
  await request;
  expect(list).toHaveBeenCalledTimes(2);
  expect(list.mock.calls[1][2]?.aborted).toBe(true);
  expect(view.pagedDictTypes.value).toEqual([]);
  expect(view.typeEditorOpen.value).toBe(false);
  expect(view.typeEditorForm.name).toBe('');
});

it('租户撤权后不接入已发送的写入回执', async () => {
  const slow = deferred<SettingsDictType>();
  const create = vi.mocked(tenant.createSettingsTenantDictType).mockReturnValue(slow.promise);
  const { view, session } = display('tenant');
  await flushPromises();
  view.openTypeCreate();
  Object.assign(view.typeEditorForm, { name: first.name, code: first.code });
  const request = view.submitTypeEditor();
  await view.submitTypeEditor();
  expect(create).toHaveBeenCalledOnce();
  session.currentUser = { ...session.currentUser!, permissions: [] };
  slow.resolve(first);
  await request;
  expect(create.mock.calls[0][4]?.aborted).toBe(true);
  expect(ElMessage.success).not.toHaveBeenCalled();
  expect(tenant.listSettingsTenantDictTypes).toHaveBeenCalledOnce();
});
