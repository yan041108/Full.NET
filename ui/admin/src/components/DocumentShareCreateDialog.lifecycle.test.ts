import * as feedback from '../feedback/fullNetMessage';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { ElInput } from 'element-plus';
import DocumentShareCreateDialog from './DocumentShareCreateDialog.vue';
import ArtFormDialog from '../framework/art-design/components/ArtFormDialog.vue';
import * as shares from '../api/document-shares';
import { listDocumentItems } from '../api/host-document-items';
import { createShareSession, documentShare as share, shareDocument as doc } from '../test/document-share-fixtures';
import { deferred } from '../test/data-output-fixtures';
vi.mock('../api/document-shares', () => ({ createDocumentShare: vi.fn(), batchCreateDocumentShares: vi.fn() }));
vi.mock('../api/host-document-items', () => ({ listDocumentItems: vi.fn() }));
let wrapper: VueWrapper | undefined;
const read = 'document.host_shares.read', create = 'document.host_shares.create', docs = 'document.host_documents.read';
beforeEach(() => { sessionStorage.clear(); vi.resetAllMocks(); vi.mocked(listDocumentItems).mockResolvedValue({ items: [doc], page: 1, pageSize: 100, total: 1 }); vi.mocked(shares.createDocumentShare).mockResolvedValue(share); });
afterEach(() => { wrapper?.unmount(); wrapper = undefined; vi.restoreAllMocks(); });
const setup = async (preset = true, permissions = [read, create, docs], initialOpen = false) => { const context = createShareSession(permissions); wrapper = mount(DocumentShareCreateDialog, { props: { open: initialOpen, presetDocument: preset ? doc : null }, global: { plugins: [context.pinia], stubs: { ElDialog: { props: ['modelValue'], template: '<div v-if="modelValue"><slot/><slot name="footer"/></div>' } } } }); if (!initialOpen)
    await wrapper!.setProps({ open: true }); await flushPromises(); return context.session; };
