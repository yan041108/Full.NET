import { beforeEach, describe, expect, it, vi } from 'vitest';
import { workflowForm as form, workflowFormDraft as draft, workflowFormCatalog as catalog, workflowFormVersion } from '../test/workflow-form-fixtures';
import {
  workflowCreateForm,
  workflowGetDesignerAsset,
  workflowSaveDesignerAsset,
  workflowGetForm,
  workflowGetFormComponentCatalog,
  workflowListForms,
  workflowPublishForm,
  workflowUpdateFormDraft
} from '@fullnet/client-contracts';
import {
  createWorkflowForm,
  getWorkflowDesignerAsset,
  saveWorkflowDesignerAsset,
  getWorkflowForm,
  getWorkflowFormComponentCatalog,
  listWorkflowForms,
  publishWorkflowForm,
  updateWorkflowFormDraft
} from './workflow-forms';

vi.mock('@fullnet/client-contracts', async importOriginal => ({
  ...await importOriginal<typeof import('@fullnet/client-contracts')>(),
  workflowCreateForm: vi.fn(),
  workflowGetDesignerAsset: vi.fn(),
  workflowSaveDesignerAsset: vi.fn(),
  workflowGetForm: vi.fn(),
  workflowGetFormComponentCatalog: vi.fn(),
  workflowListForms: vi.fn(),
  workflowPublishForm: vi.fn(),
  workflowUpdateFormDraft: vi.fn()
}));


