import { beforeEach, describe, expect, it, vi } from 'vitest';
import { permissionDocument } from '../test/document-permission-fixtures';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import DocumentPermissionsView from './DocumentPermissionsView.vue';
import { useSessionStore } from '../auth/session';
import { getDocumentPermissionContext } from '../api/document-permissions';
import { listDocumentItems } from '../api/host-document-items';

vi.mock('../api/host-document-items', () => ({
  listDocumentItems: vi.fn()
}));

vi.mock('../api/document-permissions', () => ({
  getDocumentPermissionContext: vi.fn(),
  getDocumentPermissionSnapshot: vi.fn().mockResolvedValue({ documentId: '0198f36e-f7a7-7c52-9cbb-774e67411205', version: 7, visibilityMode: 'restricted', permissions: [] }),
  setDocumentPermissions: vi.fn()
}));

const listMock = vi.mocked(listDocumentItems);

const samplePage = {
  items: [{
    ...permissionDocument,
    id: '0198f36e-f7a7-7c52-9cbb-774e67411205',
    title: 'Spec',
    documentNo: 'DOC-1',
    categoryName: null,
    createdAtUtc: '2026-01-01T00:00:00Z'
  }],
  page: 1,
  pageSize: 20,
  total: 1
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
  return mount(DocumentPermissionsView, { global: { plugins: [pinia] } });
}

describe('Vue 文档权限页', () => {
  beforeEach(() => {
    listMock.mockReset().mockResolvedValue(samplePage as never);
  });

  it('空值、无效编号和零 GUID 不请求权限，合法编号去掉两端空格再加载', async () => {
    const wrapper = mountWithPermissions(['document.host_permissions.read']);
    await flushPromises();
    const input = wrapper.get('[data-testid="document-governance-id"]');
    const submit = wrapper.get('[data-testid="document-governance-load"]');
    for (const invalid of ['', '   ', 'bad', '00000000-0000-0000-0000-000000000000']) {
      await input.setValue(invalid);
      expect(submit.attributes('disabled')).toBeDefined();
      await wrapper.get('form').trigger('submit');
    }
    expect(getDocumentPermissionContext).not.toHaveBeenCalled();
    vi.mocked(getDocumentPermissionContext).mockRejectedValueOnce({ status: 404, code: 'document.missing', title: '未找到文档' });
    await input.setValue(' ' + permissionDocument.id + ' ');
    await wrapper.get('form').trigger('submit');
    await flushPromises();
    expect(getDocumentPermissionContext).toHaveBeenCalledWith(permissionDocument.id, expect.any(AbortSignal));
    expect(wrapper.text()).toContain('未找到文档');
    wrapper.unmount();
  });

  it('仅有 read 时不显示保存按钮', async () => {
    const wrapper = mountWithPermissions([
      'document.host_documents.read',
      'document.host_permissions.read'
    ]);
    await flushPromises();
    expect(wrapper.find('[data-testid="document-permissions-set"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="document-permissions-save"]').exists()).toBe(false);
  });

  it('set-only 在打开弹窗后显示保存按钮', async () => {
    const wrapper = mountWithPermissions([
      'document.host_documents.read',
      'document.host_permissions.read',
      'document.host_permissions.set'
    ]);
    await flushPromises();
    await wrapper.find('[data-testid="document-permissions-set"]').trigger('click');
    await flushPromises();
    expect(document.body.querySelector('[data-testid="document-permissions-save"]')).not.toBeNull();
  });
});
