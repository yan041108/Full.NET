import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { ElDrawer, ElMessage } from 'element-plus';
import { defineComponent, h, KeepAlive, ref } from 'vue';
import HostDocumentItemsView from './HostDocumentItemsView.vue';
import * as api from '../api/host-document-items';
import * as feedback from '../feedback/fullNetMessage';
import { listDocumentCategories } from '../api/host-document-categories';
import { listDocumentTags } from '../api/host-document-tags';
import { createDocumentPreviewTask } from '../api/document-preview-tasks';
import { documentPreviewTask } from '../test/task-lifecycle-fixtures';
import { createShareSession, shareDocument } from '../test/document-share-fixtures';
import { deferred } from '../test/data-output-fixtures';
vi.mock('../api/host-document-items', () => ({ listDocumentItems: vi.fn(), changeDocumentStatus: vi.fn(), createDocumentItem: vi.fn(), updateDocumentItem: vi.fn(),
  deleteDocumentItem: vi.fn(), restoreDocumentItem: vi.fn(), uploadDocumentVersion: vi.fn(), downloadDocumentContent: vi.fn(),
  previewDocumentContent: vi.fn(), openDocumentBlob: vi.fn(), listDocumentVersions: vi.fn(), rollbackDocumentVersion: vi.fn(), deleteDocumentVersion: vi.fn() }));
vi.mock('../api/host-document-categories', () => ({ listDocumentCategories: vi.fn() }));
vi.mock('../api/host-document-tags', () => ({ listDocumentTags: vi.fn() }));
vi.mock('../api/document-preview-tasks', () => ({ createDocumentPreviewTask: vi.fn(), getDocumentPreviewCapabilities: vi.fn(async () => ({ enabled: true, providerKey: 'external_http', allowedMimeTypes: ['application/pdf'], maxInputBytes: 52428800, maxAttempts: 3 })) }));
const { routerPush } = vi.hoisted(() => ({ routerPush: vi.fn() }));
vi.mock('vue-router', async original => ({ ...await original<typeof import('vue-router')>(), useRouter: () => ({ push: routerPush }) }));
const doc = { ...shareDocument, mimeType: 'application/pdf', fileName: 'sample.pdf', extension: 'pdf', categoryIcon: null, categoryCode: null, shareCode: null, hasPassword: false, permissionLevel: null, permissions: [] };
const oldVersion = { ...doc.currentVersion, id: '01980000-0000-7000-8000-000000000003', versionNumber: 2, changeDescription: '旧版本敏感内容' };
const permissions = ['read', 'create', 'update', 'delete', 'restore', 'download', 'add_version', 'rollback_version', 'delete_version']
  .map(value => 'document.host_documents.' + value).concat(['document.host_preview_tasks.create', 'document.categories.read', 'document.tags.read']);
let wrapper: VueWrapper | undefined; let visible = ref(true);
beforeEach(() => {
  vi.resetAllMocks(); vi.mocked(api.listDocumentItems).mockResolvedValue({ items: [doc], page: 1, pageSize: 100, total: 1 });
  vi.mocked(listDocumentCategories).mockResolvedValue([]); vi.mocked(listDocumentTags).mockResolvedValue([]);
  vi.mocked(api.listDocumentVersions).mockResolvedValue(((items) => ({ items, page: 1, pageSize: 20, total: items.length }))([oldVersion]));
  vi.mocked(api.createDocumentItem).mockResolvedValue(doc); vi.mocked(api.updateDocumentItem).mockResolvedValue(doc);
  vi.mocked(api.uploadDocumentVersion).mockResolvedValue(doc); vi.mocked(api.rollbackDocumentVersion).mockResolvedValue(doc); vi.mocked(api.deleteDocumentVersion).mockResolvedValue(doc);
  vi.mocked(api.deleteDocumentItem).mockResolvedValue(true);
});
afterEach(() => { wrapper?.unmount(); vi.restoreAllMocks(); });
async function setup(granted = permissions, keepAlive = false) {
  const context = createShareSession(granted); visible = ref(true);
  const blank = defineComponent({ render: () => h('div') });
  const root = defineComponent({ setup: () => () => h(KeepAlive, null, { default: () => visible.value ? h(HostDocumentItemsView) : h(blank) }) });
  wrapper = mount(keepAlive ? root : HostDocumentItemsView, { global: { plugins: [context.pinia], directives: { loading: {} }, stubs: {
    ElDialog: { props: ['modelValue'], template: '<div v-if="modelValue"><slot/><slot name="footer"/></div>' },
    ElDrawer: { name: 'ElDrawer', props: ['modelValue'], template: '<div v-if="modelValue"><slot/></div>' }
  } } }); await flushPromises(); return context.session;
}
async function call(name: string, ...args: unknown[]) {
  const vm = wrapper!.findComponent(HostDocumentItemsView).vm as unknown as Record<string, (...values: unknown[]) => unknown>;
  return await vm[name]!(...args);
}
async function confirmed(name: string, ...args: unknown[]) {
  const action = call(name, ...args); await flushPromises();
  await wrapper!.get('[data-testid="host-document-confirm-accept"]').trigger('click'); await action;
}
const statusPermissions = [...permissions, 'document.host_shares.create', 'document.host_documents.publish',
  'document.host_documents.archive', 'document.host_documents.unarchive'];
