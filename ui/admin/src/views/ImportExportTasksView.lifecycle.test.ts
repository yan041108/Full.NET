import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { ElButton, ElDrawer, ElMessage } from 'element-plus';
import ImportExportTasksView from './ImportExportTasksView.vue';
import ArtTableHeader from '../framework/art-design/components/ArtTableHeader.vue';
import * as api from '../api/import-export-tasks';
import { createOutputSession, deferred } from '../test/data-output-fixtures';
import { importTask } from '../test/task-lifecycle-fixtures';
vi.mock('../api/import-export-tasks', () => ({
  listStaticImportSchemas: vi.fn(), createImportExportTask: vi.fn(), downloadStaticImportTemplate: vi.fn(),
  listImportExportTasks: vi.fn(), getImportExportTask: vi.fn(), executeImportExportTask: vi.fn(),
  resumeImportExportTask: vi.fn(), retryImportExportTask: vi.fn(), cancelImportExportTask: vi.fn(), downloadImportExportTaskErrorReceipt: vi.fn()
}));
let wrapper: VueWrapper | undefined;
const read = 'import_export.import_tasks.read'; const execute = 'import_export.import_tasks.execute';
const other = { ...importTask, id: '019bc2b1-2a40-7cc3-8992-a80de51bf298', schemaDisplayName: '新任务' };
beforeEach(() => {
  vi.clearAllMocks();
  for (const operation of Object.values(api)) if (vi.isMockFunction(operation)) operation.mockReset();
  vi.mocked(api.listImportExportTasks).mockResolvedValue({ items: [importTask, other], page: 1, pageSize: 20, total: 2 });
  vi.mocked(api.getImportExportTask).mockImplementation(async id => id === other.id ? other : importTask);
});
afterEach(() => { wrapper?.unmount(); wrapper = undefined; vi.restoreAllMocks(); });
const setup = async (permissions = [read, execute]) => {
  const context = createOutputSession(permissions); wrapper = mount(ImportExportTasksView, {
    global: { plugins: [context.pinia], directives: { loading: {} } }
  });
  await flushPromises(); return context.session;
};
const detail = async (index = 0) => { await wrapper!.findAll('[data-testid="import-export-task-detail"]')[index]!.trigger('click'); await flushPromises(); };
describe('导入任务请求归属', () => {
  it('取消使用独立权限，执行权限不授予取消', async () => {
    const session = await setup(); await detail();
    expect(wrapper!.find('[data-testid="import-export-task-cancel"]').exists()).toBe(false);
    session.currentUser!.permissions = [read, 'import_export.import_tasks.cancel']; await flushPromises(); await detail();
    expect(wrapper!.find('[data-testid="import-export-task-cancel"]').exists()).toBe(true);
  });
  it.each(['executing', 'execution_succeeded', 'execution_failed', 'canceled'])('状态%s不得显示取消入口', async statusKey => {
    vi.mocked(api.getImportExportTask).mockResolvedValue({ ...importTask, statusKey });
    await setup([read, 'import_export.import_tasks.cancel']); await detail();
    expect(wrapper!.find('[data-testid="import-export-task-cancel"]').exists()).toBe(false);
  });
  it('取消等待中撤权同步中止，并忽略迟到终态', async () => {
    const pending = deferred<typeof importTask>(); vi.mocked(api.cancelImportExportTask).mockReturnValue(pending.promise);
    const success = vi.spyOn(ElMessage, 'success'); const session = await setup([read, 'import_export.import_tasks.cancel']); await detail();
    await wrapper!.get('[data-testid="import-export-task-cancel"]').trigger('click');
    await flushPromises();
    await wrapper!.get('[data-testid="import-cancel-confirm"]').trigger('click');
    session.currentUser!.permissions = [read];
    expect(vi.mocked(api.cancelImportExportTask).mock.calls[0]?.[2]?.aborted).toBe(true);
    pending.resolve({ ...importTask, statusKey: 'canceled' }); await flushPromises();
    expect(success).not.toHaveBeenCalled();
  });
  it('取消必须确认，放弃确认不发送请求', async () => {
    await setup([read, 'import_export.import_tasks.cancel']); await detail();
    await wrapper!.get('[data-testid="import-export-task-cancel"]').trigger('click'); await flushPromises();
    expect(api.cancelImportExportTask).not.toHaveBeenCalled();
    await wrapper!.get('[data-testid="import-cancel-dismiss"]').trigger('click'); await flushPromises();
    expect(api.cancelImportExportTask).not.toHaveBeenCalled();
  });
  it('确认期间切换任务关闭原确认，不取消新任务', async () => {
    await setup([read, 'import_export.import_tasks.cancel']); await detail();
    await wrapper!.get('[data-testid="import-export-task-cancel"]').trigger('click'); await flushPromises();
    await detail(1); expect(api.cancelImportExportTask).not.toHaveBeenCalled();
    expect(wrapper!.find('[data-testid="import-cancel-confirm"]').exists()).toBe(false);
  });
  it('确认期间撤权清空确认且没有副作用', async () => {
    const session = await setup([read, 'import_export.import_tasks.cancel']); await detail();
    await wrapper!.get('[data-testid="import-export-task-cancel"]').trigger('click'); await flushPromises();
    session.currentUser!.permissions = [read]; await flushPromises();
    expect(api.cancelImportExportTask).not.toHaveBeenCalled();
    expect(wrapper!.find('[data-testid="import-cancel-confirm"]').exists()).toBe(false);
  });
  it('关闭详情抽屉同步清空取消确认', async () => {
    await setup([read, 'import_export.import_tasks.cancel']); await detail();
    await wrapper!.get('[data-testid="import-export-task-cancel"]').trigger('click'); await flushPromises();
    wrapper!.getComponent(ElDrawer).vm.$emit('update:modelValue', false); await flushPromises();
    expect(api.cancelImportExportTask).not.toHaveBeenCalled();
    expect(wrapper!.find('[data-testid="import-cancel-confirm"]').exists()).toBe(false);
  });
  it('确认期间版本改变必须重新确认，不能发送旧意图', async () => {
    const current = { ...importTask }; vi.mocked(api.getImportExportTask).mockResolvedValue(current);
    const warning = vi.spyOn(ElMessage, 'warning');
    await setup([read, 'import_export.import_tasks.cancel']); await detail();
    await wrapper!.get('[data-testid="import-export-task-cancel"]').trigger('click'); await flushPromises();
    current.version = 2;
    await wrapper!.get('[data-testid="import-cancel-confirm"]').trigger('click'); await flushPromises();
    expect(api.cancelImportExportTask).not.toHaveBeenCalled(); expect(warning).toHaveBeenCalledOnce();
  });
  it('其他上传者的任务不提供错误回执，直接调用也不下载', async () => {
    const task = { ...importTask, requestedByUserId: other.id, hasErrorReceipt: true };
    vi.mocked(api.listImportExportTasks).mockResolvedValue({ items: [task], page: 1, pageSize: 20, total: 1 });
    vi.mocked(api.getImportExportTask).mockResolvedValue(task);
    await setup(); await detail();
    expect(wrapper!.find('[data-testid="import-export-task-error-receipt"]').exists()).toBe(false);
    await (wrapper!.vm as unknown as { downloadErrorReceipt(): Promise<void> }).downloadErrorReceipt();
    expect(api.downloadImportExportTaskErrorReceipt).not.toHaveBeenCalled();
  });
  it('源工作簿已释放时仍可显式下载原任务的错误回执', async () => {
    vi.mocked(api.getImportExportTask).mockResolvedValue({
      ...importTask, hasErrorReceipt: true,
      sourceRetention: { stateKey: 'released', expiresAtUtc: '2026-01-01T00:00:00Z', releasedAtUtc: '2026-01-02T00:00:00Z' }
    });
    const receipt = new Blob(['fixture']);
    vi.mocked(api.downloadImportExportTaskErrorReceipt).mockResolvedValue(receipt);
    const createUrl = vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:historical-receipt');
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});
    await setup([read]); await detail();
    expect(wrapper!.get('[data-testid="import-source-state"]').text()).toBe('源工作簿已清理');
    expect(api.downloadImportExportTaskErrorReceipt).not.toHaveBeenCalled();
    await wrapper!.get('[data-testid="import-export-task-error-receipt"]').trigger('click');
    await flushPromises();
    expect(api.downloadImportExportTaskErrorReceipt).toHaveBeenCalledExactlyOnceWith(importTask.id, expect.any(AbortSignal));
    expect(createUrl).toHaveBeenCalledOnce();
    expect(wrapper!.find('[data-testid="import-result-unavailable"]').exists()).toBe(false);
  });
  it('文件404显示结果不可用并停止重复下载，其他任务不受影响', async () => {
    vi.mocked(api.getImportExportTask).mockResolvedValue({ ...importTask, hasErrorReceipt: true });
    vi.mocked(api.downloadImportExportTaskErrorReceipt).mockRejectedValue({ title: 'missing', status: 404, code: 'files.file.not_found' });
    await setup(); await detail(); await wrapper!.get('[data-testid="import-export-task-error-receipt"]').trigger('click'); await flushPromises();
    expect(wrapper!.find('[data-testid="import-result-unavailable"]').exists()).toBe(true);
    expect(wrapper!.find('[data-testid="import-export-task-error-receipt"]').exists()).toBe(false);
    expect(api.downloadImportExportTaskErrorReceipt).toHaveBeenCalledOnce();
  });
  it('手动刷新允许重新检查不可用回执', async () => {
    vi.mocked(api.getImportExportTask).mockResolvedValue({ ...importTask, hasErrorReceipt: true });
    vi.mocked(api.downloadImportExportTaskErrorReceipt).mockRejectedValue({ title: 'missing', status: 404, code: 'files.file.not_found' });
    await setup(); await detail(); await wrapper!.get('[data-testid="import-export-task-error-receipt"]').trigger('click'); await flushPromises();
    wrapper!.getComponent(ArtTableHeader).vm.$emit('refresh'); await flushPromises();
    expect(wrapper!.find('[data-testid="import-result-unavailable"]').exists()).toBe(false);
    expect(wrapper!.find('[data-testid="import-export-task-error-receipt"]').exists()).toBe(true);
  });
  it('撤权前的迟到文件404不能污染恢复后的回执状态', async () => {
    vi.mocked(api.getImportExportTask).mockResolvedValue({ ...importTask, hasErrorReceipt: true });
    const pending = deferred<Blob>(); vi.mocked(api.downloadImportExportTaskErrorReceipt).mockReturnValue(pending.promise);
    const error = vi.spyOn(ElMessage, 'error'); const session = await setup(); await detail();
    await wrapper!.get('[data-testid="import-export-task-error-receipt"]').trigger('click');
    session.currentUser!.permissions = [read]; await flushPromises();
    session.currentUser!.permissions = [read, execute]; await flushPromises(); await detail();
    pending.reject({ title: 'missing', status: 404, code: 'files.file.not_found' }); await flushPromises();
    expect(wrapper!.find('[data-testid="import-result-unavailable"]').exists()).toBe(false);
    expect(wrapper!.find('[data-testid="import-export-task-error-receipt"]').exists()).toBe(true);
    expect(error).not.toHaveBeenCalled();
  });
  it('回执的403不误标成文件不可用，允许按当前权限重试', async () => {
    vi.mocked(api.getImportExportTask).mockResolvedValue({ ...importTask, hasErrorReceipt: true });
    vi.mocked(api.downloadImportExportTaskErrorReceipt).mockRejectedValue({ title: 'denied', status: 403, code: 'common.permission_denied' });
    await setup(); await detail(); await wrapper!.get('[data-testid="import-export-task-error-receipt"]').trigger('click'); await flushPromises();
    expect(wrapper!.find('[data-testid="import-result-unavailable"]').exists()).toBe(false);
    expect(wrapper!.find('[data-testid="import-export-task-error-receipt"]').exists()).toBe(true);
  });
  it('两个详情交错返回时只保留最后选择', async () => {
    const pending = deferred<typeof importTask>(); vi.mocked(api.getImportExportTask).mockReturnValueOnce(pending.promise).mockResolvedValueOnce(other);
    await setup(); await detail(); await detail(1); pending.resolve(importTask); await flushPromises();
    expect(wrapper!.getComponent(ElDrawer).text()).toContain('新任务');
    expect(vi.mocked(api.getImportExportTask).mock.calls[0]?.[1]?.aborted).toBe(true);
  });
  it('切换租户同步取消详情并忽略迟到结果', async () => {
    const pending = deferred<typeof importTask>(); vi.mocked(api.getImportExportTask).mockReturnValue(pending.promise);
    const session = await setup(); await detail(); session.currentUser!.tenantId = other.id;
    expect(vi.mocked(api.getImportExportTask).mock.calls[0]?.[1]?.aborted).toBe(true);
    pending.resolve(importTask); await flushPromises(); expect(wrapper!.find('[data-testid="import-export-task-execute"]').exists()).toBe(false);
  });
  it('选择另一个任务取消旧执行，迟到完成不覆盖新详情或通知成功', async () => {
    const pending = deferred<typeof importTask>(); vi.mocked(api.executeImportExportTask).mockReturnValue(pending.promise);
    const success = vi.spyOn(ElMessage, 'success'); await setup(); await detail();
    await wrapper!.get('[data-testid="import-export-task-execute"]').trigger('click'); await detail(1);
    pending.resolve({ ...importTask, schemaDisplayName: '迟到旧任务' }); await flushPromises();
    expect(wrapper!.getComponent(ElDrawer).text()).toContain('新任务');
    expect(success).not.toHaveBeenCalled(); expect(vi.mocked(api.executeImportExportTask).mock.calls[0]?.[1]?.aborted).toBe(true);
  });
  it('关闭抽屉立即取消详情；迟到失败不通知', async () => {
    const pending = deferred<typeof importTask>(); vi.mocked(api.getImportExportTask).mockReturnValue(pending.promise);
    const error = vi.spyOn(ElMessage, 'error'); await setup(); await detail();
    wrapper!.getComponent(ElDrawer).vm.$emit('update:modelValue', false);
    expect(vi.mocked(api.getImportExportTask).mock.calls[0]?.[1]?.aborted).toBe(true);
    pending.reject(new Error('late')); await flushPromises(); expect(error).not.toHaveBeenCalled();
  });
  it('恢复和重试共享互斥，失败后可以重新操作', async () => {
    const partial = { ...importTask, statusKey: 'execution_partial' }; vi.mocked(api.getImportExportTask).mockResolvedValue(partial);
    const pending = deferred<typeof importTask>(); vi.mocked(api.resumeImportExportTask).mockReturnValue(pending.promise);
    vi.mocked(api.retryImportExportTask).mockResolvedValue({ ...importTask, version: 2, statusKey: 'queued' }); await setup(); await detail();
    const buttons = wrapper!.findAllComponents(ElButton);
    buttons.find(button => button.attributes('data-testid') === 'import-export-task-resume')!.vm.$emit('click');
    buttons.find(button => button.attributes('data-testid') === 'import-export-task-retry')!.vm.$emit('click');
    expect(api.resumeImportExportTask).toHaveBeenCalledTimes(1); expect(api.retryImportExportTask).not.toHaveBeenCalled();
    pending.reject({ status: 409, code: 'import_export.task.state_conflict', title: 'Rejected' }); await flushPromises();
    await wrapper!.get('[data-testid="import-export-task-retry"]').trigger('click'); await flushPromises();
    expect(api.retryImportExportTask).toHaveBeenCalledTimes(1);
  });
  it('回执等待期间撤权不能下载；失败触发也释放 URL', async () => {
    vi.mocked(api.getImportExportTask).mockResolvedValue({ ...importTask, hasErrorReceipt: true });
    const pending = deferred<Blob>(); vi.mocked(api.downloadImportExportTaskErrorReceipt).mockReturnValueOnce(pending.promise).mockResolvedValue(new Blob(['fixture']));
    const createUrl = vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:fixture');
    const revokeUrl = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => {});
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => { throw new Error('blocked'); });
    const session = await setup(); await detail(); await wrapper!.get('[data-testid="import-export-task-error-receipt"]').trigger('click');
    session.currentUser!.permissions = [read]; pending.resolve(new Blob(['private'])); await flushPromises();
    expect(createUrl).not.toHaveBeenCalled();
    session.currentUser!.permissions = [read, execute]; await flushPromises(); await detail();
    await wrapper!.get('[data-testid="import-export-task-error-receipt"]').trigger('click'); await flushPromises();
    expect(revokeUrl).toHaveBeenCalledOnce();
  });
  it('离开页面取消列表并忽略迟到失败', async () => {
    const pending = deferred<{ items: typeof importTask[]; page: number; pageSize: number; total: number }>();
    vi.mocked(api.listImportExportTasks).mockReturnValue(pending.promise); await setup([read]); wrapper!.unmount(); wrapper = undefined;
    expect(vi.mocked(api.listImportExportTasks).mock.calls[0]?.[1]?.aborted).toBe(true);
    pending.reject(new Error('late')); await flushPromises();
  });
});
