import { flushPromises, mount } from '@vue/test-utils';
import { createShareSession } from '../test/document-share-fixtures';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import AiAgentToolsView from './AiAgentToolsView.vue';
import { listAiAgentToolCalls, listAiAgentTools } from '../api/ai-agent-tools';

vi.mock('../api/ai-agent-tools', () => ({
  listAiAgentTools: vi.fn(),
  listAiAgentToolCalls: vi.fn()
}));

const listCatalogMock = vi.mocked(listAiAgentTools);

const catalog = 'ai.tools.catalog.read';
const audit = 'ai.tools.calls.read';
function mountView(permissions: string[], tenant = false) {
  const { pinia, session } = createShareSession(permissions);
  if (tenant) {
    const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf296';
    Object.assign(session.currentUser!, { tenantId, scope: 'tenant:' + tenantId.replaceAll('-', '') });
  }
  const wrapper = mount(AiAgentToolsView, { global: { plugins: [pinia] } });
  return { wrapper, session };
}

describe('AiAgentToolsView', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    listCatalogMock.mockResolvedValue([]);
    vi.mocked(listAiAgentToolCalls).mockResolvedValue({ items: [], page: 1, pageSize: 20, total: 0 });
  });

  it.each([false, true])('仅有目录权限时不展示调用审计，租户模式 %s', async tenant => {
    const { wrapper } = mountView([catalog], tenant);
    await flushPromises();
    expect(listCatalogMock).toHaveBeenCalledOnce();
    expect(wrapper.findAll('[role="tab"]')).toHaveLength(1);
    expect(listAiAgentToolCalls).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('宿主审计按需读取，撤销权限后立即清除旧面板并取消请求', async () => {
    const { wrapper, session } = mountView([catalog, audit]);
    await flushPromises();
    expect(listAiAgentToolCalls).not.toHaveBeenCalled();
    await wrapper.get('#tab-audit').trigger('click');
    await flushPromises();
    expect(listAiAgentToolCalls).toHaveBeenCalledOnce();
    const signal = vi.mocked(listAiAgentToolCalls).mock.calls[0]![1];
    session.currentUser = { ...session.currentUser!, permissions: [catalog] };
    await flushPromises();
    expect(signal?.aborted).toBe(true);
    expect(wrapper.find('#tab-audit').exists()).toBe(false);
    wrapper.unmount();
  });

  it('切到租户后即使权限列表暂未更新也不展示跨租户审计', async () => {
    const { wrapper } = mountView([catalog, audit], true);
    await flushPromises();
    expect(wrapper.findAll('[role="tab"]')).toHaveLength(1);
    wrapper.unmount();
  });
});
