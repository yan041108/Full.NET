import { beforeEach, describe, expect, it, vi } from 'vitest';
import { reactive } from 'vue';
import { flushPromises, mount } from '@vue/test-utils';
import { ElMessageBox, ElSwitch } from 'element-plus';
import CodeGenerationPreviewsView from './CodeGenerationPreviewsView.vue';
import {
  applyTrackedCodeGeneration,
  prepareTrackedCodeGenerationApply,
  getCodeGenerationWorkspaceState,
  recoverCodeGenerationWorkspace,
  downloadCodeGenerationArtifacts,
  listCodeGenerationRuns,
  previewTrackedCodeGeneration,
  retryCodeGenerationPublication
} from '../api/code-generation-runs';
import {
  createCodeGenerationTemplate,
  deleteCodeGenerationTemplate,
  listCodeGenerationTemplates,
  updateCodeGenerationTemplate
} from '../api/code-generation-templates';
import { syncCodeGenerationCatalogColumns } from '../api/code-generation-catalog';

const permissionState = vi.hoisted(() => ({
  grants: new Set<string>()
}));

const routeState = vi.hoisted(() => ({
  query: {} as Record<string, string | string[] | undefined>
}));

vi.mock('vue-router', () => ({
  useRoute: () => ({
    query: routeState.query
  }),
  useRouter: () => ({
    push: vi.fn()
  })
}));

function createSession() {
  return reactive({
    state: 'authenticated', switching: false,
    currentUser: { passwordChangeRequired: false, id: 'operator', sessionId: 'first', tenantId: null as string | null, scope: 'host',
      permissions: [] as string[] },
    can: (permission: string) => permissionState.grants.has(permission)
  });
}
let session = createSession();
vi.mock('../auth/session', () => ({ useSessionStore: () => session }));

vi.mock('../api/code-generation-runs', () => ({
  applyTrackedCodeGeneration: vi.fn(),
  prepareTrackedCodeGenerationApply: vi.fn(),
  getCodeGenerationWorkspaceState: vi.fn(),
  recoverCodeGenerationWorkspace: vi.fn(),
  downloadCodeGenerationArtifacts: vi.fn(),
  executeTrackedCodeGenerationRollback: vi.fn(),
  listCodeGenerationRuns: vi.fn(),
  previewTrackedCodeGeneration: vi.fn(),
  retryCodeGenerationPublication: vi.fn()
}));
vi.mock('../api/code-generation-templates', () => ({
  createCodeGenerationTemplate: vi.fn(),
  deleteCodeGenerationTemplate: vi.fn(),
  getCodeGenerationTemplate: vi.fn(),
  listCodeGenerationTemplates: vi.fn(),
  updateCodeGenerationTemplate: vi.fn()
}));
vi.mock('../api/code-generation-catalog', () => ({
  syncCodeGenerationCatalogColumns: vi.fn()
}));

const trackedPreviewMock = vi.mocked(previewTrackedCodeGeneration);
const applyMock = vi.mocked(applyTrackedCodeGeneration);
const prepareApplyMock = vi.mocked(prepareTrackedCodeGenerationApply);
const workspaceMock = vi.mocked(getCodeGenerationWorkspaceState);
const recoverWorkspaceMock = vi.mocked(recoverCodeGenerationWorkspace);
const idleWorkspace = { workspaceId: '0198f36e-f7a7-7c52-9cbb-774e67411214', revision: 1,
  tipOperationId: null, lastOperationId: '0198f36e-f7a7-7c52-9cbb-774e67411213', pendingOperationId: null,
  pendingKind: null, pendingClient: null, phase: 'idle' } as const;
const retryPublicationMock = vi.mocked(retryCodeGenerationPublication);
const listRunsMock = vi.mocked(listCodeGenerationRuns);
const listTemplatesMock = vi.mocked(listCodeGenerationTemplates);
const createTemplateMock = vi.mocked(createCodeGenerationTemplate);
const updateTemplateMock = vi.mocked(updateCodeGenerationTemplate);
const deleteTemplateMock = vi.mocked(deleteCodeGenerationTemplate);
const catalogSyncMock = vi.mocked(syncCodeGenerationCatalogColumns);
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
    columns: [{
      databaseName: 'Id',
      clrPropertyName: 'Id',
      jsonPropertyName: 'id',
      scalarType: 'Uuid' as const,
      isNullable: false,
      maxLength: null,
      numericPrecision: null,
      numericScale: null
    }]
  },
  schemaSha256: 'a'.repeat(64),
  createdAtUtc: '2026-07-30T08:00:00Z',
  createdByUserId: '0198f36e-f7a7-7c52-9cbb-774e67411204',
  updatedAtUtc: null,
  updatedByUserId: null,
  version: 1
};

