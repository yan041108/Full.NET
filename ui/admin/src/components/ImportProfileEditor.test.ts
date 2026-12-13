import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createOutputSession } from '../test/data-output-fixtures';
import { ElSelect, ElMessageBox, type MessageBoxData } from 'element-plus';
import { showSuccess } from '../feedback/fullNetMessage';
import Editor from './ImportProfileEditor.vue';
import * as api from '../api/import-profiles';
vi.mock('../api/import-profiles', async original => ({ ...await original<typeof api>(), listImportProfiles: vi.fn(), getImportProfile: vi.fn(), saveImportProfile: vi.fn(), deleteImportProfile: vi.fn() }));
vi.mock('../feedback/fullNetMessage', () => ({ showProblem: vi.fn(), showSuccess: vi.fn() }));
const id = '019bc2b1-2a40-7cc3-8992-a80de51bf330';
const summary = { id, name: '供应商格式', headerFingerprint: 'a'.repeat(64), isCompatible: true, createdAtUtc: '2026-11-03T00:00:00Z', updatedAtUtc: null, version: 2 };
const configuration = { headerColumns: ['code', 'name'], columns: [{ targetColumn: 'code', sourceHeader: '编号' }, { targetColumn: 'name', sourceHeader: '名称' }] };
const wrappers: VueWrapper[] = [];
async function render(permissions = ['read', 'create', 'update', 'delete']) {
  const { pinia, session } = createOutputSession(permissions.map(action => `import_export.import_profiles.${action}`));
  const wrapper = mount(Editor, { props: { schemaKey: 'source', worksheetKey: 'rows', headers: ['code', 'name'], active: true }, global: { plugins: [pinia] } });
  wrappers.push(wrapper); await flushPromises(); return { wrapper, session };
}
async function enable(wrapper: VueWrapper) { await wrapper.get('input[type="checkbox"]').setValue(true); await flushPromises(); }
async function select(wrapper: VueWrapper) { wrapper.findComponent(ElSelect).vm.$emit('change', id); await flushPromises(); }
beforeEach(() => {
  vi.mocked(api.listImportProfiles).mockReset().mockResolvedValue([summary]); vi.mocked(api.getImportProfile).mockReset().mockResolvedValue({ summary, configuration });
  vi.mocked(api.saveImportProfile).mockReset().mockResolvedValue({ summary: { ...summary, version: 3 }, configuration }); vi.mocked(api.deleteImportProfile).mockReset().mockResolvedValue(undefined);
});
afterEach(() => { wrappers.splice(0).forEach(wrapper => wrapper.unmount()); vi.restoreAllMocks(); vi.clearAllMocks(); });
it('恢复已保存映射，按版本更新并显示冻结约束', async () => {
  const { wrapper } = await render(); await enable(wrapper); await select(wrapper);
  expect(wrapper.get('[data-testid="import-profile-header-0"]').element).toHaveProperty('value', '编号');
  expect(wrapper.emitted('update:modelValue')?.at(-1)?.[0]).toEqual(configuration);
  vi.mocked(api.listImportProfiles).mockResolvedValueOnce([{ ...summary, version: 3 }]);
  await wrapper.get('[data-testid="import-profile-update"]').trigger('click'); await flushPromises();
  expect(showSuccess).toHaveBeenCalledTimes(1);
  expect(api.saveImportProfile).toHaveBeenCalledWith('source', 'rows', id, '供应商格式', configuration, 2, expect.any(AbortSignal));
  expect(wrapper.text()).toContain('任务创建后列映射已冻结');
});
it('来源变化取消旧元数据并清空选中映射', async () => {
  let resolve!: (value: Awaited<ReturnType<typeof api.getImportProfile>>) => void;
  vi.mocked(api.getImportProfile).mockImplementation(() => new Promise(done => { resolve = done; }));
  const { wrapper } = await render(); await enable(wrapper); wrapper.findComponent(ElSelect).vm.$emit('change', id); await flushPromises();
  const signal = vi.mocked(api.getImportProfile).mock.lastCall?.[4]; await wrapper.setProps({ worksheetKey: 'other' });
  expect(signal?.aborted).toBe(true); resolve({ summary, configuration }); await flushPromises();
  expect(wrapper.emitted('update:modelValue')?.at(-1)?.[0]).toBeUndefined(); expect(wrapper.find('input[type="checkbox"]').element).toHaveProperty('checked', false);
});
it('未知写入结果阻止重放，显式读取最新版本后才允许更新', async () => {
  const { wrapper } = await render(); await enable(wrapper); await select(wrapper);
  vi.mocked(api.saveImportProfile).mockRejectedValueOnce(new Error('timeout'));
  await wrapper.get('[data-testid="import-profile-update"]').trigger('click'); await flushPromises();
  expect(wrapper.get('[data-testid="import-profile-update"]').attributes('disabled')).toBeDefined();
  await wrapper.get('[data-testid="import-profile-update"]').trigger('click'); expect(api.saveImportProfile).toHaveBeenCalledTimes(1);
  vi.mocked(api.getImportProfile).mockResolvedValue({ summary: { ...summary, version: 4 }, configuration });
  await wrapper.get('[data-testid="import-profile-reload"]').trigger('click'); await flushPromises();
  await wrapper.get('[data-testid="import-profile-update"]').trigger('click'); await flushPromises();
  expect(vi.mocked(api.saveImportProfile).mock.lastCall?.[5]).toBe(4);
});
it('冲突后清空、重选和切换自定义模式均不能解除写入限制', async () => {
  const { wrapper } = await render(); await enable(wrapper); await select(wrapper);
  vi.mocked(api.saveImportProfile).mockRejectedValueOnce({ status: 409, title: '冲突' });
  await wrapper.get('[data-testid="import-profile-update"]').trigger('click'); await flushPromises();
  wrapper.getComponent(ElSelect).vm.$emit('change', undefined); await select(wrapper);
  await wrapper.get('input[type="checkbox"]').setValue(false); await enable(wrapper);
  expect(api.getImportProfile).toHaveBeenCalledTimes(1);
  expect(wrapper.get('[data-testid="import-profile-save"]').attributes('disabled')).toBeDefined();
});
it('失效配置可以修复，删除携带版本且不清除已编辑的映射', async () => {
  vi.mocked(api.getImportProfile).mockResolvedValue({ summary: { ...summary, isCompatible: false }, configuration: null });
  const { wrapper } = await render(); await enable(wrapper); await select(wrapper);
  expect(wrapper.text()).toContain('配置表头已变化');
  await wrapper.get('[data-testid="import-profile-header-0"]').setValue('编号');
  const confirm = vi.spyOn(ElMessageBox, 'confirm').mockRejectedValueOnce('cancel').mockResolvedValueOnce('confirm' as MessageBoxData);
  const remove = wrapper.get('[data-testid="import-profile-delete"]');
  await remove.trigger('click'); await flushPromises();
  expect(confirm.mock.calls[0]?.[0]).toContain('供应商格式');
  expect(confirm.mock.calls[0]?.[0]).toContain('版本 2');
  expect(api.deleteImportProfile).not.toHaveBeenCalled();
  vi.mocked(api.listImportProfiles).mockResolvedValueOnce([]);
  await remove.trigger('click'); await flushPromises();
  expect(api.deleteImportProfile).toHaveBeenCalledWith('source', 'rows', id, 2, expect.any(AbortSignal));
  expect(wrapper.emitted('update:modelValue')?.at(-1)?.[0]).toMatchObject({ columns: [{ targetColumn: 'code', sourceHeader: '编号' }, { targetColumn: 'name', sourceHeader: 'name' }] });
});
it('删除确认中切换工作表，旧确认不得删除新选择', async () => {
  let resolve!: (value: MessageBoxData) => void;
  vi.spyOn(ElMessageBox, 'confirm').mockReturnValue(new Promise(done => { resolve = done; }));
  const close = vi.spyOn(ElMessageBox, 'close');
  const { wrapper } = await render(); await enable(wrapper); await select(wrapper);
  await wrapper.get('[data-testid="import-profile-delete"]').trigger('click');
  await wrapper.setProps({ worksheetKey: 'other' }); await flushPromises(); await enable(wrapper); await select(wrapper);
  expect(close).toHaveBeenCalledTimes(1);
  resolve('confirm' as MessageBoxData); await flushPromises();
  expect(api.deleteImportProfile).not.toHaveBeenCalled();
});
it('提交后刷新失败保留回执和版本，读取成功前禁止再次写入', async () => {
  const { wrapper } = await render(); await enable(wrapper); await select(wrapper);
  vi.mocked(api.listImportProfiles).mockRejectedValueOnce({ status: 403, title: '禁止读取' });
  await wrapper.get('[data-testid="import-profile-update"]').trigger('click'); await flushPromises();
  expect(wrapper.text()).toContain('修改已生效');
  expect(wrapper.get('[data-testid="import-profile-delete"]').attributes('disabled')).toBeDefined();
  expect(wrapper.getComponent(ElSelect).props('disabled')).toBe(true);
  await wrapper.get('[data-testid="import-profile-reload"]').trigger('click'); await flushPromises();
  expect(wrapper.text()).toContain('修改已生效');
  const latest = { ...summary, version: 3 };
  vi.mocked(api.listImportProfiles).mockResolvedValueOnce([latest]);
  vi.mocked(api.getImportProfile).mockResolvedValueOnce({ summary: latest, configuration });
  await wrapper.get('[data-testid="import-profile-reload"]').trigger('click'); await flushPromises();
  expect(wrapper.text()).not.toContain('修改已生效');
  expect(wrapper.get('[data-testid="import-profile-delete"]').attributes('disabled')).toBeUndefined();
  expect(api.saveImportProfile).toHaveBeenCalledTimes(1);
});
it('租户上下文失效后取消未完成的写入，旧回执不触发回读或成功提示', async () => {
  let resolve!: (value: Awaited<ReturnType<typeof api.saveImportProfile>>) => void;
  vi.mocked(api.saveImportProfile).mockImplementationOnce(() => new Promise(done => { resolve = done; }));
  const { wrapper, session } = await render(); await enable(wrapper); await select(wrapper);
  await wrapper.get('[data-testid="import-profile-update"]').trigger('click');
  const signal = vi.mocked(api.saveImportProfile).mock.lastCall?.[6];
  session.currentUser = { ...session.currentUser!, scope: 'host', tenantId: null };
  resolve({ summary: { ...summary, version: 3 }, configuration }); await flushPromises();
  expect(signal?.aborted).toBe(true); expect(showSuccess).not.toHaveBeenCalled();
  expect(api.listImportProfiles).toHaveBeenCalledTimes(1);
  expect(wrapper.emitted('update:modelValue')?.at(-1)?.[0]).toBeUndefined();
});
it('低于列表版本的详情不得覆盖手工别名', async () => {
  const { wrapper } = await render(); await enable(wrapper);
  await wrapper.get('[data-testid="import-profile-header-0"]').setValue('自定义');
  vi.mocked(api.getImportProfile).mockResolvedValueOnce({ summary: { ...summary, version: 1 }, configuration });
  await select(wrapper);
  expect(wrapper.get('[data-testid="import-profile-header-0"]').element).toHaveProperty('value', '自定义');
  expect(wrapper.get('[data-testid="import-profile-save"]').attributes('disabled')).toBeDefined();
});
it('另存不能复用已列出的标识', async () => {
  const { wrapper } = await render(); await enable(wrapper); await select(wrapper);
  await wrapper.get('[data-testid="import-profile-save"]').trigger('click'); await flushPromises();
  expect(showSuccess).not.toHaveBeenCalled(); expect(api.listImportProfiles).toHaveBeenCalledTimes(1);
  expect(wrapper.get('[data-testid="import-profile-update"]').attributes('disabled')).toBeDefined();
});
it('无配置读取权限仍可显式编辑映射，不请求个人列表', async () => {
  const { wrapper } = await render([]); await enable(wrapper);
  expect(api.listImportProfiles).not.toHaveBeenCalled(); expect(wrapper.find('[data-testid="import-profile-save"]').exists()).toBe(false);
  await wrapper.get('[data-testid="import-profile-header-0"]').setValue('编号');
  expect(wrapper.emitted('update:modelValue')?.at(-1)?.[0]).toMatchObject({ columns: [{ targetColumn: 'code', sourceHeader: '编号' }, { targetColumn: 'name', sourceHeader: 'name' }] });
});
