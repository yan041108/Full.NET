import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import AdministrativeRegionsView from './AdministrativeRegionsView.vue';
import { useSessionStore } from '../auth/session';
import { ElMessage, ElMessageBox } from 'element-plus';
import {
  applyAdministrativeRegionImport, previewAdministrativeRegionImport, getAdministrativeRegion, deleteAdministrativeRegion,
  listAdministrativeRegionChildren, getLatestAdministrativeRegionDatasetManifest
} from '../api/administrative-regions';

vi.mock('../api/administrative-regions', () => ({
  applyAdministrativeRegionImport: vi.fn(),
  createAdministrativeRegion: vi.fn(),
  deleteAdministrativeRegion: vi.fn(),
  getAdministrativeRegion: vi.fn(),
  getAdministrativeRegionTree: vi.fn(),
  getLatestAdministrativeRegionDatasetManifest: vi.fn(),
  listAdministrativeRegionChildren: vi.fn(),
  previewAdministrativeRegionImport: vi.fn(),
  updateAdministrativeRegion: vi.fn()
}));

const treeMock = vi.mocked(listAdministrativeRegionChildren);
const manifestMock = vi.mocked(getLatestAdministrativeRegionDatasetManifest);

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
  treeMock.mockResolvedValue([
    {
      id: '01912345-6789-7abc-8def-0123456789ab',
      parentId: null,
      code: '110000',
      name: '北京市',
      level: 1,
      displayOrder: 10,
      hasChildren: true
    }
  ]);
  return mount(AdministrativeRegionsView, { global: { plugins: [pinia] } });
}