const archived = { ...doc, version: doc.version + 1, status: 2 };
const directory = () => wrapper!.vm as unknown as { items: typeof doc[]; total: number; selectedItems: typeof doc[] };
describe('文档生命周期回执与分享选择', () => {
  it('归档二次确认使用实际标题及文档编号，退出不写入', async () => {
    await setup(statusPermissions);
    const action = call('transitionStatus', { ...doc, title: '外部标题' }, 'archive'); await flushPromises();
    const message = wrapper!.get('[data-testid="host-document-confirm-message"]').text();
    expect(message).toContain(doc.title); expect(message).toContain(doc.documentNo); expect(message).toContain('分享链接将失效');
    await wrapper!.get('[data-testid="host-document-confirm-dismiss"]').trigger('click'); await action;
    expect(api.changeDocumentStatus).not.toHaveBeenCalled();
  });
  it('确认期间修订已变化，不能替新修订归档', async () => {
    await setup(statusPermissions);
    const action = call('transitionStatus', doc, 'archive'); await flushPromises();
    vi.mocked(api.listDocumentItems).mockResolvedValueOnce({ items: [{ ...doc, version: 3 }], page: 1, pageSize: 20, total: 1 });
    await call('load'); await wrapper!.get('[data-testid="host-document-confirm-accept"]').trigger('click'); await action;
    expect(api.changeDocumentStatus).not.toHaveBeenCalled();
  });
  it('缺少精确权限或状态不允许时不提交', async () => {
    await setup();
    await call('transitionStatus', doc, 'archive'); await call('transitionStatus', doc, 'publish');
    expect(wrapper!.find('[data-testid="host-document-confirm-message"]').exists()).toBe(false);
    expect(api.changeDocumentStatus).not.toHaveBeenCalled();
  });
  it('已归档行退出批量分享，补读失败或旧列表不能恢复原入口', async () => {
    await setup(statusPermissions);
    await call('onTableSelectionChange', [doc, { ...doc, id: oldVersion.id }]);
    vi.mocked(api.changeDocumentStatus).mockResolvedValueOnce(archived);
    vi.mocked(api.listDocumentItems).mockRejectedValueOnce(new Error('offline'));
    const success = vi.spyOn(feedback, 'showSuccess').mockImplementation(() => {});
    await confirmed('transitionStatus', doc, 'archive');
    expect(success).toHaveBeenCalledOnce(); expect(directory().items[0]).toMatchObject(archived);
    expect(directory().selectedItems.map(item => item.id)).toEqual([oldVersion.id]);
    await call('onTableSelectionChange', [doc]);
    expect(directory().selectedItems).toEqual([]);
    await call('load'); await call('transitionStatus', doc, 'archive');
    expect(directory().items[0]?.status).toBe(2); expect(api.changeDocumentStatus).toHaveBeenCalledOnce();
    expect(wrapper!.find('[data-testid="host-document-item-share"]').exists()).toBe(false);
  });
  it('状态筛选中已归档的文档移出原列表，陈旧补读不能将其插回', async () => {
    await setup(statusPermissions); await call('handleSearch', { title: '', status: '1' }); await flushPromises();
    vi.mocked(api.changeDocumentStatus).mockResolvedValueOnce(archived);
    vi.spyOn(feedback, 'showSuccess').mockImplementation(() => {});
    await confirmed('transitionStatus', doc, 'archive');
    expect(directory().items).toEqual([]); expect(directory().total).toBe(0);
  });
  it('错配回执和补读失败后只允许刷新核对，不重发或显示成功', async () => {
    await setup(statusPermissions); const success = vi.spyOn(feedback, 'showSuccess');
    const problem = vi.spyOn(feedback, 'showProblem').mockImplementation(() => {});
    vi.mocked(api.changeDocumentStatus).mockResolvedValueOnce({ ...archived, id: oldVersion.id });
    vi.mocked(api.listDocumentItems).mockRejectedValueOnce(new Error('offline'));
    await confirmed('transitionStatus', doc, 'archive'); await call('transitionStatus', doc, 'archive');
    expect(problem).toHaveBeenCalledOnce(); expect(success).not.toHaveBeenCalled();
    expect(api.changeDocumentStatus).toHaveBeenCalledOnce(); expect(wrapper!.find('[data-testid="host-document-confirm-message"]').exists()).toBe(false);
    vi.mocked(api.listDocumentItems).mockResolvedValueOnce({ items: [archived], page: 1, pageSize: 20, total: 1 });
    await call('load'); expect(directory().items[0]?.status).toBe(2);
  });
  it('晚到的归档回执不能覆盖已经观察到的恢复编辑结果', async () => {
    await setup(statusPermissions);
    const pending = deferred<typeof doc>();
    vi.mocked(api.changeDocumentStatus).mockReturnValueOnce(pending.promise);
    const success = vi.spyOn(feedback, 'showSuccess').mockImplementation(() => {});
    const action = confirmed('transitionStatus', doc, 'archive'); await flushPromises();
    const latest = { ...doc, version: doc.version + 2, status: 0 };
    vi.mocked(api.listDocumentItems).mockResolvedValueOnce({ items: [latest], page: 1, pageSize: 20, total: 1 })
      .mockResolvedValueOnce({ items: [archived], page: 1, pageSize: 20, total: 1 });
    await call('load'); pending.resolve(archived); await action;
    expect(success).toHaveBeenCalledWith(expect.stringContaining('草稿'));
    expect(directory().items).toEqual([latest]); expect(api.changeDocumentStatus).toHaveBeenCalledOnce();
  });
  it('归档后切换会话，迟到响应不反馈也不覆盖新目录', async () => {
    const session = await setup(statusPermissions);
    const pending = deferred<typeof doc>();
    vi.mocked(api.changeDocumentStatus).mockReturnValueOnce(pending.promise);
    const success = vi.spyOn(feedback, 'showSuccess');
    const action = confirmed('transitionStatus', doc, 'archive'); await flushPromises();
    session.currentUser!.sessionId = 'next'; await flushPromises();
    expect(vi.mocked(api.changeDocumentStatus).mock.calls[0]?.[2]?.aborted).toBe(true);
    pending.resolve(archived); await action;
    expect(success).not.toHaveBeenCalled(); expect(directory().items[0]?.status).toBe(1);
  });
});
const history = () => wrapper!.vm as unknown as {
  versionHistoryVisible: boolean; versionHistoryPage: number; versionHistoryTotal: number;
  versionHistory: typeof oldVersion[]; versionHistoryItem: typeof doc;
};
const historyPage = (page: number, total: number, items = [oldVersion]) => ({ page, pageSize: 20, total, items });
describe('Host 文档删除恢复与历史版本确认结果', () => {
  it('抽屉重开后旧请求不能修改新历史页的总数', async () => {
    await setup();
    const late = deferred<ReturnType<typeof historyPage>>();
    vi.mocked(api.listDocumentVersions).mockReturnValueOnce(late.promise);
    const opening = call('openVersionHistory', doc);
    history().versionHistoryVisible = false;
    await call('openVersionHistory', doc);
    late.resolve(historyPage(1, 41)); await opening;
    expect(history().versionHistoryTotal).toBe(1);
  });
  it('翻页失败时不提供旧行操作，重试只加载失败页', async () => {
    await setup();
    vi.mocked(api.listDocumentVersions).mockResolvedValueOnce(historyPage(1, 21)).mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValueOnce(historyPage(2, 21, [{ ...oldVersion, versionNumber: 3 }]));
    await call('openVersionHistory', doc); await call('loadVersionHistory', 2);
    expect(history().versionHistory).toEqual([]);
    await call('deleteVersion', oldVersion); expect(wrapper!.find('[data-testid="host-document-confirm-accept"]').exists()).toBe(false);
    await wrapper!.get('[data-testid="host-document-history-refresh"]').trigger('click'); await flushPromises();
    expect(history().versionHistoryPage).toBe(2); expect(history().versionHistory[0]?.versionNumber).toBe(3);
    expect(api.listDocumentVersions).toHaveBeenLastCalledWith(doc.id, expect.any(AbortSignal), 2, 20);
  });
  it('删除末页唯一版本后直接回到上一页，补读不能恢复已删除版本', async () => {
    await setup();
    vi.mocked(api.listDocumentVersions).mockResolvedValueOnce(historyPage(1, 21)).mockResolvedValueOnce(historyPage(2, 21))
      .mockResolvedValueOnce(historyPage(1, 20));
    vi.mocked(api.deleteDocumentVersion).mockResolvedValueOnce({ ...doc, version: doc.version + 1 });
    await call('openVersionHistory', doc); await call('loadVersionHistory', 2); await confirmed('deleteVersion', oldVersion);
    expect(vi.mocked(api.listDocumentVersions).mock.calls.map(args => args[2])).toEqual([1, 2, 1]);
    expect(history().versionHistoryPage).toBe(1); expect(history().versionHistoryTotal).toBe(20);
    expect(history().versionHistory).toEqual([]); expect(api.deleteDocumentVersion).toHaveBeenCalledOnce();
  });
  it.each(['rollbackVersion', 'deleteVersion'])('%s 回执必须与确认的实际文件一致', async kind => {
    await setup(); await call('openVersionHistory', doc);
    const wrong = { ...doc, version: doc.version + 1, currentVersion: {
      ...(kind === 'rollbackVersion' ? oldVersion : doc.currentVersion), fileId: doc.id } };
    vi.mocked(api.rollbackDocumentVersion).mockResolvedValueOnce(wrong); vi.mocked(api.deleteDocumentVersion).mockResolvedValueOnce(wrong);
    const success = vi.spyOn(ElMessage, 'success'); await confirmed(kind, oldVersion);
    expect(success).not.toHaveBeenCalled(); expect(history().versionHistoryItem.version).toBe(doc.version);
    expect(api.listDocumentVersions).toHaveBeenCalledOnce();
  });
  it('切换中止在途版本读取，关闭抽屉并清空页码和总数', async () => {
    const session = await setup();
    vi.mocked(api.listDocumentVersions).mockResolvedValueOnce(historyPage(1, 23));
    await call('openVersionHistory', doc);
    const late = deferred<ReturnType<typeof historyPage>>();
    vi.mocked(api.listDocumentVersions).mockReturnValueOnce(late.promise);
    const reading = call('loadVersionHistory', 2);
    session.switching = true;
    expect(vi.mocked(api.listDocumentVersions).mock.lastCall?.[1]?.aborted).toBe(true);
    late.resolve(historyPage(2, 23)); await reading;
    expect(history().versionHistoryVisible).toBe(false); expect(history().versionHistory).toEqual([]);
    expect(history().versionHistoryPage).toBe(1); expect(history().versionHistoryTotal).toBe(0);
  });
  it('删除提交后的新修订允许接入其他人刚上传的当前文件', async () => {
    await setup(); await call('openVersionHistory', doc);
    const latest = { ...doc.currentVersion, versionNumber: 3, id: doc.id, fileId: oldVersion.id, changeDescription: '并发上传' };
    vi.mocked(api.deleteDocumentVersion).mockResolvedValueOnce({ ...doc, version: doc.version + 2, currentVersion: latest });
    vi.mocked(api.listDocumentVersions).mockResolvedValueOnce(historyPage(1, 2, [latest]));
    await confirmed('deleteVersion', oldVersion);
    expect(history().versionHistoryItem.currentVersion).toEqual(latest); expect(history().versionHistory).toEqual([latest]);
    expect(api.deleteDocumentVersion).toHaveBeenCalledOnce();
  });
  it('保留策略清空末页时只补读一次有效页', async () => {
    await setup();
    vi.mocked(api.listDocumentVersions).mockResolvedValueOnce(historyPage(1, 21)).mockResolvedValueOnce(historyPage(2, 20, []))
      .mockResolvedValueOnce(historyPage(1, 20));
    await call('openVersionHistory', doc); await call('loadVersionHistory', 2);
    expect(vi.mocked(api.listDocumentVersions).mock.calls.map(args => args[2])).toEqual([1, 2, 1]);
    expect(history().versionHistory).toEqual([oldVersion]); expect(history().versionHistoryTotal).toBe(20);
  });
  it('仅有子操作权限不能直接创建或读取文档', async () => {
    await setup(permissions.filter(value => value !== 'document.host_documents.read')); await call('openCreate'); await call('create');
    expect(api.listDocumentItems).not.toHaveBeenCalled(); expect(api.createDocumentItem).not.toHaveBeenCalled();
  });
  it('删除false不报告成功、不生成恢复记录或刷新', async () => {
    await setup(); vi.mocked(api.deleteDocumentItem).mockResolvedValueOnce(false); const success = vi.spyOn(ElMessage, 'success');
    await confirmed('remove', doc); expect(success).not.toHaveBeenCalled(); expect(api.listDocumentItems).toHaveBeenCalledOnce();
    expect((wrapper!.vm as unknown as { recentlyDeleted: unknown[] }).recentlyDeleted).toEqual([]);
  });
  it('确认删除后补读失败仍移除本地行并保留原恢复凭据', async () => {
    await setup(); vi.mocked(api.listDocumentItems).mockRejectedValueOnce(new Error('offline')); await confirmed('remove', doc);
    const state = wrapper!.vm as unknown as { items: typeof doc[]; recentlyDeleted: { item: typeof doc; restoreVersion: number }[] };
    expect(state.items).toEqual([]); expect(state.recentlyDeleted[0]).toMatchObject({ item: { id: doc.id }, restoreVersion: doc.version + 1 });
  });
  it('确认期间原对象就地升版不能偷用新版本删除', async () => {
    const original = { ...doc }; vi.mocked(api.listDocumentItems).mockResolvedValueOnce({ items: [original], page: 1, pageSize: 100, total: 1 }); await setup();
    const action = call('remove', original); await flushPromises(); original.version += 1;
    await wrapper!.get('[data-testid="host-document-confirm-accept"]').trigger('click'); await action;
    expect(api.deleteDocumentItem).not.toHaveBeenCalled();
  });
  it('UUID大小写等价删除使用权威目录标识和标题', async () => {
    await setup(); await confirmed('remove', { ...doc, id: doc.id.toUpperCase(), title: '伪造标题' });
    expect(api.deleteDocumentItem).toHaveBeenCalledExactlyOnceWith(doc.id, doc.version, expect.any(AbortSignal));
  });
  it('删除晚确认不能移除已观察到更高修订的当前文档', async () => {
    await setup(); const pending = deferred<boolean>(); vi.mocked(api.deleteDocumentItem).mockReturnValueOnce(pending.promise);
    const action = call('remove', doc); await flushPromises(); await wrapper!.get('[data-testid="host-document-confirm-accept"]').trigger('click');
    vi.mocked(api.listDocumentItems).mockResolvedValueOnce({ items: [{ ...doc, version: doc.version + 2 }], page: 1, pageSize: 100, total: 1 }); await call('load');
    vi.mocked(api.listDocumentItems).mockRejectedValueOnce(new Error('offline')); pending.resolve(true); await action;
    const state = wrapper!.vm as unknown as { items: typeof doc[]; recentlyDeleted: unknown[] }; expect(state.items[0]?.version).toBe(doc.version + 2); expect(state.recentlyDeleted).toEqual([]);
  });
  it('旧确认监听器不能批准或关闭下一次确认', async () => {
    await setup(); const first = call('remove', doc); await flushPromises();
    const accept = wrapper!.findAllComponents({ name: 'ElButton' }).find(item => item.attributes('data-testid') === 'host-document-confirm-accept')!.vm.$.vnode.props!.onClick as () => void;
    const dismiss = wrapper!.findAllComponents({ name: 'ElButton' }).find(item => item.attributes('data-testid') === 'host-document-confirm-dismiss')!.vm.$.vnode.props!.onClick as () => void;
    await wrapper!.get('[data-testid="host-document-confirm-dismiss"]').trigger('click'); await first;
    const second = call('remove', doc); await flushPromises(); accept(); dismiss(); await flushPromises(); expect(api.deleteDocumentItem).not.toHaveBeenCalled();
    expect(wrapper!.find('[data-testid="host-document-confirm-accept"]').exists()).toBe(true);
    await wrapper!.get('[data-testid="host-document-confirm-accept"]').trigger('click'); await second; expect(api.deleteDocumentItem).toHaveBeenCalledOnce();
  });
  it('恢复使用自有记录凭据，补读失败仍保留权威恢复结果', async () => {
    await setup(); await confirmed('remove', doc); const restored = { ...doc, title: '已恢复', version: doc.version + 2 };
    vi.mocked(api.restoreDocumentItem).mockResolvedValueOnce(restored); vi.mocked(api.listDocumentItems).mockRejectedValueOnce(new Error('offline'));
    await call('restoreDeleted', { item: { ...doc, id: doc.id.toUpperCase(), title: '事件名称' }, restoreVersion: doc.version + 1 });
    expect(api.restoreDocumentItem).toHaveBeenCalledExactlyOnceWith(doc.id, doc.version + 1, expect.any(AbortSignal));
    const state = wrapper!.vm as unknown as { items: typeof doc[]; recentlyDeleted: unknown[] }; expect(state.recentlyDeleted).toEqual([]); expect(state.items[0]).toEqual(restored);
  });
  it('恢复错配任务身份不清除自有恢复记录', async () => {
    await setup(); await confirmed('remove', doc); vi.mocked(api.restoreDocumentItem).mockResolvedValueOnce({ ...doc, id: oldVersion.id }); const success = vi.spyOn(ElMessage, 'success'); success.mockClear();
    await call('restoreDeleted', { item: doc, restoreVersion: doc.version + 1 }); expect(success).not.toHaveBeenCalled();
    expect((wrapper!.vm as unknown as { recentlyDeleted: unknown[] }).recentlyDeleted).toHaveLength(1);
  });
  it('更新目录修订会关闭旧历史抽屉并取消其读取', async () => {
    await setup(); const pending = deferred<typeof oldVersion[]>(); vi.mocked(api.listDocumentVersions).mockReturnValueOnce((pending.promise).then(items => ({ items, page: 1, pageSize: 20, total: items.length }))); const opening = call('openVersionHistory', doc); const signal = vi.mocked(api.listDocumentVersions).mock.calls[0]?.[1];
    vi.mocked(api.listDocumentItems).mockResolvedValueOnce({ items: [{ ...doc, version: doc.version + 1 }], page: 1, pageSize: 100, total: 1 }); await call('load'); expect(signal?.aborted).toBe(true);
    pending.resolve([oldVersion]); await opening; expect(wrapper!.findAllComponents(ElDrawer).find(drawer => drawer.vm.$attrs['data-testid'] === 'host-document-item-version-drawer')!.props('modelValue')).toBe(false);
  });
  it.each(['rollbackVersion', 'deleteVersion'])('%s确认冻结原版本标识，不接受在途行对象改写', async kind => {
    await setup(); const version = { ...oldVersion }; vi.mocked(api.listDocumentVersions).mockResolvedValueOnce(((items) => ({ items, page: 1, pageSize: 20, total: items.length }))([version])); await call('openVersionHistory', doc);
    const action = call(kind, version); await flushPromises(); version.id = doc.currentVersion.id;
    await wrapper!.get('[data-testid="host-document-confirm-accept"]').trigger('click'); await action;
    expect(api.rollbackDocumentVersion).not.toHaveBeenCalled(); expect(api.deleteDocumentVersion).not.toHaveBeenCalled();
  });
  it.each(['rollbackVersion', 'deleteVersion'])('%s确认成功但重读失败仍报告已确认写入并保留新文档', async kind => {
    await setup(); const updated = { ...doc, version: doc.version + 1, currentVersion: kind === 'rollbackVersion' ? oldVersion : doc.currentVersion };
    if (kind === 'rollbackVersion') vi.mocked(api.rollbackDocumentVersion).mockResolvedValueOnce(updated); else vi.mocked(api.deleteDocumentVersion).mockResolvedValueOnce(updated);
    await call('openVersionHistory', doc); vi.mocked(api.listDocumentVersions).mockRejectedValueOnce(new Error('history offline')); const success = vi.spyOn(ElMessage, 'success');
    await confirmed(kind, oldVersion); expect(success).toHaveBeenCalledOnce(); expect((wrapper!.vm as unknown as { items: typeof doc[] }).items[0]?.version).toBe(doc.version + 1);
    if (kind === 'deleteVersion') expect((wrapper!.vm as unknown as { versionHistory: typeof oldVersion[] }).versionHistory).toEqual([]);
  });
  it('大小写等价历史版本使用目录中的原标识', async () => {
    await setup(); await call('openVersionHistory', { ...doc, id: doc.id.toUpperCase() }); await confirmed('deleteVersion', { ...oldVersion, id: oldVersion.id.toUpperCase() });
    expect(api.deleteDocumentVersion).toHaveBeenCalledExactlyOnceWith(doc.id, oldVersion.id, doc.version, expect.any(AbortSignal));
  });
});