describe('workflow forms api', () => {
  beforeEach(() => vi.clearAllMocks());

  const validAsset = {
    formId: form.id, draftRevision: 2, sourceCommit: 'c67479e496bab56a93a3dff168a4f529d8293c67',
    formatVersion: 3, contentHash: 'a'.repeat(64), designerJson: { widgetList: [], formConfig: { jsonVersion: 3 } }
  };

  it.each([{ formId: workflowFormVersion().id }, { draftRevision: 0 }, { formatVersion: 2 },
    { sourceCommit: 'invalid' }, { contentHash: 'hash' }])('设计资产身份或元数据不符 %j 时拒绝回填', async invalid => {
    const asset = { ...validAsset, ...invalid };
    vi.mocked(workflowGetDesignerAsset).mockResolvedValue(asset);
    vi.mocked(workflowSaveDesignerAsset).mockResolvedValue(asset);
    await expect(getWorkflowDesignerAsset(form.id)).rejects.toThrow('client.invalid_workflow_designer_asset');
    await expect(saveWorkflowDesignerAsset(form.id, 1, asset.designerJson)).rejects.toThrow('client.invalid_workflow_designer_asset');
  });

  it('设计资产写入冻结扩展内容，透传取消信号并核对新修订和回显', async () => {
    const signal = new AbortController().signal;
    const mutable = { ...validAsset.designerJson, extension: { note: 'before' } };
    vi.mocked(workflowSaveDesignerAsset).mockResolvedValueOnce({
      ...validAsset, designerJson: { extension: { note: 'before' }, ...validAsset.designerJson }
    });
    const saving = saveWorkflowDesignerAsset(form.id, 1, mutable, signal);
    mutable.extension.note = 'after';
    await expect(saving).resolves.toMatchObject({ draftRevision: 2 });
    expect(vi.mocked(workflowSaveDesignerAsset).mock.calls[0]![1].body.designerJson).toMatchObject({ extension: { note: 'before' } });
    expect(vi.mocked(workflowSaveDesignerAsset).mock.calls[0]![2]).toBe(signal);
    vi.mocked(workflowSaveDesignerAsset).mockResolvedValue(validAsset);
    await expect(saveWorkflowDesignerAsset(form.id, 2, validAsset.designerJson)).rejects.toThrow('client.invalid_workflow_designer_save');
    await expect(saveWorkflowDesignerAsset(form.id, 1, mutable)).rejects.toThrow('client.invalid_workflow_designer_save');
  });

  it('无效标识、修订和画布不能发送到设计资产接口', async () => {
    await expect(getWorkflowDesignerAsset('invalid')).rejects.toThrow('client.invalid_workflow_form_id');
    await expect(saveWorkflowDesignerAsset(form.id, Number.MAX_SAFE_INTEGER, validAsset.designerJson)).rejects.toThrow();
    await expect(saveWorkflowDesignerAsset(form.id, 1, {})).rejects.toThrow('client.invalid_workflow_designer_asset');
    expect(workflowGetDesignerAsset).not.toHaveBeenCalled();
    expect(workflowSaveDesignerAsset).not.toHaveBeenCalled();
  });

  it('完整设计稿只接受对象根，并保留未知扩展内容', async () => {
    const asset = { formId: form.id, draftRevision: 1, sourceCommit: 'c67479e496bab56a93a3dff168a4f529d8293c67',
      formatVersion: 3, contentHash: 'a'.repeat(64), designerJson: { widgetList: [], formConfig: { jsonVersion: 3 }, extension: { keep: true } } };
    vi.mocked(workflowGetDesignerAsset).mockResolvedValue(asset);
    expect((await getWorkflowDesignerAsset(form.id))?.designerJson).toEqual(asset.designerJson);
    vi.mocked(workflowGetDesignerAsset).mockResolvedValue({ ...asset, designerJson: [] });
    await expect(getWorkflowDesignerAsset(form.id)).rejects.toThrow('client.invalid_workflow_designer_asset');
  });

  it('完整设计资产读取和保存保留扩展字段及配置', async () => {
    const designerJson = { widgetList: [{ type: 'future-widget', options: { keep: [1, true, null] } }], formConfig: { jsonVersion: 3, cssCode: '.a {}' }, extension: { keep: true } };
    const asset = { formId: form.id, draftRevision: 2, formatVersion: 3, sourceCommit: 'c67479e496bab56a93a3dff168a4f529d8293c67', contentHash: 'a'.repeat(64), designerJson };
    vi.mocked(workflowGetDesignerAsset).mockResolvedValue(asset);
    vi.mocked(workflowSaveDesignerAsset).mockResolvedValue(asset);
    expect((await getWorkflowDesignerAsset(form.id))?.designerJson).toEqual(designerJson);
    expect((await saveWorkflowDesignerAsset(form.id, 1, designerJson)).designerJson).toEqual(designerJson);
  });

  it.each([null, [], 'invalid', {}, { widgetList: [] }, { widgetList: [], formConfig: [] }])('非法完整设计资产 %j 读取和保存均失败关闭', async designerJson => {
    const asset = { formId: form.id, draftRevision: 2, formatVersion: 3, sourceCommit: 'c67479e496bab56a93a3dff168a4f529d8293c67', contentHash: 'a'.repeat(64), designerJson };
    vi.mocked(workflowGetDesignerAsset).mockResolvedValue(asset);
    vi.mocked(workflowSaveDesignerAsset).mockResolvedValue(asset);
    await expect(getWorkflowDesignerAsset(form.id)).rejects.toThrow('client.invalid_workflow_designer_asset');
    await expect(saveWorkflowDesignerAsset(form.id, 1, { widgetList: [], formConfig: {} })).rejects.toThrow('client.invalid_workflow_designer_asset');
  });

  it('只通过生成客户端读取列表、详情与组件目录', async () => {
    vi.mocked(workflowListForms).mockResolvedValue([]);
    vi.mocked(workflowGetForm).mockResolvedValue(formResponse());
    vi.mocked(workflowGetFormComponentCatalog).mockResolvedValue(catalogResponse());

    await listWorkflowForms();
    await getWorkflowForm(form.id);
    await getWorkflowFormComponentCatalog();

    expect(workflowListForms).toHaveBeenCalledWith(expect.anything(), {}, undefined);
    expect(workflowGetForm).toHaveBeenCalledWith(expect.anything(), { formId: form.id }, undefined);
    expect(workflowGetFormComponentCatalog).toHaveBeenCalledWith(expect.anything(), {}, undefined);
  });

  it('创建、保存和发布均保留强类型请求及并发修订号', async () => {
    vi.mocked(workflowCreateForm).mockResolvedValue(formResponse(1));
    vi.mocked(workflowUpdateFormDraft).mockResolvedValue(formResponse(3));
    vi.mocked(workflowPublishForm).mockResolvedValue(versionResponse());

    await createWorkflowForm('purchase.request', draft);
    await updateWorkflowFormDraft(form.id, 2, draft);
    await publishWorkflowForm(form.id, { expectedRevision: 3 });

    expect(workflowCreateForm).toHaveBeenCalledWith(
      expect.anything(),
      { body: { formKey: 'purchase.request', draft, designerJson: { widgetList: [], formConfig: { jsonVersion: 3 } } } },
      undefined
    );
    expect(workflowUpdateFormDraft).toHaveBeenCalledWith(
      expect.anything(),
      { formId: form.id, body: { expectedRevision: 2, draft } },
      undefined
    );
    expect(workflowPublishForm).toHaveBeenCalledWith(
      expect.anything(),
      { formId: form.id, body: { expectedRevision: 3 } },
      undefined
    );
  });
});

function formResponse(draftRevision = 2) { return { ...form, draftRevision }; }
function catalogResponse() { return catalog; }
function versionResponse() { return workflowFormVersion(); }