describe('AdministrativeRegionsView', () => {
  beforeEach(() => {
    treeMock.mockReset();
    manifestMock.mockReset().mockResolvedValue(null);
    vi.mocked(previewAdministrativeRegionImport).mockReset();
    vi.mocked(applyAdministrativeRegionImport).mockReset();
  });

  it('hides mutating actions without permissions', async () => {
    const wrapper = mountWithPermissions(['regions.administrative_regions.manage']);
    await flushPromises();

    expect(wrapper.find('[data-testid="administrative-regions-action-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="administrative-regions-edit"]').exists()).toBe(false);
  });

  it('shows create action when create permission is granted', async () => {
    const wrapper = mountWithPermissions([
      'regions.administrative_regions.manage',
      'regions.administrative_regions.create'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="administrative-regions-action-create"]').exists()).toBe(true);
    expect(treeMock).not.toHaveBeenCalled();
    expect(wrapper.find('[data-testid="administrative-regions-tree-table"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it('通用区域读取与新增权限不能替代维护页权限', async () => {
    const wrapper = mountWithPermissions(['regions.administrative_regions.read', 'regions.administrative_regions.create']);
    await flushPromises();
    expect(treeMock).not.toHaveBeenCalled();
    expect(wrapper.find('[data-testid="administrative-regions-action-create"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it('确认删除期间刷新区域树会撤销原行操作', async () => {
    const wrapper = mountWithPermissions(['regions.administrative_regions.manage', 'regions.administrative_regions.read',
      'regions.administrative_regions.delete']);
    await flushPromises();
    const row = (await treeMock.mock.results[0]!.value)[0];
    vi.mocked(getAdministrativeRegion).mockResolvedValueOnce({ ...row, version: 1 });
    let accept!: () => void;
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockImplementationOnce(() =>
      new Promise(resolve => { accept = () => resolve('confirm' as never); }));
    try {
      await wrapper.get('[data-testid="administrative-regions-delete"]').trigger('click');
      await flushPromises();
      expect(confirm).toHaveBeenCalledOnce();
      wrapper.getComponent({ name: 'ArtTableHeader' }).vm.$emit('refresh');
      accept();
      await flushPromises();
      expect(deleteAdministrativeRegion).not.toHaveBeenCalled();
    } finally {
      confirm.mockRestore();
      wrapper.unmount();
    }
  });

  it('区域行的三个图标分别提供可读操作名称', async () => {
    const wrapper = mountWithPermissions([
      'regions.administrative_regions.manage',
      'regions.administrative_regions.read',
      'regions.administrative_regions.create',
      'regions.administrative_regions.update',
      'regions.administrative_regions.delete'
    ]);
    await flushPromises();
    expect(wrapper.get('[data-testid="administrative-regions-add-child"]').attributes('title')).toBe('新增下级区域');
    expect(wrapper.get('[data-testid="administrative-regions-edit"]').attributes('title')).toBe('编辑');
    expect(wrapper.get('[data-testid="administrative-regions-delete"]').attributes('title')).toBe('删除');
    wrapper.unmount();
  });

  it('清单请求失败时仍显示区域树，刷新后能识别尚未导入的空状态', async () => {
    manifestMock.mockRejectedValueOnce({ status: 404, code: 'route.not_found' });
    const wrapper = mountWithPermissions(['regions.administrative_regions.manage', 'regions.administrative_regions.read']);
    await flushPromises();
    expect(wrapper.text()).toContain('暂时无法读取数据集版本');
    expect(wrapper.text()).toContain('北京市');
    wrapper.findComponent({ name: 'ArtTableHeader' }).vm.$emit('refresh');
    await flushPromises();
    expect(wrapper.text()).toContain('尚未应用任何版本化区域数据集');
    wrapper.unmount();
  });

  it('loads only roots initially and children on expansion', async () => {
    const wrapper = mountWithPermissions(['regions.administrative_regions.manage', 'regions.administrative_regions.read']);
    await flushPromises();
    const initialCalls = treeMock.mock.calls.length;
    expect(initialCalls).toBeGreaterThanOrEqual(1);
    expect(treeMock.mock.calls.every(call => call[0] === undefined)).toBe(true);
    expect(treeMock.mock.calls[0]?.[0]).toBeUndefined();
    treeMock.mockResolvedValue([]);
    await wrapper.find('.el-table__expand-icon').trigger('click');
    await flushPromises();
    expect(treeMock).toHaveBeenCalledTimes(initialCalls + 1);
    expect(treeMock.mock.calls[initialCalls]?.[0]).toBe('01912345-6789-7abc-8def-0123456789ab');
    expect(wrapper.findComponent({ name: 'ElTable' }).props('lazy')).toBe(true);
    wrapper.unmount();
    expect(treeMock.mock.calls.some(call => call[1]?.aborted)).toBe(true);
  });

  it('discards children from an earlier refresh generation', async () => {
    const wrapper = mountWithPermissions(['regions.administrative_regions.manage', 'regions.administrative_regions.read']);
    await flushPromises();
    let complete!: (rows: Awaited<ReturnType<typeof listAdministrativeRegionChildren>>) => void;
    treeMock.mockImplementationOnce(() => new Promise(resolve => { complete = resolve; }));
    const table = wrapper.findComponent({ name: 'ElTable' });
    const resolve = vi.fn();
    const load = table.props('load') as (row: { id: string }, node: unknown, resolve: (rows: unknown[]) => void) => Promise<void>;
    const pending = load({ id: 'old-parent' }, {}, resolve);
    const signal = treeMock.mock.calls.at(-1)?.[1];
    wrapper.findComponent({ name: 'ArtTableHeader' }).vm.$emit('refresh');
    await flushPromises();
    expect(signal?.aborted).toBe(true);
    complete([{ id: 'late', parentId: 'old-parent', code: 'late', name: '过期节点', level: 2, displayOrder: 1, hasChildren: false }]);
    await pending;
    expect(resolve).toHaveBeenCalledWith([]);
    expect(wrapper.text()).not.toContain('过期节点');
    wrapper.unmount();
  });
});

describe('行政区域版本化数据集导入', () => {
  const permissions = ['regions.administrative_regions.read', 'regions.administrative_regions.manage', 'regions.administrative_regions.import'];
  const file = {
    datasetKey: 'test.regions', datasetVersion: '1.0.2', sourceDigest: 'digest-test',
    items: [{ code: '999999', name: '测试省', level: 1 }]
  };
  const preview = { added: file.items, updated: [], removed: [], skippedCount: 0, previewToken: 'A'.repeat(64) };
  const stale = { status: 409, code: 'regions.administrative_region_concurrency_conflict' };
  const manifest = {
    id: 'manifest-2', datasetKey: file.datasetKey, datasetVersion: file.datasetVersion, sourceDigest: file.sourceDigest,
    recordCount: 1, appliedAtUtc: '2026-12-12T10:00:00Z', appliedByUserId: 'admin'
  };
  const receipt = { addedCount: 1, updatedCount: 0, removedCount: 0, skippedCount: 0, manifest };
  const apply = vi.mocked(applyAdministrativeRegionImport);
  const inspect = vi.mocked(previewAdministrativeRegionImport);

  async function setup() {
    manifestMock.mockReset().mockResolvedValue(null);
    inspect.mockReset().mockResolvedValue(preview);
    apply.mockReset().mockResolvedValue(receipt);
    const wrapper = mountWithPermissions(permissions.slice());
    await flushPromises();
    const upload = wrapper.getComponent({ name: 'ElUpload' }).props('onChange') as
      (upload: { raw: { text: () => Promise<string> } }) => Promise<void>;
    const select = (data: unknown = file) => upload({ raw: { text: async () => JSON.stringify(data) } });
    const dialog = () => wrapper.findAllComponents({ name: 'ArtFormDialog' }).find(item =>
      item.props('confirmTestId') === 'administrative-regions-import-apply');
    return { wrapper, select, dialog };
  }

  it('缺失或无效版本不发送预览，选择有效文件后双击仅应用一次并按数据集键读回', async () => {
    const { wrapper, select, dialog } = await setup();
    await select({ ...file, datasetVersion: undefined });
    await select({ ...file, datasetVersion: 'import.2026-12-12' });
    expect(inspect).not.toHaveBeenCalled();
    await select();
    await flushPromises();
    expect(dialog()?.props('open')).toBe(true);
    manifestMock.mockResolvedValueOnce(manifest);
    dialog()!.vm.$emit('confirm');
    dialog()!.vm.$emit('confirm');
    await flushPromises();
    expect(apply).toHaveBeenCalledOnce();
    expect(inspect).toHaveBeenCalledOnce();
    expect(inspect.mock.calls[0][0]).toEqual({ ...file, mergeMode: 'merge' });
    expect(apply.mock.calls[0][0]).toEqual({ dataset: inspect.mock.calls[0][0], previewToken: preview.previewToken });
    expect(manifestMock.mock.calls.at(-1)?.[0]).toBe(file.datasetKey);
    expect(wrapper.text()).toContain(file.datasetVersion);
    expect(dialog()?.props('open')).toBe(false);
    wrapper.unmount();
  });

  it('条数相同但更新字段变化时不应用，重新审查后才能提交一次', async () => {
    const { wrapper, select, dialog } = await setup();
    const change = (field: string) => ({ ...preview, added: [], updated: [
      { code: file.items[0].code, name: file.items[0].name, changedFields: [field] }
    ] });
    inspect.mockResolvedValueOnce(change('zipCode')).mockResolvedValue({ ...change('parentCode'), previewToken: 'B'.repeat(64) });
    apply.mockRejectedValueOnce(stale).mockResolvedValueOnce({ ...receipt, addedCount: 0, updatedCount: 1 });
    await select();
    await flushPromises();
    dialog()!.vm.$emit('confirm');
    await flushPromises();
    expect(apply).toHaveBeenCalledOnce();
    expect(apply.mock.calls[0][0].previewToken).toBe(preview.previewToken);
    expect(dialog()?.props('open')).toBe(true);
    manifestMock.mockResolvedValueOnce(manifest);
    dialog()!.vm.$emit('confirm');
    await flushPromises();
    expect(inspect).toHaveBeenCalledTimes(2);
    expect(apply).toHaveBeenCalledTimes(2);
    expect(apply.mock.calls[1][0].previewToken).toBe('B'.repeat(64));
    expect(dialog()?.props('open')).toBe(false);
    wrapper.unmount();
  });

  it('已应用的版本冲突不会自动刷新预览或重试', async () => {
    const { wrapper, select, dialog } = await setup();
    await select();
    await flushPromises();
    apply.mockRejectedValueOnce({ status: 409, code: 'regions.administrative_region_dataset_version_exists' });
    dialog()!.vm.$emit('confirm');
    await flushPromises();
    expect(inspect).toHaveBeenCalledOnce();
    expect(apply).toHaveBeenCalledOnce();
    expect(dialog()?.props('open')).toBe(false);
    wrapper.unmount();
  });

  it('冲突刷新期间关闭弹窗，迟到的相同差异不能触发再次应用', async () => {
    const { wrapper, select, dialog } = await setup();
    await select();
    await flushPromises();
    let resolve!: (value: typeof preview) => void;
    inspect.mockImplementationOnce(() => new Promise(done => { resolve = done; }));
    apply.mockRejectedValueOnce(stale);
    dialog()!.vm.$emit('confirm');
    await flushPromises();
    dialog()!.vm.$emit('update:open', false);
    resolve(preview);
    await flushPromises();
    expect(apply).toHaveBeenCalledOnce();
    expect(dialog()?.props('open')).toBe(false);
    wrapper.unmount();
  });

  it('要求改密后已有区域导入预览不能再提交，恢复后也不自动应用', async () => {
    const { wrapper, select, dialog } = await setup();
    await select();
    await flushPromises();
    const session = useSessionStore();
    const oldDialog = dialog()!;
    session.currentUser!.passwordChangeRequired = true;
    oldDialog.vm.$emit('confirm');
    await flushPromises();
    expect(dialog()).toBeUndefined();
    expect(wrapper.find('[data-testid="administrative-regions-import-upload"]').exists()).toBe(false);
    session.currentUser!.passwordChangeRequired = false;
    await flushPromises();
    expect(apply).not.toHaveBeenCalled();
    expect(dialog()?.props('open')).not.toBe(true);
    wrapper.unmount();
  });

  it('取消预览后不能重复应用；撤权前的预览无权进入新会话', async () => {
    const { wrapper, select, dialog } = await setup();
    await select();
    await flushPromises();
    dialog()!.vm.$emit('update:open', false);
    dialog()!.vm.$emit('confirm');
    expect(apply).not.toHaveBeenCalled();
    let complete!: (value: typeof preview) => void;
    inspect.mockImplementationOnce(() => new Promise(resolve => { complete = resolve; }));
    const pending = select();
    await flushPromises();
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, permissions: permissions.slice(0, 2) };
    complete(preview);
    await pending;
    await flushPromises();
    expect(inspect.mock.calls.at(-1)?.[1]?.aborted).toBe(true);
    expect(dialog()).toBeUndefined();
    expect(wrapper.find('[data-testid="administrative-regions-import-upload"]').exists()).toBe(false);
    expect(apply).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it.each(['清单编号', '清单条数', '应用统计'])('%s 不符时提示刷新，关闭提交入口避免误重试', async mismatch => {
    const { wrapper, select, dialog } = await setup();
    const warn = vi.spyOn(ElMessage, 'warning');
    try {
      await select();
      await flushPromises();
      manifestMock.mockResolvedValueOnce({ ...manifest, id: mismatch === '清单编号' ? 'older' : manifest.id,
        recordCount: mismatch === '清单条数' ? 2 : 1 });
      if (mismatch === '应用统计') apply.mockResolvedValueOnce({ ...receipt, addedCount: 0, updatedCount: 1 });
      dialog()!.vm.$emit('confirm');
      await flushPromises();
      expect(warn).toHaveBeenCalledWith(expect.stringContaining('请刷新确认'));
      expect(dialog()?.props('open')).toBe(false);
      expect(apply).toHaveBeenCalledOnce();
    } finally {
      warn.mockRestore();
      wrapper.unmount();
    }
  });
});
