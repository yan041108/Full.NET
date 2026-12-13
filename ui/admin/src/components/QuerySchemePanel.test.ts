import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createOutputSession } from '../test/data-output-fixtures';
import { ElMessageBox, type MessageBoxData } from 'element-plus';
import QuerySchemePanel from './QuerySchemePanel.vue';
import type { SavedQueryConfiguration } from '@fullnet/client-contracts';
const api = vi.hoisted(() => ({ getQuerySchemeSchema: vi.fn(), listQuerySchemes: vi.fn(), getQueryScheme: vi.fn(), saveQueryScheme: vi.fn(),
  deleteQueryScheme: vi.fn(), shareQueryScheme: vi.fn(), getDefaultQueryScheme: vi.fn(), setDefaultQueryScheme: vi.fn() }));
vi.mock('../api/query-schemes', () => api);
const wrappers: VueWrapper[] = [], user = '019a45b7-2356-7000-8000-000000000001', id = '019a45b7-2356-7000-8000-000000000002', other = '019a45b7-2356-7000-8000-000000000003';
const business = 'enterprise_request.enterprise_requests.read', grid = 'enterprise_request.enterprise_requests';
const permissions = [business, ...['read', 'create', 'update', 'delete', 'share', 'set_default'].map(value => 'settings.query_schemes.' + value)];
const configuration = (): SavedQueryConfiguration => ({ filters: [], sortBy: 'id', descending: false, columns: [{ columnKey: 'title', order: 0, visible: true, width: null, fixed: null }] });
const schema = { gridKey: grid, schemaVersion: 1, readPermission: business, supportsHost: false, supportsTenant: true,
  filters: [{ fieldKey: 'title', maxLength: 200 }], sortKeys: ['id', 'title'], columnKeys: ['title'] };
const detail = (extra = {}, config = configuration()) => ({ summary: { id, ownerUserId: user, name: 'Saved', schemaVersion: 1, isShared: false,
  isCompatible: true, version: 1, createdAtUtc: '2026-11-03T00:00:00Z', updatedAtUtc: null, ...extra }, configuration: config });
const page = (items: unknown[] = [], nextCursor: string | null = null) => ({ items, nextCursor, hasMore: nextCursor !== null });
function render(codes = permissions) {
  const { pinia, session } = createOutputSession(codes);
  session.currentUser = { ...session.currentUser!, id: user };
  const wrapper = mount(QuerySchemePanel, { props: { gridKey: grid, businessPermission: business, active: true, defaults: configuration, fieldLabel: key => key },
    global: { plugins: [pinia] } }); wrappers.push(wrapper); return { wrapper, session };
}
beforeEach(() => { Object.values(api).forEach(mock => mock.mockReset()); api.getQuerySchemeSchema.mockResolvedValue(schema);
  api.listQuerySchemes.mockResolvedValue(page()); api.getDefaultQueryScheme.mockResolvedValue({ scheme: null, version: 0, isUnavailable: false }); api.getQueryScheme.mockResolvedValue(detail()); });