describe('Vue 代码生成预览页', () => {
  beforeEach(() => {
    session = createSession();
    sessionStorage.clear();
    workspaceMock.mockReset().mockResolvedValue(idleWorkspace);
    recoverWorkspaceMock.mockReset().mockResolvedValue(idleWorkspace);
    vi.mocked(downloadCodeGenerationArtifacts).mockReset();
    prepareApplyMock.mockReset().mockResolvedValue({
      planId: '0198f36e-f7a7-7c52-9cbb-774e67411213', previewRunId: '0198f36e-f7a7-7c52-9cbb-774e67411212',
      workspaceId: '0198f36e-f7a7-7c52-9cbb-774e67411214', workspaceRevision: 1, generatorVersion: '2026.10.24.1',
      planSha256: 'd'.repeat(64), expiresAtUtc: '2099-01-01T00:00:00Z',
      files: [{ relativePath: 'module/Product.g.cs', kind: 'create', beforeSha256: null, afterSha256: 'e'.repeat(64) },
        { relativePath: '.fullnet/codegeneration-manifest.json', kind: 'manifest', beforeSha256: null, afterSha256: 'f'.repeat(64) }]
    });
    routeState.query = {};
    retryPublicationMock.mockReset();
    permissionState.grants = new Set([
      'codegen.previews.read',
      'codegen.templates.read',
      'codegen.templates.create',
      'codegen.templates.update',
      'codegen.templates.delete',
      'codegen.runs.read',
      'codegen.runs.execute',
      'codegen.runs.apply',
      'codegen.runs.rollback',
      'codegen.runs.download'
    ]);
    trackedPreviewMock.mockReset().mockResolvedValue({
      runId: '0198f36e-f7a7-7c52-9cbb-774e67411212',
      preview: {
        databaseTableName: 'acme_catalog_product',
        readPermission: 'catalog.products.read',
        writePermission: 'catalog.products.write',
        artifacts: [{
          path: 'backend/Product.g.cs',
          kind: 'backend',
          sha256: 'a'.repeat(64),
          content: '<img src=x onerror=alert(1)>'
        }]
      }
    });
    applyMock.mockReset().mockResolvedValue({
      runId: '0198f36e-f7a7-7c52-9cbb-774e67411213',
      previewRunId: '0198f36e-f7a7-7c52-9cbb-774e67411212',
      artifactCount: 1,
      changedArtifactCount: 1,
      publicationStatus: 'disabled',
      commitSha: null,
      manifestSha256: 'c'.repeat(64)
    });
    listRunsMock.mockReset().mockResolvedValue({
      items: [{
        id: '0198f36e-f7a7-7c52-9cbb-774e67411212',
        templateId: null,
        templateVersion: null,
        operationKind: 'preview',
        status: 'succeeded',
        moduleKey: 'catalog',
        entityKey: 'product',
        schemaSha256: 'a'.repeat(64),
        artifactCount: 8,
        manifestSha256: 'b'.repeat(64),
        errorCode: null,
        requestedByUserId: '0198f36e-f7a7-7c52-9cbb-774e67411211',
        startedAtUtc: '2026-07-31T05:00:00Z',
        finishedAtUtc: '2026-07-31T05:00:01Z',
        sourceApplyRunId: null,
        publicationStatus: 'unavailable',
        commitSha: null
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
    listTemplatesMock.mockReset().mockResolvedValue({
      items: [template],
      page: 1,
      pageSize: 20,
      total: 1
    });
    createTemplateMock.mockReset().mockResolvedValue(template);
    updateTemplateMock.mockReset().mockResolvedValue({
      ...template,
      name: 'Updated',
      version: 2
    });
    deleteTemplateMock.mockReset().mockResolvedValue();
    catalogSyncMock.mockReset().mockResolvedValue({
      tableName: 'acme_catalog_product',
      columns: [
        template.schema.columns[0],
        {
          databaseName: 'Name',
          clrPropertyName: 'Name',
          jsonPropertyName: 'displayName',
          scalarType: 'string',
          isNullable: false,
          maxLength: 200,
          numericPrecision: null,
          numericScale: null,
          ui: {
            controlKind: 'textarea',
            showInList: true,
            includeInCreate: true,
            includeInUpdate: true,
            required: true,
            sortable: true,
            queryable: true,
            queryKind: 'contains',
            unique: false,
            includeInImportExport: true
          }
        }
      ],
      addedColumnNames: ['Name'],
      removedColumnNames: [],
      skippedColumnNames: []
    });
  });

  it('read-only 模板目录只显示加载列表，不显示写入控件', async () => {
    permissionState.grants = new Set([
      'codegen.previews.read',
      'codegen.templates.read'
    ]);
    const readOnly = mount(CodeGenerationPreviewsView);
    await flushPromises();

    expect(readOnly.find('[data-testid="codegen-template-load"]').exists())
      .toBe(true);
    expect(readOnly.find('[data-testid="codegen-template-save"]').exists())
      .toBe(false);
    expect(readOnly.find('[data-testid="codegen-template-update"]').exists())
      .toBe(false);
    expect(readOnly.find('[data-testid="codegen-template-delete"]').exists())
      .toBe(false);
  });

  it('强制改密时同步撤销工作区预览，不回填旧产物', async () => {
    let finish!: (result: Awaited<ReturnType<typeof trackedPreviewMock>>) => void;
    trackedPreviewMock.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    const wrapper = mount(CodeGenerationPreviewsView);
    await wrapper.get('[data-testid="codegen-preview"]').trigger('click');
    await flushPromises();
    const signal = trackedPreviewMock.mock.calls[0]![1];
    session.currentUser.passwordChangeRequired = true;
    expect(signal?.aborted).toBe(true);
    finish(undefined as never);
    await flushPromises();
    expect(wrapper.find('[data-testid="codegen-preview"]').exists()).toBe(false);
    session.currentUser.passwordChangeRequired = false;
    await flushPromises();
    expect(wrapper.find('[data-testid="codegen-content"]').exists()).toBe(false);
    expect(trackedPreviewMock).toHaveBeenCalledOnce();
    wrapper.unmount();
  });

  it('提交示例 Schema 并以纯文本显示生成产物', async () => {
    const wrapper = mount(CodeGenerationPreviewsView);

    await wrapper.get('[data-testid="codegen-preview"]').trigger('click');
    await flushPromises();

    expect(trackedPreviewMock).toHaveBeenCalledOnce();
    expect(trackedPreviewMock).toHaveBeenCalledWith(
      expect.objectContaining({ schema: expect.any(Object) }), expect.any(AbortSignal)
    );
    expect(wrapper.get('[data-testid="codegen-content"]').text())
      .toBe('<img src=x onerror=alert(1)>');
    expect(wrapper.find('[data-testid="codegen-content"] img').exists())
      .toBe(false);
    expect(wrapper.text()).toContain('acme_catalog_product');
  });

  it('业务写入策略开关进入预览请求并撤销旧应用审查', async () => {
    const wrapper = mount(CodeGenerationPreviewsView);
    await flushPromises();
    await wrapper.get('[data-testid="codegen-preview"]').trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="codegen-apply"]').trigger('click');
    await flushPromises();
    expect(wrapper.find('[data-testid="codegen-apply-plan"]').exists()).toBe(true);
    wrapper.findComponent({ name: 'ElSwitch' }).vm.$emit('change', true);
    await flushPromises();
    expect(wrapper.find('[data-testid="codegen-apply-plan"]').exists()).toBe(false);
    await wrapper.get('[data-testid="codegen-preview"]').trigger('click');
    await flushPromises();
    expect(trackedPreviewMock).toHaveBeenLastCalledWith(expect.objectContaining({
      schema: expect.objectContaining({ entityCapabilities: expect.objectContaining({ hasMutationPolicy: true }) })
    }), expect.any(AbortSignal));
    wrapper.unmount();
  });

  it('业务写入策略不猜测旧模型及无版本模型的能力', async () => {
    const wrapper = mount(CodeGenerationPreviewsView);
    await flushPromises();
    const editor = wrapper.get('textarea[data-testid="codegen-schema"]');
    const explicit = JSON.parse((editor.element as HTMLTextAreaElement).value);
    await editor.setValue(JSON.stringify({ ...explicit, entityCapabilities: { ...explicit.entityCapabilities, hasVersion: false } }));
    expect(wrapper.findComponent({ name: 'ElSwitch' }).props('disabled')).toBe(true);
    await editor.setValue(JSON.stringify(template.schema));
    expect(wrapper.findComponent({ name: 'ElSwitch' }).props('disabled')).toBe(true);
    expect(JSON.parse((editor.element as HTMLTextAreaElement).value)).toEqual(template.schema);
    wrapper.unmount();
  });

  it('直接 Schema 预览可审查应用计划，历史下载明确显示归档到期', async () => {
    const wrapper = mount(CodeGenerationPreviewsView);
    await flushPromises();
    await wrapper.get('[data-testid="codegen-preview"]').trigger('click');
    await flushPromises();
    expect(wrapper.get('[data-testid="codegen-download"]').attributes('disabled')).toBeUndefined();
    await wrapper.get('[data-testid="codegen-apply"]').trigger('click');
    await flushPromises();
    expect(prepareApplyMock).toHaveBeenCalledWith({ previewRunId: '0198f36e-f7a7-7c52-9cbb-774e67411212', integrationTarget: undefined }, expect.any(AbortSignal));
    expect(applyMock).not.toHaveBeenCalled();
    expect(wrapper.get('[data-testid="codegen-apply-plan"]').element.parentElement?.classList.contains('codegen-workbench__grid')).toBe(false);
    vi.mocked(downloadCodeGenerationArtifacts).mockRejectedValue({ type: 'about:blank', title: 'expired', status: 409, code: 'codegen.run.archive_expired' });
    await wrapper.get('[data-testid="codegen-history-download"]').trigger('click');
    await flushPromises();
    expect(downloadCodeGenerationArtifacts).toHaveBeenCalledOnce();
    expect(wrapper.get('[role="alert"]').text()).toContain('保留期限');
  });

  it('无效 JSON 在客户端失败关闭且不发送请求', async () => {
    const wrapper = mount(CodeGenerationPreviewsView);
    await wrapper.get('textarea[data-testid="codegen-schema"]')
      .setValue('{invalid');

    await wrapper.get('[data-testid="codegen-preview"]').trigger('click');
    await flushPromises();

    expect(trackedPreviewMock).not.toHaveBeenCalled();
    expect(wrapper.get('[role="alert"]').text())
      .toContain('client.codegen_invalid_json');
  });

  it('loads a source-free run history only with read permission', async () => {
    const wrapper = mount(CodeGenerationPreviewsView);
    await flushPromises();

    expect(listRunsMock).toHaveBeenCalledOnce();
    const history = wrapper.get('[data-testid="codegen-run-history"]').text();
    expect(history).toContain('product');
    expect(history).toContain('aaaaaaaaaaaa');
    expect(history).toContain('bbbbbbbbbbbb');
    expect(history).toContain('0198f36e-f7a7-7c52-9cbb-774e67411211');
    expect(history).toContain('2026-07-31T05:00:01Z');
    expect(history)
      .not.toContain('generated source');

    wrapper.unmount();
    listRunsMock.mockClear();
    permissionState.grants = new Set([
      'codegen.previews.read',
      'codegen.runs.execute'
    ]);
    const executeOnly = mount(CodeGenerationPreviewsView);
    await flushPromises();

    expect(listRunsMock).not.toHaveBeenCalled();
    expect(executeOnly.find('[data-testid="codegen-run-history"]').exists())
      .toBe(false);
  });

  it('加载模板到 Schema 编辑器后可生成基于模板的预览', async () => {
    const wrapper = mount(CodeGenerationPreviewsView);
    await flushPromises();

    await wrapper.get('[data-testid="codegen-template-load"]').trigger('click');
    expect(wrapper.get('[data-testid="codegen-schema"]')
      .attributes('modelvalue')).toBeUndefined();
    expect((wrapper.get('[data-testid="codegen-schema"]')
      .element as HTMLTextAreaElement).value).toContain('"HostOnly"');
  });

  it('requires confirmation before applying a template-backed preview', async () => {
    const confirm = vi.spyOn(ElMessageBox, 'confirm')
      .mockResolvedValue(undefined as never);
    const wrapper = mount(CodeGenerationPreviewsView);
    await flushPromises();

    expect(wrapper.get('[data-testid="codegen-apply"]')
      .attributes('disabled')).toBeDefined();
    await wrapper.get('[data-testid="codegen-template-load"]')
      .trigger('click');
    await wrapper.get('[data-testid="codegen-preview"]').trigger('click');
    await flushPromises();

    expect(trackedPreviewMock).toHaveBeenCalledWith({
      templateId: template.id,
      templateVersion: template.version
    }, expect.any(AbortSignal));
    expect(wrapper.get('[data-testid="codegen-apply"]')
      .attributes('disabled')).toBeUndefined();

    await wrapper.get('[data-testid="codegen-apply"]').trigger('click');
    await flushPromises();

    expect(applyMock).not.toHaveBeenCalled();
    expect(confirm).not.toHaveBeenCalled();
    expect(wrapper.get('[data-testid="codegen-apply-plan"]').text()).toContain('module/Product.g.cs');
    expect(wrapper.get('[data-testid="codegen-apply-plan"]').text()).toContain('e'.repeat(64));
    await wrapper.get('[data-testid="codegen-apply-plan-confirm"]').trigger('click');
    await flushPromises();
    expect(confirm).toHaveBeenCalledOnce();
    expect(applyMock).toHaveBeenCalledWith({
      planId: '0198f36e-f7a7-7c52-9cbb-774e67411213', planSha256: 'd'.repeat(64), idempotencyKey: expect.any(String)
    }, expect.any(AbortSignal));
    confirm.mockRestore();
  });

  it('显示本地成功与待发布状态，重试时不再执行 Apply', async () => {
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockResolvedValue(undefined as never);
    const runId = '0198f36e-f7a7-7c52-9cbb-774e67411213';
    applyMock.mockResolvedValueOnce({
      runId, previewRunId: '0198f36e-f7a7-7c52-9cbb-774e67411212', artifactCount: 1,
      changedArtifactCount: 1, manifestSha256: 'c'.repeat(64), publicationStatus: 'pending', commitSha: 'd'.repeat(40)
    });
    retryPublicationMock.mockResolvedValue({ runId, publicationStatus: 'published', commitSha: 'd'.repeat(40) });
    const wrapper = mount(CodeGenerationPreviewsView);
    await flushPromises();
    await wrapper.get('[data-testid="codegen-template-load"]').trigger('click');
    await wrapper.get('[data-testid="codegen-preview"]').trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="codegen-apply"]').trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="codegen-apply-plan-confirm"]').trigger('click');
    await flushPromises();
    expect(wrapper.get('[data-testid="codegen-publication-status"]').text()).toContain('本地已应用，等待发布');
    await wrapper.get('[data-testid="codegen-retry-publication"]').trigger('click');
    await flushPromises();
    expect(retryPublicationMock).toHaveBeenCalledExactlyOnceWith(runId, expect.any(AbortSignal));
    expect(applyMock).toHaveBeenCalledOnce();
    expect(wrapper.get('[data-testid="codegen-publication-status"]').text()).toContain('已推送工作分支');
    expect(wrapper.find('[data-testid="codegen-retry-publication"]').exists()).toBe(false);
    confirm.mockRestore();
  });

  it('响应丢失并重新挂载页面后保持同一计划与幂等键，不再次规划', async () => {
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockResolvedValue(undefined as never);
    applyMock.mockRejectedValueOnce(new Error('network response lost'));
    let wrapper = mount(CodeGenerationPreviewsView);
    await flushPromises();
    await wrapper.get('[data-testid="codegen-template-load"]').trigger('click');
    await wrapper.get('[data-testid="codegen-preview"]').trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="codegen-apply"]').trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="codegen-apply-plan-confirm"]').trigger('click');
    await flushPromises();
    const originalRequest = applyMock.mock.calls[0]![0];
    wrapper.unmount();
    wrapper = mount(CodeGenerationPreviewsView);
    await flushPromises();
    expect(wrapper.get('[data-testid="codegen-apply-plan-confirm"]').text()).toContain('重试同一次执行');
    await wrapper.get('[data-testid="codegen-apply-plan-confirm"]').trigger('click');
    await flushPromises();
    expect(prepareApplyMock).toHaveBeenCalledOnce();
    expect(applyMock).toHaveBeenNthCalledWith(2, originalRequest, expect.any(AbortSignal));
    confirm.mockRestore();
  });

  it('服务端确认计划失效后可以重新规划，不把它留成永远待重试的执行', async () => {
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockResolvedValue(undefined as never);
    applyMock.mockRejectedValueOnce({ status: 409, code: 'codegen.run.stale_apply_preview', title: 'Stale plan' });
    const wrapper = mount(CodeGenerationPreviewsView);
    await flushPromises();
    await wrapper.get('[data-testid="codegen-template-load"]').trigger('click');
    await wrapper.get('[data-testid="codegen-preview"]').trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="codegen-apply"]').trigger('click');
    await flushPromises();
    await wrapper.get('[data-testid="codegen-apply-plan-confirm"]').trigger('click');
    await flushPromises();
    expect(wrapper.find('[data-testid="codegen-apply-plan"]').exists()).toBe(false);
    expect(wrapper.get('[data-testid="codegen-apply"]').attributes('disabled')).toBeUndefined();
    confirm.mockRestore();
  });

  it.each([
    ['codegen.run.apply_disabled', '工作区未启用'],
    ['codegen.run.apply_busy', '正在执行其他操作'],
    ['codegen.run.recovery_required', '管理员核对']
  ])('工作区返回 %s 时仍可预览，重新检查成功才允许写入', async (code, message) => {
    workspaceMock.mockRejectedValue({ status: 409, code });
    const wrapper = mount(CodeGenerationPreviewsView);
    await flushPromises();
    const status = wrapper.get('[data-testid="codegen-workspace-status"]');
    expect(status.text()).toContain(message);
    await wrapper.get('[data-testid="codegen-template-load"]').trigger('click');
    await wrapper.get('[data-testid="codegen-preview"]').trigger('click');
    await flushPromises();
    expect(wrapper.get('[data-testid="codegen-apply"]').attributes('disabled')).toBeDefined();
    workspaceMock.mockResolvedValue(idleWorkspace);
    await status.get('button').trigger('click');
    await flushPromises();
    expect(wrapper.find('[data-testid="codegen-workspace-status"]').exists()).toBe(false);
    expect(wrapper.get('[data-testid="codegen-apply"]').attributes('disabled')).toBeUndefined();
    wrapper.unmount();
  });

  it('维护入口恢复既有操作并刷新历史，不创建第二次 Apply', async () => {
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockResolvedValue(undefined as never);
    const operationId = '0198f36e-f7a7-7c52-9cbb-774e67411213';
    workspaceMock.mockResolvedValueOnce({ ...idleWorkspace, pendingOperationId: operationId, pendingKind: 'apply', pendingClient: 'host', phase: 'locally_applied' });
    const wrapper = mount(CodeGenerationPreviewsView);
    await flushPromises();
    expect(wrapper.get('[data-testid="codegen-workspace-recovery"]').text()).toContain('本地文件已提交');
    await wrapper.get('[data-testid="codegen-workspace-recover"]').trigger('click');
    await flushPromises();
    expect(recoverWorkspaceMock).toHaveBeenCalledExactlyOnceWith({ operationId }, expect.any(AbortSignal));
    expect(applyMock).not.toHaveBeenCalled();
    expect(wrapper.get('[data-testid="codegen-workspace-recovered"]').text()).toContain('本地操作已恢复');
    confirm.mockRestore();
  });

  it('无 catalog.read 时不显示表结构同步入口', async () => {
    permissionState.grants = new Set([
      'codegen.previews.read',
      'codegen.runs.execute'
    ]);
    const wrapper = mount(CodeGenerationPreviewsView);
    await flushPromises();

    expect(wrapper.find('[data-testid="codegen-catalog-sync"]').exists()).toBe(false);
  });

  it('预览列同步差异后可合并到 Schema 编辑器', async () => {
    permissionState.grants.add('codegen.catalog.read');
    const wrapper = mount(CodeGenerationPreviewsView);
    await flushPromises();

    await wrapper.get('[data-testid="codegen-catalog-sync-preview"]').trigger('click');
    await flushPromises();

    expect(catalogSyncMock).toHaveBeenCalledWith(
      'acme_catalog_product',
      expect.any(Array), expect.any(AbortSignal)
    );
    expect(wrapper.get('[data-testid="codegen-catalog-sync-diff"]').text())
      .toContain('Name');

    await wrapper.get('[data-testid="codegen-catalog-sync-apply"]').trigger('click');
    const schema = JSON.parse(
      (wrapper.get('[data-testid="codegen-schema"]').element as HTMLTextAreaElement).value
    );
    expect(schema.columns).toHaveLength(2);
    expect(schema.columns[1].ui.controlKind).toBe('textarea');
  });

  async function mountPreview() {
    const wrapper = mount(CodeGenerationPreviewsView);
    await flushPromises();
    await wrapper.get('[data-testid="codegen-preview"]').trigger('click');
    await flushPromises();
    return wrapper;
  }

  it('没有回滚权限仍按读取权限核对工作区，运行列表失败不能放行写入', async () => {
    permissionState.grants.delete('codegen.runs.rollback');
    listRunsMock.mockRejectedValue(new Error('history unavailable'));
    workspaceMock.mockRejectedValue({ status: 409, code: 'codegen.run.apply_disabled' });
    const wrapper = await mountPreview();
    expect(workspaceMock).toHaveBeenCalled();
    expect(wrapper.get('[data-testid="codegen-apply"]').attributes('disabled')).toBeDefined();
    expect(wrapper.get('[data-testid="codegen-download"]').attributes('disabled')).toBeUndefined();
    wrapper.unmount();
  });

  it('编辑输入后丢弃旧预览，即使响应晚于取消返回也不能应用或下载', async () => {
    let finish!: (result: Awaited<ReturnType<typeof previewTrackedCodeGeneration>>) => void;
    trackedPreviewMock.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    const wrapper = await mountPreview();
    await wrapper.get('[data-testid="codegen-template-load"]').trigger('click');
    expect(trackedPreviewMock.mock.calls[0][1]?.aborted).toBe(true);
    finish({ runId: 'old', preview: { databaseTableName: 'old', readPermission: 'a', writePermission: 'b', artifacts: [] } });
    await flushPromises();
    expect(wrapper.get('[data-testid="codegen-apply"]').attributes('disabled')).toBeDefined();
    expect(wrapper.get('[data-testid="codegen-download"]').attributes('disabled')).toBeDefined();
    wrapper.unmount();
  });

  it('集成路径变化撤回已审查和正在获取的计划，保留有效预览', async () => {
    const wrapper = await mountPreview();
    const review = wrapper.get('[data-testid="codegen-apply"]');
    await review.trigger('click');
    await flushPromises();
    expect(wrapper.find('[data-testid="codegen-apply-plan"]').exists()).toBe(true);
    const plan = await prepareApplyMock.mock.results[0].value;
    wrapper.findAllComponents(ElSwitch).find(control =>
      control.attributes('data-testid') === 'codegen-integration-enabled')!.vm.$emit('update:modelValue', true);
    await flushPromises();
    expect(wrapper.find('[data-testid="codegen-apply-plan"]').exists()).toBe(false);
    let finish!: (value: typeof plan) => void;
    prepareApplyMock.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    await review.trigger('click');
    await wrapper.get('[data-testid="codegen-integration-module-name"]').setValue('AnotherModule');
    expect(prepareApplyMock.mock.calls[1][1]?.aborted).toBe(true);
    finish(plan);
    await flushPromises();
    expect(wrapper.find('[data-testid="codegen-apply-plan"]').exists()).toBe(false);
    expect(review.attributes('disabled')).toBeUndefined();
    expect(applyMock).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('计划对应其他预览或工作区时不提供确认入口', async () => {
    const wrapper = await mountPreview();
    const review = wrapper.get('[data-testid="codegen-apply"]');
    await review.trigger('click');
    await flushPromises();
    const plan = await prepareApplyMock.mock.results[0].value;
    for (const mismatch of [{ previewRunId: template.id }, { workspaceId: template.id }, { workspaceRevision: 9 }]) {
      await wrapper.get('[data-testid="codegen-preview"]').trigger('click');
      await flushPromises();
      prepareApplyMock.mockResolvedValueOnce({ ...plan, ...mismatch });
      await review.trigger('click');
      await flushPromises();
      expect(wrapper.get('[role="alert"]').text()).toContain('client.codegen_plan_mismatch');
      expect(wrapper.find('[data-testid="codegen-apply-plan-confirm"]').exists()).toBe(false);
    }
    wrapper.unmount();
  });

  it('确认期间重复点击只弹一次，切换用户后不得执行原操作', async () => {
    let accept!: () => void;
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockImplementation(() =>
      new Promise(resolve => { accept = () => resolve('confirm' as never); }));
    const wrapper = await mountPreview();
    try {
      await wrapper.get('[data-testid="codegen-apply"]').trigger('click');
      await flushPromises();
      const button = wrapper.get('[data-testid="codegen-apply-plan-confirm"]');
      await Promise.all([button.trigger('click'), button.trigger('click')]);
      expect(confirm).toHaveBeenCalledOnce();
      session.currentUser.id = 'another';
      accept();
      await flushPromises();
      expect(applyMock).not.toHaveBeenCalled();
      expect(wrapper.find('[data-testid="codegen-apply-plan"]').exists()).toBe(false);
      expect(wrapper.find('[data-testid="codegen-content"]').exists()).toBe(false);
    } finally {
      confirm.mockRestore();
      wrapper.unmount();
    }
  });

  it('确认期间工作区变更会撤销未执行的计划', async () => {
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockResolvedValue(undefined as never);
    const wrapper = await mountPreview();
    try {
      await wrapper.get('[data-testid="codegen-apply"]').trigger('click');
      await flushPromises();
      workspaceMock.mockResolvedValueOnce({ ...idleWorkspace, revision: 2 });
      await wrapper.get('[data-testid="codegen-apply-plan-confirm"]').trigger('click');
      await flushPromises();
      expect(applyMock).not.toHaveBeenCalled();
      expect(wrapper.get('[role="alert"]').text()).toContain('client.codegen_plan_mismatch');
      expect(wrapper.find('[data-testid="codegen-apply-plan"]').exists()).toBe(false);
    } finally {
      wrapper.unmount();
      confirm.mockRestore();
    }
  });

  it('会话存储不可用时明确告知未发送，修复后可重新确认原计划', async () => {
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockResolvedValue(undefined as never);
    const wrapper = await mountPreview();
    const store = vi.spyOn(Storage.prototype, 'setItem');
    try {
      await wrapper.get('[data-testid="codegen-apply"]').trigger('click');
      await flushPromises();
      store.mockImplementationOnce(() => { throw new Error('unavailable'); });
      const button = wrapper.get('[data-testid="codegen-apply-plan-confirm"]');
      await button.trigger('click');
      await flushPromises();
      expect(applyMock).not.toHaveBeenCalled();
      expect(wrapper.get('[role="alert"]').text()).toContain('本次请求尚未发送');
      await button.trigger('click');
      await flushPromises();
      expect(applyMock).toHaveBeenCalledOnce();
      expect(prepareApplyMock).toHaveBeenCalledOnce();
    } finally {
      store.mockRestore();
      wrapper.unmount();
      confirm.mockRestore();
    }
  });

  it('维护恢复拒绝其他工作区回执，重新核对后仍显示待恢复状态', async () => {
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockResolvedValue(undefined as never);
    workspaceMock.mockResolvedValue({ ...idleWorkspace, pendingOperationId: template.id,
      pendingKind: 'apply', pendingClient: 'host', phase: 'locally_applied' });
    recoverWorkspaceMock.mockResolvedValueOnce({ ...idleWorkspace, workspaceId: template.id });
    const wrapper = mount(CodeGenerationPreviewsView);
    try {
      await flushPromises();
      await wrapper.get('[data-testid="codegen-workspace-recover"]').trigger('click');
      await flushPromises();
      expect(wrapper.get('[role="alert"]').text()).toContain('client.codegen_receipt_mismatch');
      expect(wrapper.find('[data-testid="codegen-workspace-recovered"]').exists()).toBe(false);
      expect(wrapper.find('[data-testid="codegen-workspace-recovery"]').exists()).toBe(true);
      expect(workspaceMock).toHaveBeenCalledTimes(2);
    } finally {
      wrapper.unmount();
      confirm.mockRestore();
    }
  });

  it('错误回执保留原请求，不同工作区禁止重试，返回原工作区后可跨版本核对', async () => {
    const confirm = vi.spyOn(ElMessageBox, 'confirm').mockResolvedValue(undefined as never);
    let wrapper = await mountPreview();
    try {
      applyMock.mockResolvedValueOnce({ runId: template.id, previewRunId: template.id, artifactCount: 1,
        changedArtifactCount: 1, manifestSha256: 'a'.repeat(64), publicationStatus: 'disabled', commitSha: null });
      await wrapper.get('[data-testid="codegen-apply"]').trigger('click');
      await flushPromises();
      await wrapper.get('[data-testid="codegen-apply-plan-confirm"]').trigger('click');
      await flushPromises();
      expect(wrapper.get('[role="alert"]').text()).toContain('client.codegen_receipt_mismatch');
      expect(wrapper.find('[data-testid="codegen-publication-status"]').exists()).toBe(false);
      const request = applyMock.mock.calls[0][0];
      wrapper.unmount();
      workspaceMock.mockResolvedValue({ ...idleWorkspace, workspaceId: template.id });
      wrapper = mount(CodeGenerationPreviewsView);
      await flushPromises();
      const warning = wrapper.get('[data-testid="codegen-retry-workspace-changed"]');
      expect(warning.text()).toContain('已保留原请求');
      expect(wrapper.get('[data-testid="codegen-apply-plan-confirm"]').attributes('disabled')).toBeDefined();
      expect(applyMock).toHaveBeenCalledOnce();
      workspaceMock.mockResolvedValue({ ...idleWorkspace, revision: 2 });
      await warning.get('button').trigger('click');
      await flushPromises();
      expect(wrapper.find('[data-testid="codegen-retry-workspace-changed"]').exists()).toBe(false);
      await wrapper.get('[data-testid="codegen-apply-plan-confirm"]').trigger('click');
      await flushPromises();
      expect(applyMock.mock.calls[1][0]).toEqual(request);
      expect(prepareApplyMock).toHaveBeenCalledOnce();
      expect(wrapper.find('[data-testid="codegen-apply-plan"]').exists()).toBe(false);
    } finally {
      confirm.mockRestore();
      wrapper.unmount();
    }
  });
});
