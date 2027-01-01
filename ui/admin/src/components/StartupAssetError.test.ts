import { mount } from '@vue/test-utils';
import { expect, it, vi } from 'vitest';
import StartupAssetError from './StartupAssetError.vue';

it('入口资源失败不展示底层错误，用户主动操作才刷新', async () => {
  const wrapper = mount(StartupAssetError, { attrs: { error: 'internal-diagnostic' } });
  const reload = vi.fn();
  try {
    expect(wrapper.html()).not.toContain('internal-diagnostic');
    expect(wrapper.get('[role="alert"]').text()).not.toBe('');
    vi.stubGlobal('location', { reload });
    expect(reload).not.toHaveBeenCalled();
    await wrapper.get('button').trigger('click');
    expect(reload).toHaveBeenCalledTimes(1);
  } finally {
    vi.unstubAllGlobals();
    wrapper.unmount();
  }
});