afterEach(() => { wrappers.splice(0).forEach(wrapper => wrapper.unmount()); vi.restoreAllMocks(); });
async function choose(wrapper: VueWrapper, target = id) {
  const select = wrapper.getComponent('[data-testid="query-scheme-select"]') as VueWrapper; select.vm.$emit('update:modelValue', target); select.vm.$emit('change', target); await flushPromises();
}
describe('受控查询方案面板', () => {
  it('初始默认从服务器恢复，并将受控配置交给原业务列表', async () => {
    const value = configuration(); value.filters = [{ fieldKey: 'title', operatorKey: 'contains', value: 'Literal' }];
    api.getDefaultQueryScheme.mockResolvedValue({ scheme: detail({}, value), version: 2, isUnavailable: false });
    const { wrapper } = render(); await flushPromises(); expect(wrapper.emitted('apply')?.[0]?.[0]).toEqual(value);
    expect((wrapper.get('[data-testid="query-scheme-name"]').element as HTMLInputElement).value).toBe('Saved'); expect(wrapper.emitted('ready')).toHaveLength(1);
  });
  it('新建保存受控条件及零版本，修改保留原方案版本', async () => {
    api.saveQueryScheme.mockImplementation((_grid, _id, body) => Promise.resolve(detail({ name: body.name, version: body.version + 1 }, body.configuration)));
    const { wrapper } = render(); await flushPromises();
    await wrapper.get('[data-testid="query-scheme-name"]').setValue('Private');
    await wrapper.get('[data-testid="query-scheme-filter-title"]').setValue('Needle');
    await wrapper.get('[data-testid="query-scheme-save-new"]').trigger('click'); await flushPromises();
    expect(api.saveQueryScheme.mock.calls[0]!.slice(0, 2)).toEqual([grid, undefined]);
    expect(api.saveQueryScheme.mock.calls[0]![2]).toMatchObject({ name: 'Private', version: 0, schemaVersion: 1, configuration: { filters: [{ fieldKey: 'title', operatorKey: 'contains', value: 'Needle' }] } });
    await wrapper.get('[data-testid="query-scheme-update"]').trigger('click'); await flushPromises(); expect(api.saveQueryScheme.mock.lastCall![1]).toBe(id); expect(api.saveQueryScheme.mock.lastCall![2].version).toBe(1);
  });
  it('共享者不取得创建者的编辑、删除及共享资格', async () => {
    api.getQueryScheme.mockResolvedValue(detail({ ownerUserId: other, isShared: true })); const { wrapper } = render(); await flushPromises(); await choose(wrapper);
    for (const action of ['update', 'delete', 'share']) expect(wrapper.find(`[data-testid="query-scheme-${action}"]`).exists()).toBe(false);
    expect(wrapper.find('[data-testid="query-scheme-save-new"]').exists()).toBe(true);
  });
  it('仅有读取权限时隐藏写动作，但允许使用已有查询条件', async () => {
    const { wrapper } = render([business, 'settings.query_schemes.read']); await flushPromises();
    expect(wrapper.find('[data-testid="query-scheme-save-new"]').exists()).toBe(false); expect(wrapper.get('[data-testid="query-scheme-apply"]').attributes('disabled')).toBeUndefined();
  });
  it('版本冲突保留输入并禁止重复提交，显式刷新后才能再操作', async () => {
    api.getDefaultQueryScheme.mockResolvedValue({ scheme: detail(), version: 1, isUnavailable: false });
    api.saveQueryScheme.mockRejectedValue({ status: 409, code: 'settings.query_scheme.version_conflict', title: 'Conflict' });
    const { wrapper } = render(); await flushPromises(); await wrapper.get('[data-testid="query-scheme-name"]').setValue('Retained');
    await wrapper.get('[data-testid="query-scheme-update"]').trigger('click'); await flushPromises();
    expect((wrapper.get('[data-testid="query-scheme-name"]').element as HTMLInputElement).value).toBe('Retained');
    expect(wrapper.get('[data-testid="query-scheme-update"]').attributes('disabled')).toBeDefined(); expect(wrapper.text()).toContain('输入已保留');
    await wrapper.get('[data-testid="query-scheme-update"]').trigger('click'); expect(api.saveQueryScheme).toHaveBeenCalledTimes(1);
    await wrapper.get('[data-testid="query-scheme-refresh"]').trigger('click'); await flushPromises(); expect(api.saveQueryScheme).toHaveBeenCalledTimes(1);
  });
  it('冲突后清空或切换选择不能绕过刷新，原输入和目标保留', async () => {
    api.getDefaultQueryScheme.mockResolvedValue({ scheme: detail(), version: 1, isUnavailable: false });
    api.saveQueryScheme.mockRejectedValue({ status: 409, code: 'settings.query_scheme.version_conflict', title: 'Conflict' });
    const { wrapper } = render(); await flushPromises();
    await wrapper.get('[data-testid="query-scheme-name"]').setValue('保留的名称');
    await wrapper.get('[data-testid="query-scheme-update"]').trigger('click'); await flushPromises();
    await choose(wrapper, ''); await choose(wrapper, other);
    expect(api.getQueryScheme).not.toHaveBeenCalled();
    expect(wrapper.get<HTMLInputElement>('[data-testid="query-scheme-name"]').element.value).toBe('保留的名称');
    expect(wrapper.get('[data-testid="query-scheme-update"]').attributes('disabled')).toBeDefined();
    expect(wrapper.get('[data-testid="query-scheme-save-new"]').attributes('disabled')).toBeDefined();
  });
  it('设置默认只更新个人默认，保留未提交的筛选和名称', async () => {
    api.setDefaultQueryScheme.mockResolvedValue({ scheme: detail(), version: 1, isUnavailable: false });
    const { wrapper } = render(); await flushPromises(); await choose(wrapper);
    await wrapper.get('[data-testid="query-scheme-name"]').setValue('正在编辑');
    await wrapper.get('[data-testid="query-scheme-filter-title"]').setValue('未提交条件');
    const count = wrapper.emitted('apply')!.length;
    api.getDefaultQueryScheme.mockResolvedValue({ scheme: detail(), version: 1, isUnavailable: false });
    await wrapper.get('[data-testid="query-scheme-set-default"]').trigger('click'); await flushPromises();
    expect(api.setDefaultQueryScheme).toHaveBeenCalledWith(grid, id, 0, expect.any(AbortSignal));
    expect(wrapper.get<HTMLInputElement>('[data-testid="query-scheme-name"]').element.value).toBe('正在编辑');
    expect(wrapper.get<HTMLInputElement>('[data-testid="query-scheme-filter-title"]').element.value).toBe('未提交条件');
    expect(wrapper.emitted('apply')).toHaveLength(count);
    expect(wrapper.get('[data-testid="query-scheme-clear-default"]').attributes('disabled')).toBeUndefined();
  });
  it.each(['目标', '所有者', '版本', '共享状态', '名称', '条件'])('保存回执的%s不符时拒绝替换当前方案，保留输入', async mismatch => {
    const { wrapper } = render(); await flushPromises(); await choose(wrapper);
    const reply = detail({ version: 2, name: '编辑中' });
    if (mismatch === '目标') reply.summary.id = other;
    if (mismatch === '所有者') reply.summary.ownerUserId = other;
    if (mismatch === '版本') reply.summary.version = 1;
    if (mismatch === '共享状态') reply.summary.isShared = true;
    if (mismatch === '名称') reply.summary.name = '错误的标题';
    if (mismatch === '条件') reply.configuration.descending = true;
    api.saveQueryScheme.mockResolvedValue(reply);
    await wrapper.get('[data-testid="query-scheme-name"]').setValue('编辑中');
    const count = wrapper.emitted('apply')!.length;
    await wrapper.get('[data-testid="query-scheme-update"]').trigger('click'); await flushPromises();
    expect(wrapper.emitted('apply')).toHaveLength(count);
    expect(wrapper.text()).toContain('输入已保留');
    expect(wrapper.get<HTMLInputElement>('[data-testid="query-scheme-name"]').element.value).toBe('编辑中');
    expect(wrapper.get('[data-testid="query-scheme-update"]').attributes('disabled')).toBeDefined();
  });

  it.each([{ id: other }, { ownerUserId: other }, { version: 1 }, { isShared: false }])('错误共享回执 %j 不改变共享状态或编辑版本', async invalid => {
    const { wrapper } = render(); await flushPromises(); await choose(wrapper);
    api.shareQueryScheme.mockResolvedValue(detail({ version: 2, isShared: true, ...invalid }));
    await wrapper.get('[data-testid="query-scheme-share"]').trigger('click'); await flushPromises();
    expect(wrapper.get('[data-testid="query-scheme-share"]').text()).toBe('共享给当前租户');
    expect(wrapper.get('[data-testid="query-scheme-update"]').attributes('disabled')).toBeDefined();
    expect(wrapper.text()).toContain('输入已保留');
  });

  it('共享后撤销使用最新版本，名称草稿不被覆盖', async () => {
    const { wrapper } = render(); await flushPromises(); await choose(wrapper);
    api.shareQueryScheme.mockResolvedValueOnce(detail({ version: 2, isShared: true })).mockResolvedValueOnce(detail({ version: 3 }));
    await wrapper.get('[data-testid="query-scheme-name"]').setValue('新草稿');
    const share = wrapper.get('[data-testid="query-scheme-share"]');
    await share.trigger('click'); await flushPromises();
    expect(share.text()).toBe('撤销共享');
    await share.trigger('click'); await flushPromises();
    expect(api.shareQueryScheme.mock.calls.map(call => call.slice(0, 4))).toEqual([[grid, id, true, 1], [grid, id, false, 2]]);
    expect(wrapper.get<HTMLInputElement>('[data-testid="query-scheme-name"]').element.value).toBe('新草稿');
  });

  it.each([
    { scheme: detail({ id: other }), version: 1 },
    { scheme: detail({ version: 2 }), version: 1 },
    { scheme: detail(), version: 0 }
  ])('默认回执指向其他目标或版本时不升级草稿', async result => {
    const { wrapper } = render(); await flushPromises(); await choose(wrapper);
    api.setDefaultQueryScheme.mockResolvedValue({ ...result, isUnavailable: false });
    await wrapper.get('[data-testid="query-scheme-set-default"]').trigger('click'); await flushPromises();
    expect(wrapper.text()).toContain('输入已保留');
    expect(wrapper.find('[data-testid="query-scheme-clear-default"]').exists()).toBe(false);
  });

  it('重复设置当前默认允许版本不变，清除时校验个人默认版本', async () => {
    const initial = { scheme: detail(), version: 4, isUnavailable: false };
    const cleared = { scheme: null, version: 5, isUnavailable: false };
    api.getDefaultQueryScheme.mockResolvedValue(initial);
    api.setDefaultQueryScheme.mockResolvedValueOnce(initial).mockResolvedValueOnce(cleared);
    const { wrapper } = render(); await flushPromises();
    await wrapper.get('[data-testid="query-scheme-set-default"]').trigger('click'); await flushPromises();
    api.getDefaultQueryScheme.mockResolvedValue(cleared);
    await wrapper.get('[data-testid="query-scheme-clear-default"]').trigger('click'); await flushPromises();
    expect(api.setDefaultQueryScheme.mock.calls.map(call => call.slice(0, 3))).toEqual([[grid, id, 4], [grid, null, 4]]);
    expect(wrapper.find('[data-testid="query-scheme-clear-default"]').exists()).toBe(false);
    expect(wrapper.get('[data-testid="query-scheme-update"]').attributes('disabled')).toBeUndefined();
  });

  it('写入成功后回读被拒绝，提示已完成并阻止再次新建', async () => {
    const { wrapper } = render(); await flushPromises();
    api.saveQueryScheme.mockResolvedValue(detail());
    api.listQuerySchemes.mockRejectedValueOnce({ code: 'access.denied', status: 403 });
    await wrapper.get('[data-testid="query-scheme-name"]').setValue('Saved');
    const save = wrapper.get('[data-testid="query-scheme-save-new"]');
    await save.trigger('click'); await flushPromises();
    expect(wrapper.text()).toContain('操作已完成');
    expect(save.attributes('disabled')).toBeDefined();
    await save.trigger('click'); expect(api.saveQueryScheme).toHaveBeenCalledOnce();
  });

  it('删除确认显示已保存标题和版本，取消不写，重新确认后仅删除目标版本', async () => {
    const dialog = vi.spyOn(ElMessageBox, 'confirm').mockRejectedValueOnce('cancel').mockResolvedValueOnce('confirm' as MessageBoxData);
    api.getQueryScheme.mockResolvedValue(detail({ version: 7 }));
    const { wrapper } = render(); await flushPromises(); await choose(wrapper);
    await wrapper.get('[data-testid="query-scheme-name"]').setValue('草稿');
    const remove = wrapper.get('[data-testid="query-scheme-delete"]');
    await remove.trigger('click'); await flushPromises();
    expect(dialog.mock.calls[0]![0]).toBe('确定删除“Saved”（版本 7）吗？');
    expect(api.deleteQueryScheme).not.toHaveBeenCalled();
    await remove.trigger('click'); await flushPromises();
    expect(api.deleteQueryScheme).toHaveBeenCalledOnce();
    expect(api.deleteQueryScheme).toHaveBeenCalledWith(grid, id, 7, expect.any(AbortSignal));
    expect(wrapper.find('[data-testid="query-scheme-delete"]').exists()).toBe(false);
  });

  it.each(['切换租户', '撤权', '强制改密'])('删除确认期间%s立即关闭弹窗，迟到确认不会执行删除', async reason => {
    let confirm!: (value: MessageBoxData) => void;
    vi.spyOn(ElMessageBox, 'confirm').mockReturnValue(new Promise(resolve => { confirm = resolve; }));
    const close = vi.spyOn(ElMessageBox, 'close');
    const { wrapper, session } = render(); await flushPromises(); await choose(wrapper);
    await wrapper.get('[data-testid="query-scheme-delete"]').trigger('click');
    if (reason === '切换租户') session.switching = true;
    else if (reason === '撤权') session.currentUser!.permissions = permissions.filter(code => !code.endsWith('.delete'));
    else session.currentUser!.passwordChangeRequired = true;
    expect(close).toHaveBeenCalledOnce();
    confirm('confirm' as MessageBoxData); await flushPromises();
    expect(api.deleteQueryScheme).not.toHaveBeenCalled();
  });

  it('不接受其他人的私有方案或者包含未登记字段的响应', async () => {
    const { wrapper } = render(); await flushPromises(); await choose(wrapper);
    const invalid = configuration();
    invalid.filters = [{ fieldKey: 'unknown', operatorKey: 'contains', value: 'invalid' }];
    api.getQueryScheme.mockResolvedValueOnce(detail({ id: other, ownerUserId: other, name: '未共享' }))
      .mockResolvedValueOnce(detail({ id: other, name: '未登记字段' }, invalid));
    const count = wrapper.emitted('apply')!.length;
    await choose(wrapper, other); await choose(wrapper, other);
    expect(wrapper.get<HTMLInputElement>('[data-testid="query-scheme-name"]').element.value).toBe('Saved');
    expect(wrapper.emitted('apply')).toHaveLength(count);
  });

  it('旧 Schema 不能应用，创建者可修正为当前结构后保存', async () => {
    api.getQueryScheme.mockResolvedValue({ ...detail({ schemaVersion: 99, isCompatible: false }), configuration: null });
    api.saveQueryScheme.mockResolvedValue(detail({ version: 2 })); const { wrapper } = render(); await flushPromises(); await choose(wrapper);
    expect(wrapper.get('[data-testid="query-scheme-apply"]').attributes('disabled')).toBeDefined(); expect(wrapper.text()).toContain('不能应用');
    await wrapper.get('[data-testid="query-scheme-update"]').trigger('click'); await flushPromises(); expect(api.saveQueryScheme.mock.lastCall![2].schemaVersion).toBe(1);
    expect(wrapper.get('[data-testid="query-scheme-apply"]').attributes('disabled')).toBeUndefined();
  });
  it('两个列表保留自己的游标，不继承其他列表的位置', async () => {
    api.listQuerySchemes.mockImplementation((_grid, shared, cursor) => Promise.resolve(page([], cursor ? null : shared ? 'shared-next' : 'mine-next')));
    const { wrapper } = render(); await flushPromises();
    await wrapper.get('[data-testid="query-scheme-mine-next"]').trigger('click'); await flushPromises();
    expect(api.listQuerySchemes.mock.lastCall?.slice(0, 3)).toEqual([grid, false, 'mine-next']);
    await wrapper.get('[data-testid="query-scheme-shared-next"]').trigger('click'); await flushPromises();
    expect(api.listQuerySchemes.mock.lastCall?.slice(0, 3)).toEqual([grid, true, 'shared-next']);
    await wrapper.get('[data-testid="query-scheme-mine-previous"]').trigger('click'); await flushPromises();
    expect(api.listQuerySchemes.mock.lastCall?.slice(0, 3)).toEqual([grid, false, undefined]);
  });
  it.each(['mine', 'shared'])('%s 翻页失败保留原位置，向前或向后重试都不跳页', async source => {
    const shared = source === 'shared';
    const first = detail(shared ? { ownerUserId: other, isShared: true } : {}).summary;
    const second = { ...first, id: other, name: 'Second' };
    const original = page([first], 'next');
    api.listQuerySchemes.mockImplementation((_grid, target) => Promise.resolve(target === shared ? original : page()));
    const { wrapper } = render(); await flushPromises();
    const next = wrapper.get('[data-testid="query-scheme-' + source + '-next"]');
    const previous = wrapper.get('[data-testid="query-scheme-' + source + '-previous"]');
    const failure = { status: 503, code: 'unavailable', title: '暂不可用' };
    api.listQuerySchemes.mockRejectedValueOnce(failure);
    await next.trigger('click'); await flushPromises();
    expect(previous.attributes('disabled')).toBeDefined();
    expect(wrapper.text()).toContain(failure.title);
    api.listQuerySchemes.mockResolvedValueOnce(page([second]));
    await next.trigger('click'); await flushPromises();
    expect(wrapper.text()).not.toContain(failure.title);
    expect(previous.attributes('disabled')).toBeUndefined();
    expect(next.attributes('disabled')).toBeDefined();
    api.listQuerySchemes.mockRejectedValueOnce(failure);
    await previous.trigger('click'); await flushPromises();
    expect(previous.attributes('disabled')).toBeUndefined();
    await previous.trigger('click'); await flushPromises();
    expect(previous.attributes('disabled')).toBeDefined();
    expect(next.attributes('disabled')).toBeUndefined();
    expect(api.listQuerySchemes.mock.calls.slice(2).map(call => call.slice(1, 3))).toEqual([
      [shared, 'next'], [shared, 'next'], [shared, undefined], [shared, undefined]
    ]);
  });

  it('下一页返回重复游标或错误归属时不接收结果，也不改变翻页位置', async () => {
    api.listQuerySchemes.mockResolvedValueOnce(page([detail().summary], 'next'));
    const { wrapper } = render(); await flushPromises();
    const next = wrapper.get('[data-testid="query-scheme-mine-next"]');
    const previous = wrapper.get('[data-testid="query-scheme-mine-previous"]');
    for (const bad of [page([detail().summary], 'next'), page([detail({ ownerUserId: other }).summary])]) {
      api.listQuerySchemes.mockResolvedValueOnce(bad);
      await next.trigger('click'); await flushPromises();
      expect(previous.attributes('disabled')).toBeDefined();
      expect(next.attributes('disabled')).toBeUndefined();
      expect(wrapper.text()).toContain('查询方案未能完成');
    }
  });

  it('选择读取失败恢复原目标，不能把旧表单写到新目标', async () => {
    api.getDefaultQueryScheme.mockResolvedValue({ scheme: detail(), version: 0, isUnavailable: false }); api.getQueryScheme.mockRejectedValue({ status: 404, title: 'Withdrawn' });
    api.saveQueryScheme.mockResolvedValue(detail({ version: 2 })); const { wrapper } = render(); await flushPromises(); await choose(wrapper, other);
    const select = wrapper.getComponent('[data-testid="query-scheme-select"]') as VueWrapper; expect((select.props() as { modelValue?: string }).modelValue).toBe(id);
    await wrapper.get('[data-testid="query-scheme-update"]').trigger('click'); await flushPromises(); expect(api.saveQueryScheme.mock.lastCall![1]).toBe(id);
  });
  it('默认撤销或目录故障明确反馈，仍通知父列表结束初始化', async () => {
    api.getDefaultQueryScheme.mockResolvedValue({ scheme: null, version: 1, isUnavailable: true }); const { wrapper } = render(); await flushPromises(); expect(wrapper.text()).toContain('原默认方案');
    api.getQuerySchemeSchema.mockRejectedValue(new Error('offline')); await wrapper.get('[data-testid="query-scheme-refresh"]').trigger('click'); await flushPromises(); expect(wrapper.emitted('ready')).toHaveLength(2);
  });
  it('切换上下文取消在途写入，迟到结果不进入新身份，不自动重放', async () => {
    let resolve!: (value: unknown) => void; api.saveQueryScheme.mockImplementation(() => new Promise(done => { resolve = done; }));
    const { wrapper, session } = render(); await flushPromises(); await wrapper.get('[data-testid="query-scheme-name"]').setValue('Pending');
    await wrapper.get('[data-testid="query-scheme-save-new"]').trigger('click'); await flushPromises(); const count = wrapper.emitted('apply')!.length;
    const signal = api.saveQueryScheme.mock.calls[0]![3] as AbortSignal; session.switching = true; await flushPromises(); expect(signal.aborted).toBe(true);
    resolve(detail()); await flushPromises(); expect(wrapper.emitted('apply')).toHaveLength(count); expect(api.saveQueryScheme).toHaveBeenCalledTimes(1);
  });
});