const submit = () => wrapper!.getComponent(ArtFormDialog).vm.$emit('confirm');
describe('文档分享创建请求归属', () => {
    it.each(['        ', 'short', ' Password', 'Password ', 'x'.repeat(129)])('不将非法口令改为无保护或其他口令 %s', async password => {
        await setup();
        await wrapper!.findAllComponents(ElInput)[1]!.setValue(password);
        submit();
        expect(shares.createDocumentShare).not.toHaveBeenCalled();
    });
    it('没有文档库读取时解释原因且无法手填标识绕过选择', async () => {
        await setup(false, [read, create]);
        expect(wrapper!.text()).toContain('文档库读取权限');
        expect(listDocumentItems).not.toHaveBeenCalled();
        (wrapper!.vm as unknown as { editorForm: { documentId: string } }).editorForm.documentId = doc.id;
        submit();
        expect(shares.createDocumentShare).not.toHaveBeenCalled();
    });
    it('已发布筛选、翻页重试及逐项复核，拒绝未加载或不可分享的标识', async () => {
        const invalid = [{ ...doc, status: 0 }, { ...doc, status: 2 }, { ...doc, currentVersion: null },
            { ...doc, deletedAtUtc: doc.createdAtUtc }, { ...doc, currentVersion: { ...doc.currentVersion, id: 'bad' } }];
        vi.mocked(listDocumentItems)
            .mockResolvedValueOnce({ items: Array.from({ length: 100 }, (_, i) => invalid[i % invalid.length]!), page: 1, pageSize: 100, total: 101 })
            .mockRejectedValueOnce(new Error('offline'))
            .mockResolvedValueOnce({ items: [doc], page: 2, pageSize: 100, total: 101 });
        await setup(false);
        const state = wrapper!.vm as unknown as { editorForm: { documentId: string }; documentOptions: typeof doc[]; loadDocumentOptions(): Promise<void> };
        expect(listDocumentItems).toHaveBeenCalledWith(1, 100, { status: 1 }, expect.any(AbortSignal));
        expect(state.documentOptions).toEqual([]);
        state.editorForm.documentId = doc.id;
        submit();
        expect(shares.createDocumentShare).not.toHaveBeenCalled();
        await state.loadDocumentOptions(); await flushPromises();
        expect(wrapper!.text()).toContain('重试加载文档');
        await state.loadDocumentOptions();
        expect(vi.mocked(listDocumentItems).mock.calls.map(call => call[0])).toEqual([1, 2, 2]);
        expect(state.documentOptions).toEqual([doc]);
        submit();
        expect(shares.createDocumentShare).toHaveBeenCalledOnce();
    });
    it.each([{ status: 0 }, { currentVersion: null }, { deletedAtUtc: doc.createdAtUtc }, { id: doc.id.toUpperCase() }])('批量预设存在不可用或重复文档时不部分发送 %j', async change => {
        await setup();
        await wrapper!.setProps({ open: false });
        await wrapper!.setProps({ open: true, presetDocuments: [doc, { ...doc, id: share.id, ...change }] });
        await flushPromises();
        submit();
        expect(shares.batchCreateDocumentShares).not.toHaveBeenCalled();
        expect(shares.createDocumentShare).not.toHaveBeenCalled();
    });
    it.each(['switching', 'passwordChangeRequired'])('%s 开始时同步撤销请求并清空口令', async state => {
        const session = await setup();
        await wrapper!.findAllComponents(ElInput)[1]!.setValue('Password@2026');
        submit();
        if (state === 'switching') session.switching = true;
        else session.currentUser!.passwordChangeRequired = true;
        expect(vi.mocked(shares.createDocumentShare).mock.calls[0]?.[1]?.aborted).toBe(true);
        await flushPromises();
        expect(wrapper!.emitted('created')).toBeUndefined();
        expect(wrapper!.getComponent(ArtFormDialog).props('open')).toBe(false);
    });
    it('明确拒绝允许修改后重试，超时不允许直接重交', async () => {
        vi.mocked(shares.createDocumentShare).mockRejectedValueOnce({ status: 400, code: 'invalid' }).mockRejectedValueOnce({ status: 408, code: 'timeout' });
        await setup();
        submit(); await flushPromises(); submit(); await flushPromises(); submit();
        expect(shares.createDocumentShare).toHaveBeenCalledTimes(2);
        expect(wrapper!.find('[data-testid="document-share-review"]').exists()).toBe(true);
    });
    it('结果未知时清口令，同一文档重开仍须主动确认且确认不重发', async () => {
        vi.mocked(shares.createDocumentShare).mockRejectedValueOnce(new Error('offline'));
        await setup();
        await wrapper!.findAllComponents(ElInput)[1]!.setValue('Password@2026');
        submit(); await flushPromises();
        expect(wrapper!.findAllComponents(ElInput)[1]!.props('modelValue')).toBe('');
        await wrapper!.setProps({ open: false });
        await wrapper!.setProps({ open: true });
        await flushPromises();
        submit();
        await wrapper!.get('[data-testid="document-share-acknowledge"]').trigger('click');
        expect(shares.createDocumentShare).toHaveBeenCalledOnce();
        submit();
        expect(shares.createDocumentShare).toHaveBeenCalledTimes(2);
    });
    it('刷新后重试保留访问上限与请求键，重新输入口令后才能提交', async () => {
        vi.mocked(shares.createDocumentShare).mockRejectedValueOnce(new Error('offline'));
        await setup();
        const inputs = wrapper!.findAllComponents(ElInput);
        await inputs[0]!.setValue('12');
        await inputs[1]!.setValue('Password@2026');
        await inputs[2]!.setValue('4');
        submit(); await flushPromises();
        const first = vi.mocked(shares.createDocumentShare).mock.calls[0]![0];
        expect(first.requestKey).toMatch(/^[a-f0-9-]{36}$/u);
        expect(JSON.stringify(sessionStorage)).not.toContain('Password@2026');
        wrapper!.unmount(); await setup();
        const retry = () => wrapper!.get('[data-testid="document-share-retry"]').trigger('click');
        await retry();
        expect(shares.createDocumentShare).toHaveBeenCalledOnce();
        await wrapper!.findAllComponents(ElInput)[1]!.setValue('Password@2026');
        await retry(); await flushPromises();
        expect(vi.mocked(shares.createDocumentShare).mock.calls[1]![0]).toEqual(first);
        expect(wrapper!.emitted('created')).toHaveLength(1);
        expect(JSON.stringify(sessionStorage)).not.toContain(first.requestKey);
    });
    it('原请求冲突保留待核对项，明确新建才生成新键', async () => {
        vi.mocked(shares.createDocumentShare).mockRejectedValueOnce(new Error('offline'))
            .mockRejectedValueOnce({ status: 409, code: 'document.host_share.request_conflict' });
        await setup(); submit(); await flushPromises();
        await wrapper!.get('[data-testid="document-share-retry"]').trigger('click'); await flushPromises();
        submit();
        expect(shares.createDocumentShare).toHaveBeenCalledTimes(2);
        await wrapper!.get('[data-testid="document-share-acknowledge"]').trigger('click'); submit(); await flushPromises();
        const keys = vi.mocked(shares.createDocumentShare).mock.calls.map(call => call[0].requestKey);
        expect(keys[1]).toBe(keys[0]);
        expect(keys[2]).not.toBe(keys[0]);
    });
    it('同一账号轮换会话后仍可核对，其他账号不能读取原请求键', async () => {
        vi.mocked(shares.createDocumentShare).mockRejectedValueOnce(new Error('offline'));
        const session = await setup(); submit(); await flushPromises();
        session.currentUser!.sessionId = doc.id;
        await wrapper!.setProps({ open: false }); await wrapper!.setProps({ open: true }); await flushPromises();
        expect(wrapper!.find('[data-testid="document-share-retry"]').exists()).toBe(true);
        session.currentUser!.id = doc.id;
        await wrapper!.setProps({ open: false }); await wrapper!.setProps({ open: true }); await flushPromises();
        expect(wrapper!.find('[data-testid="document-share-review"]').exists()).toBe(false);
        submit(); await flushPromises();
        const calls = vi.mocked(shares.createDocumentShare).mock.calls;
        expect(calls[1]![0].requestKey).not.toBe(calls[0]![0].requestKey);
    });
    it('关闭后父open尚未回写也不能重新提交', async () => { await setup(); wrapper!.getComponent(ArtFormDialog).vm.$emit('update:open', false); submit(); await flushPromises(); expect(shares.createDocumentShare).not.toHaveBeenCalled(); });
    it('单项数组预设优先于另一个单项预设', async () => { await setup(); await wrapper!.setProps({ open: false, presetDocuments: [{ ...doc, id: share.id }] }); await wrapper!.setProps({ open: true }); await flushPromises(); submit(); expect(vi.mocked(shares.createDocumentShare).mock.calls[0]?.[0].documentId).toBe(share.id); });
    it.each(['resolve', 'reject'] as const)('批量关闭后迟到%s不发事件和反馈', async (outcome) => { const pending = deferred<{
        succeededCount: number;
        results: never[];
    }>(); vi.mocked(shares.batchCreateDocumentShares).mockReturnValue(pending.promise); const error = vi.spyOn(feedback, 'showError'); await setup(); await wrapper!.setProps({ open: false, presetDocuments: [doc, { ...doc, id: share.id }] }); await wrapper!.setProps({ open: true }); await flushPromises(); submit(); submit(); expect(shares.batchCreateDocumentShares).toHaveBeenCalledOnce(); const signal = vi.mocked(shares.batchCreateDocumentShares).mock.calls[0]?.[1]; wrapper!.getComponent(ArtFormDialog).vm.$emit('update:open', false); expect(signal?.aborted).toBe(true); if (outcome === 'resolve')
        pending.resolve({ succeededCount: 2, results: [] });
    else
        pending.reject(new Error('late')); await flushPromises(); expect(wrapper!.emitted('batchCreated')).toBeUndefined(); expect(error).not.toHaveBeenCalled(); });
    it('初始打开的预设文档无需手填即可提交且防重复', async () => { const pending = deferred<typeof share>(); vi.mocked(shares.createDocumentShare).mockReturnValue(pending.promise); await setup(true, [read, create, docs], true); submit(); submit(); expect(shares.createDocumentShare).toHaveBeenCalledOnce(); expect(vi.mocked(shares.createDocumentShare).mock.calls[0]?.[0].documentId).toBe(doc.id); pending.resolve(share); await flushPromises(); expect(wrapper!.emitted('created')).toHaveLength(1); });
    it.each(['resolve', 'reject'] as const)('关闭意图立即取消，迟到%s无事件、反馈或密码残留', async (outcome) => { const pending = deferred<typeof share>(); vi.mocked(shares.createDocumentShare).mockReturnValue(pending.promise); const error = vi.spyOn(feedback, 'showError'); await setup(); await wrapper!.findAllComponents(ElInput)[1]!.setValue('Password@2026'); submit(); const signal = vi.mocked(shares.createDocumentShare).mock.calls[0]?.[1]; wrapper!.getComponent(ArtFormDialog).vm.$emit('update:open', false); expect(signal?.aborted).toBe(true); if (outcome === 'resolve')
        pending.resolve(share);
    else
        pending.reject(new Error('late')); await flushPromises(); expect(wrapper!.emitted('created')).toBeUndefined(); expect(error).not.toHaveBeenCalled(); await wrapper!.setProps({ open: false }); await wrapper!.setProps({ open: true }); await flushPromises(); expect(wrapper!.findAllComponents(ElInput)[1]!.props('modelValue')).toBe(''); });
    it('撤销创建权限同步取消并清理弹窗DOM', async () => { const pending = deferred<typeof share>(); vi.mocked(shares.createDocumentShare).mockReturnValue(pending.promise); const session = await setup(); submit(); const signal = vi.mocked(shares.createDocumentShare).mock.calls[0]?.[1]; session.currentUser!.permissions = [read, docs]; expect(signal?.aborted).toBe(true); pending.resolve(share); await flushPromises(); expect(wrapper!.find('[data-testid="document-share-editor-submit"]').exists()).toBe(false); expect(wrapper!.emitted('created')).toBeUndefined(); });
    it('没有文档目录权限不调用目录API，没有创建权限不显示提交', async () => { await setup(false, [read]); expect(listDocumentItems).not.toHaveBeenCalled(); expect(wrapper!.find('[data-testid="document-share-editor-submit"]').exists()).toBe(false); });
    it('预设对象替换同步取消，不将旧分享发给新对象', async () => { const pending = deferred<typeof share>(); vi.mocked(shares.createDocumentShare).mockReturnValue(pending.promise); await setup(); submit(); const signal = vi.mocked(shares.createDocumentShare).mock.calls[0]?.[1]; await wrapper!.setProps({ presetDocument: { ...doc, id: share.id, title: '新对象' } }); expect(signal?.aborted).toBe(true); pending.resolve(share); await flushPromises(); expect(wrapper!.emitted('created')).toBeUndefined(); });
    it('仅有文档库read与share create可通过显式父权限分享', async () => { const context = createShareSession([docs, create]); wrapper = mount(DocumentShareCreateDialog, { props: { open: true, presetDocument: doc, parentReadPermission: docs }, global: { plugins: [context.pinia] } }); await flushPromises(); submit(); await flushPromises(); expect(shares.createDocumentShare).toHaveBeenCalledOnce(); });
    it.each(['abc', '0', '-1', '1.5', '2147483648', '0x10', '1e2'])('非法访问上限%s拒绝，不变成无限次', async (value) => { await setup(); await wrapper!.findAllComponents(ElInput)[2]!.setValue(value); submit(); await flushPromises(); expect(shares.createDocumentShare).not.toHaveBeenCalled(); });
    it.each(['1.5', '366', '1e2', '0x10'])('有效天数%s拒绝', async (value) => { await setup(); await wrapper!.findAllComponents(ElInput)[0]!.setValue(value); submit(); await flushPromises(); expect(shares.createDocumentShare).not.toHaveBeenCalled(); });
});
