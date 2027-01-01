import { beforeEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { showSuccess, showWarning } from '../feedback/fullNetMessage';
import { ElLoading } from 'element-plus';
import NotificationTemplatesView from './NotificationTemplatesView.vue';
import { useSessionStore } from '../auth/session';
import {
  createNotificationTemplate,
  listNotificationProviderTypes,
  listNotificationTemplates,
  publishNotificationTemplate,
  updateNotificationTemplate
} from '../api/notification-platform';

vi.mock('../api/notification-platform', () => ({
  createNotificationTemplate: vi.fn(),
  listNotificationProviderTypes: vi.fn(),
  listNotificationTemplates: vi.fn(),
  publishNotificationTemplate: vi.fn(),
  updateNotificationTemplate: vi.fn()
}));

vi.mock('../feedback/fullNetMessage', () => ({
  showSuccess: vi.fn(), showWarning: vi.fn(), showProblem: vi.fn()
}));

const listMock = vi.mocked(listNotificationTemplates);
const typesMock = vi.mocked(listNotificationProviderTypes);

const template = {
  id: '0198f36e-f7a7-7c52-9cbb-774e67411201',
  templateKey: 'order.shipped',
  localeTag: 'zh-CN',
  defaultLocaleTag: 'zh-CN',
  channelKey: 'inbox',
  contentCategoryKey: 'transactional',
  draftSubject: '已发货',
  draftBodyJson: '{"text":"订单已发货"}',
  draftParameterSchemaJson: '{"schemaVersion":1,"parameters":[]}',
  draftRevision: 1,
  latestPublishedVersionId: null,
  latestPublishedVersionNumber: null,
  latestContentHash: null,
  latestContentClassificationKey: null,
  publishedLocaleTags: [],
  missingLocaleTags: ['en-US'],
  createdAtUtc: '2026-08-31T00:00:00Z',
  updatedAtUtc: null,
  version: 1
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
  return mount(NotificationTemplatesView, { global: { plugins: [pinia, ElLoading] } });
}

describe('Vue 通知模板页', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    listMock.mockReset().mockResolvedValue({
      items: [template],
      page: 1,
      pageSize: 20,
      total: 1
    });
    typesMock.mockReset().mockResolvedValue([]);
    vi.mocked(createNotificationTemplate).mockReset();
    vi.mocked(updateNotificationTemplate).mockReset();
    vi.mocked(publishNotificationTemplate).mockReset();
  });

  it('逾期催办随渠道生成外发键和参数，保留标题正文并提交完整草稿', async () => {
    typesMock.mockResolvedValue([{ adapterVersion: '1', nonSecretFields: [], providerTypeKey: 'email.smtp', receiptModeKey: 'none',
      secretFieldKeys: [], supportedChannelKeys: ['email'], supportsNativeAot: true }]);
    vi.mocked(createNotificationTemplate).mockResolvedValue(template);
    const wrapper = mountWithPermissions(['notifications.templates.read', 'notifications.templates.create', 'notifications.provider_profiles.read']);
    try {
      await flushPromises();
      await wrapper.get('[data-testid="notification-templates-subject"]').setValue('待办催办');
      await wrapper.get('[data-testid="notification-templates-body"]').setValue('待办 {todoId} 第 {reminderSequence} 次催办');
      const select = (name: string) => wrapper.getComponent('[data-testid="notification-templates-' + name + '"]');
      await select('workflow').setValue('workflow.todo.reminder');
      const key = wrapper.get<HTMLInputElement>('[data-testid="notification-templates-key"]');
      expect(key.element.value).toBe('workflow.todo.reminder');
      expect(key.element.disabled).toBe(true);
      expect(wrapper.get('[data-testid="notification-templates-inbox-hint"]').text()).toContain('须发布首版');
      expect(wrapper.find('[data-testid="notification-templates-parameter-add"]').exists()).toBe(false);
      expect(wrapper.find('[data-testid="notification-templates-parameter-remove"]').exists()).toBe(false);
      await select('channel').setValue('email');
      expect(key.element.value).toBe('workflow.todo.reminder.email');
      expect(wrapper.find('[data-testid="notification-templates-inbox-hint"]').exists()).toBe(false);
      await wrapper.get('[data-testid="notification-templates-create"]').trigger('click');
      await flushPromises();
      expect(createNotificationTemplate).toHaveBeenCalledWith(expect.objectContaining({
        templateKey: 'workflow.todo.reminder.email', channelKey: 'email', contentCategoryKey: 'transactional',
        draftSubject: '待办催办', draftBody: { text: '待办 {todoId} 第 {reminderSequence} 次催办' },
        parameterSchema: { schemaVersion: 1, parameters: [
          { name: 'instanceId', typeKey: 'string', required: true, maxLength: 36 },
          { name: 'businessType', typeKey: 'string', required: true, maxLength: 128 },
          { name: 'businessId', typeKey: 'string', required: true, maxLength: 256 },
          { name: 'todoId', typeKey: 'string', required: true, maxLength: 36 },
          { name: 'reminderSequence', typeKey: 'integer', required: true, maxLength: null }
        ] }
      }), expect.any(AbortSignal));
    } finally { wrapper.unmount(); }
  });

  it('切换场景清除原序号，退出预设保留正文，手工录入的键禁止被预设覆盖', async () => {
    const wrapper = mountWithPermissions(['notifications.templates.read', 'notifications.templates.create']);
    try {
      await flushPromises();
      const select = wrapper.get('[data-testid="notification-templates-workflow"]').findComponent({ name: 'ElSelect' });
      const key = wrapper.get<HTMLInputElement>('[data-testid="notification-templates-key"]');
      const body = wrapper.get<HTMLTextAreaElement>('[data-testid="notification-templates-body"]');
      await body.setValue('业务 {businessId}');
      await select.setValue('workflow.todo.manual_reminder');
      expect(wrapper.text()).toContain('manualSequence');
      expect(wrapper.text()).toContain('manualRequestId');
      await select.setValue('workflow.todo.escalation');
      expect(wrapper.text()).not.toContain('manualSequence');
      expect(wrapper.text()).toContain('todoId');
      await select.setValue('workflow.activity.assigned');
      expect(wrapper.text()).not.toContain('todoId');
      await select.setValue(undefined);
      expect(key.element.value).toBe('');
      expect(body.element.value).toBe('业务 {businessId}');
      await key.setValue('custom.template');
      expect(select.props()).toMatchObject({ disabled: true });
      await select.setValue('workflow.cc.assigned');
      expect(key.element.value).toBe('custom.template');
      expect(typesMock).not.toHaveBeenCalled();
      expect(createNotificationTemplate).not.toHaveBeenCalled();
    } finally { wrapper.unmount(); }
  });

  it('编辑已有字符串上限会使草稿变脏，保存前不能发布，不改变整数参数', async () => {
    const quantity = { name: 'quantity', typeKey: 'integer', required: true, maxLength: null };
    const order = { name: 'orderNo', typeKey: 'string', required: false, maxLength: 128 };
    listMock.mockResolvedValue({ items: [{ ...template, draftParameterSchemaJson: JSON.stringify({ schemaVersion: 1, parameters: [order, quantity] }) }],
      page: 1, pageSize: 20, total: 1 });
    vi.mocked(updateNotificationTemplate).mockResolvedValue(template);
    const wrapper = mountWithPermissions(['notifications.templates.read', 'notifications.templates.update', 'notifications.templates.publish']);
    try {
      await flushPromises();
      await wrapper.get('[data-testid="notification-templates-load"]').trigger('click');
      await flushPromises();
      expect(wrapper.find('[data-testid="notification-templates-workflow"]').exists()).toBe(false);
      expect(wrapper.find('[data-testid="notification-templates-length-quantity"]').exists()).toBe(false);
      const length = wrapper.getComponent('[data-testid="notification-templates-length-orderNo"]');
      await length.setValue(513);
      expect(wrapper.get('[data-testid="notification-templates-publish"]').attributes('disabled')).toBeUndefined();
      await length.setValue(256);
      expect(wrapper.get('[data-testid="notification-templates-publish"]').attributes('disabled')).toBeDefined();
      await wrapper.get('[data-testid="notification-templates-save"]').trigger('click');
      await flushPromises();
      expect(updateNotificationTemplate).toHaveBeenCalledWith(template.id, expect.objectContaining({
        parameterSchema: { schemaVersion: 1, parameters: [{ ...order, maxLength: 256 }, quantity] }
      }), expect.any(AbortSignal));
    } finally { wrapper.unmount(); }
  });

  it('仅有 read 时不显示创建、保存与发布', async () => {
    const wrapper = mountWithPermissions(['notifications.templates.read']);
    await flushPromises();

    expect(wrapper.find('[data-testid="notification-templates-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="notification-templates-save"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="notification-templates-publish"]').exists()).toBe(false);
  });

  it('create-only 只显示创建', async () => {
    const wrapper = mountWithPermissions([
      'notifications.templates.read',
      'notifications.templates.create'
    ]);
    await flushPromises();

    expect(wrapper.find('[data-testid="notification-templates-create"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="notification-templates-save"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="notification-templates-publish"]').exists()).toBe(false);
  });

  it('选中草稿后 update/publish 各自独立显示', async () => {
    const wrapper = mountWithPermissions([
      'notifications.templates.read',
      'notifications.templates.update',
      'notifications.templates.publish'
    ]);
    await flushPromises();
    await wrapper.get('[data-testid="notification-templates-load"]').trigger('click');
    await flushPromises();

    expect(wrapper.find('[data-testid="notification-templates-create"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="notification-templates-save"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="notification-templates-publish"]').exists()).toBe(true);
  });

  it('列表明确显示草稿或最新发布版本', async () => {
    listMock.mockResolvedValue({
      items: [
        template,
        {
          ...template,
          id: '0198f36e-f7a7-7c52-9cbb-774e67411202',
          templateKey: 'order.delivered',
          latestPublishedVersionId: '0198f36e-f7a7-7c52-9cbb-774e67411203',
          latestPublishedVersionNumber: 2,
          latestContentHash: 'sha256:published',
          latestContentClassificationKey: 'c1'
        }
      ],
      page: 1,
      pageSize: 20,
      total: 2
    });

    const wrapper = mountWithPermissions(['notifications.templates.read']);
    await flushPromises();

    const states = wrapper.findAll('[data-testid="notification-templates-state"]');
    expect(states).toHaveLength(2);
    expect(states[0].text()).toContain('草稿');
    expect(states[1].text()).toContain('已发布 v2');
  });

  it('列表展示语言标签并在选中后提示缺失语言', async () => {
    const wrapper = mountWithPermissions([
      'notifications.templates.read',
      'notifications.templates.update'
    ]);
    await flushPromises();

    expect(wrapper.get('[data-testid="notification-templates-locale-tag"]').text()).toBe('zh-CN');
    await wrapper.get('[data-testid="notification-templates-load"]').trigger('click');
    await flushPromises();

    expect(wrapper.find('[data-testid="notification-templates-locale-hints"]').exists()).toBe(true);
    expect(wrapper.findAll('[data-testid="notification-templates-missing-locale"]')).toHaveLength(1);
    expect(wrapper.get('[data-testid="notification-templates-missing-locale"]').text()).toBe('en-US');
  });

  it('定位正文错误并保留输入，修正后按所选语言创建纯文本草稿', async () => {
    vi.mocked(createNotificationTemplate).mockRejectedValueOnce({
      status: 400,
      code: 'notifications.template_validation_failed',
      errors: { 'draftBody.text': ['请声明正文占位符。'] }
    }).mockResolvedValueOnce({
      ...template,
      localeTag: 'en-US',
      defaultLocaleTag: 'en-US'
    });
    const wrapper = mountWithPermissions([
      'notifications.templates.read',
      'notifications.templates.create'
    ]);
    await flushPromises();

    await wrapper
      .get('[data-testid="notification-templates-locale"]')
      .findComponent({ name: 'ElSelect' })
      .setValue('en-US');
    await wrapper
      .get('[data-testid="notification-templates-default-locale"]')
      .findComponent({ name: 'ElSelect' })
      .setValue('en-US');
    await wrapper.get('[data-testid="notification-templates-key"]').setValue('order.shipped.en');
    await wrapper.get('[data-testid="notification-templates-subject"]').setValue('Shipped');
    const body = wrapper.get<HTMLTextAreaElement>('[data-testid="notification-templates-body"]');
    await body.setValue('Your order {orderNo}');
    await wrapper.get('[data-testid="notification-templates-create"]').trigger('click');
    await flushPromises();
    expect(body.element.value).toBe('Your order {orderNo}');
    await vi.waitFor(() => expect(body.element.closest('.el-form-item')?.textContent)
      .toContain('请声明正文占位符。'));

    await body.setValue('Your order shipped');
    await wrapper.get('[data-testid="notification-templates-create"]').trigger('click');
    await flushPromises();

    expect(createNotificationTemplate).toHaveBeenLastCalledWith({
      templateKey: 'order.shipped.en',
      localeTag: 'en-US',
      defaultLocaleTag: 'en-US',
      channelKey: 'inbox',
      contentCategoryKey: 'transactional',
      draftSubject: 'Shipped',
      draftBody: { text: 'Your order shipped' },
      parameterSchema: { schemaVersion: 1, parameters: [] }
    }, expect.any(AbortSignal));
  });

  const field = (name: string) => '[data-testid="notification-templates-' + name + '"]';
  const permissions = (...actions: string[]) => actions.map(action => 'notifications.templates.' + action);
  const page = { items: [template], page: 1, pageSize: 20, total: 1 };

  it('没有模板读取权限时不请求列表或额外渠道', async () => {
    const wrapper = mountWithPermissions([...permissions('create'), 'notifications.provider_profiles.read']);
    await flushPromises();
    expect(typesMock).not.toHaveBeenCalled();
    expect(listMock).not.toHaveBeenCalled();
    expect(wrapper.find(field('create')).exists()).toBe(false);
  });

  it('模板创建权限不隐含渠道目录权限', async () => {
    const wrapper = mountWithPermissions(permissions('read', 'create'));
    await flushPromises();
    expect(typesMock).not.toHaveBeenCalled();
    expect(wrapper.get(field('channel')).text()).toContain('inbox');
  });

  it('可选渠道目录失败不阻止读取模板或创建站内信', async () => {
    typesMock.mockRejectedValueOnce(new Error('offline'));
    const wrapper = mountWithPermissions([...permissions('read', 'create'), 'notifications.provider_profiles.read']);
    await flushPromises();
    expect(typesMock).toHaveBeenCalledWith(expect.any(AbortSignal));
    expect(showWarning).toHaveBeenCalledTimes(1);
    expect(wrapper.get(field('channel')).text()).toContain('inbox');
    expect(wrapper.get(field('load')).text()).toBe(template.templateKey);
  });

  it('只有发布权限时不能修改正文或参数，沿用当前模板最近一次分级', async () => {
    const published = { ...template, latestContentClassificationKey: 's2', latestPublishedVersionNumber: 1 };
    listMock.mockResolvedValueOnce({ ...page, items: [published] });
    vi.mocked(publishNotificationTemplate).mockResolvedValueOnce({ ...published, version: 2 });
    const wrapper = mountWithPermissions(permissions('read', 'publish'));
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    expect(wrapper.get(field('subject')).attributes('disabled')).toBeDefined();
    expect(wrapper.find(field('parameter-add')).exists()).toBe(false);
    expect(wrapper.find(field('save')).exists()).toBe(false);
    await wrapper.get(field('publish')).trigger('click');
    await flushPromises();
    expect(publishNotificationTemplate).toHaveBeenCalledWith(template.id,
      { version: 1, contentClassificationKey: 's2' }, expect.any(AbortSignal));
  });

  it('待添加参数和未保存正文均阻止发布，未添加的参数不能静默丢弃', async () => {
    const wrapper = mountWithPermissions(permissions('read', 'update', 'publish'));
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    await wrapper.get(field('parameter-name')).setValue('count');
    expect(wrapper.get(field('publish')).attributes('disabled')).toBeDefined();
    await wrapper.get(field('save')).trigger('click');
    await flushPromises();
    expect(updateNotificationTemplate).not.toHaveBeenCalled();
    expect(showWarning).toHaveBeenCalledTimes(1);
    await wrapper.get(field('parameter-add')).trigger('click');
    expect(wrapper.get(field('publish')).attributes('disabled')).toBeDefined();
    await wrapper.get(field('parameter-remove')).trigger('click');
    expect(wrapper.get(field('publish')).attributes('disabled')).toBeUndefined();
    await wrapper.get(field('body')).setValue('本地修改');
    expect(wrapper.get(field('publish')).attributes('disabled')).toBeDefined();
  });

  it.each(['bad', '{"schemaVersion":2,"parameters":[]}',
    '{"schemaVersion":1,"parameters":[{"name":"count","typeKey":"integer","required":true,"maxLength":10}]}'
  ])('拒绝异常参数定义，不能将其作为空参数草稿继续保存或发布 %s', async draftParameterSchemaJson => {
    listMock.mockResolvedValueOnce({ ...page, items: [{ ...template, draftParameterSchemaJson }] });
    const wrapper = mountWithPermissions(permissions('read', 'update', 'publish'));
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    expect(showWarning).toHaveBeenCalledTimes(1);
    expect(wrapper.find(field('publish')).exists()).toBe(false);
    expect(wrapper.find(field('save')).exists()).toBe(false);
  });

  it('保存期间切换租户终止旧请求，迟到结果不会刷新新租户', async () => {
    let done!: (result: typeof template) => void;
    const update = vi.mocked(updateNotificationTemplate);
    update.mockImplementationOnce(() => new Promise(resolve => { done = resolve; }));
    const wrapper = mountWithPermissions(permissions('read', 'update'));
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    const button = wrapper.get(field('save'));
    await Promise.all([button.trigger('click'), button.trigger('click')]);
    await flushPromises();
    expect(update).toHaveBeenCalledTimes(1);
    const session = useSessionStore();
    const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf298';
    session.currentUser = { ...session.currentUser!, tenantId, scope: 'tenant:' + tenantId.replaceAll('-', '') };
    expect(update.mock.calls[0][2]?.aborted).toBe(true);
    done(template);
    await flushPromises();
    expect(listMock).toHaveBeenCalledTimes(2);
    expect(showSuccess).not.toHaveBeenCalled();
    expect(wrapper.find(field('body')).exists()).toBe(false);
  });

  it('表单校验开始时撤权不再写入', async () => {
    const wrapper = mountWithPermissions(permissions('read', 'update'));
    await flushPromises();
    await wrapper.get(field('load')).trigger('click');
    const click = wrapper.get(field('save')).trigger('click');
    const session = useSessionStore();
    session.currentUser = { ...session.currentUser!, permissions: permissions('read') };
    await click;
    await flushPromises();
    expect(updateNotificationTemplate).not.toHaveBeenCalled();
    expect(wrapper.find(field('save')).exists()).toBe(false);
  });
});
