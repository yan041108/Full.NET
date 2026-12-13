import { afterEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createMemoryHistory, createRouter } from 'vue-router';
import PersonalShortcuts from './PersonalShortcuts.vue';
import { personalShortcutKey, readPersonalShortcuts, savePersonalShortcuts } from '../navigation/personal-shortcuts';

const scope = { userId: 'one', tenantId: 'a' };
const key = personalShortcutKey(scope);
const toggle = '[data-testid="shortcut-toggle-current"]';
function changeFromOtherTab(routes: string[], notify = true) {
  savePersonalShortcuts(localStorage, scope, routes, new Set(routes));
  if (notify) window.dispatchEvent(new StorageEvent('storage', { key, storageArea: localStorage }));
}
const wrappers: VueWrapper[] = [];
afterEach(() => { wrappers.splice(0).forEach(wrapper => wrapper.unmount()); vi.restoreAllMocks(); });
async function render() {
  const router = createRouter({ history: createMemoryHistory(), routes: [{ path: '/orders', name: 'orders', component: { template: '<div />' } }, { path: '/other', name: 'other', component: { template: '<div />' } }] });
  await router.push('/orders'); await router.isReady();
  const wrapper = mount(PersonalShortcuts, { props: { scope, switching: false,
    navigation: [{ routeName: 'orders', title: 'Orders' }, { routeName: 'other', title: 'Other' }] }, global: { plugins: [router] } }); wrappers.push(wrapper);
  return { wrapper, router };
}
describe('个人常用入口', () => {
  it('其他标签页新增、取消或清空收藏后，已打开的列表同步并过滤未授权路由', async () => {
    const { wrapper } = await render();
    changeFromOtherTab(['other', 'forbidden']);
    await flushPromises();
    expect(wrapper.get('[data-shortcut-route]').text()).toBe('Other');
    expect(wrapper.findAll('[data-shortcut-route]')).toHaveLength(1);
    changeFromOtherTab(['orders']);
    await flushPromises();
    expect(wrapper.get(toggle).text()).toBe('取消当前收藏');
    localStorage.clear();
    window.dispatchEvent(new StorageEvent('storage', { key: null, storageArea: localStorage }));
    await flushPromises();
    expect(wrapper.find('[data-shortcut-route]').exists()).toBe(false);
  });
  it('存储事件尚未送达时，按本次按钮意图修改最新列表，不能覆盖其他页面的新收藏', async () => {
    const { wrapper } = await render();
    changeFromOtherTab(['other', 'orders'], false);
    await wrapper.get(toggle).trigger('click'); await flushPromises();
    expect(readPersonalShortcuts(localStorage, scope)).toEqual(['other', 'orders']);
    changeFromOtherTab(['other'], false);
    await wrapper.get(toggle).trigger('click'); await flushPromises();
    expect(readPersonalShortcuts(localStorage, scope)).toEqual(['other']);
  });
  it('无法读取最新收藏时不以空列表覆盖存储，允许重试', async () => {
    const { wrapper } = await render();
    changeFromOtherTab(['other'], false);
    const read = vi.spyOn(Storage.prototype, 'getItem').mockImplementationOnce(() => { throw new Error('blocked'); });
    await wrapper.get(toggle).trigger('click'); await flushPromises();
    read.mockRestore();
    expect(readPersonalShortcuts(localStorage, scope)).toEqual(['other']);
    expect(wrapper.get('[role="alert"]').text()).toContain('无法读取');
    await wrapper.get('[data-testid="shortcut-retry"]').trigger('click');
    expect(wrapper.get('[data-shortcut-route]').text()).toBe('Other');
  });
  it('路由守卫阻止导航时搜索保持打开，点击当前页的收藏可以正常关闭', async () => {
    changeFromOtherTab(['orders', 'other']);
    const { wrapper, router } = await render();
    router.beforeEach(to => to.name !== 'other');
    await wrapper.get('[data-shortcut-route="other"]').trigger('click'); await flushPromises();
    expect(wrapper.emitted('navigate')).toBeUndefined();
    await wrapper.get('[data-shortcut-route="orders"]').trigger('click'); await flushPromises();
    expect(wrapper.emitted('navigate')).toHaveLength(1);
  });
  it.each(['切换租户', '撤权', '关闭'])('排队写入期间%s后不再保存旧页面', async reason => {
    const { wrapper } = await render();
    const request = vi.fn((_key: string, _options: LockOptions, _apply: () => void) => Promise.resolve());
    const original = Object.getOwnPropertyDescriptor(navigator, 'locks');
    Object.defineProperty(navigator, 'locks', { configurable: true, value: { request } });
    try {
      await wrapper.get(toggle).trigger('click');
      const [lockKey, options, apply] = request.mock.calls[0]!;
      expect(lockKey).toBe(key);
      expect(options.signal?.aborted).toBe(false);
      if (reason === '关闭') { wrapper.unmount(); wrappers.pop(); }
      else if (reason === '撤权') await wrapper.setProps({ navigation: [] });
      else await wrapper.setProps({ scope: { ...scope, tenantId: 'b' } });
      expect(options.signal?.aborted).toBe(true);
      apply();
      expect(readPersonalShortcuts(localStorage, scope)).toEqual([]);
      expect(readPersonalShortcuts(localStorage, { ...scope, tenantId: 'b' })).toEqual([]);
    } finally {
      if (original) Object.defineProperty(navigator, 'locks', original);
      else Reflect.deleteProperty(navigator, 'locks');
    }
  });
  it('其他标签页已收藏十二项时阻止超限写入，释放名额后可以继续收藏', async () => {
    const { wrapper } = await render();
    const routes = Array.from({ length: 12 }, (_, i) => 'page-' + i);
    await wrapper.setProps({ navigation: [...routes, 'orders'].map(routeName => ({ routeName, title: routeName })) });
    changeFromOtherTab(routes, false);
    await wrapper.get(toggle).trigger('click'); await flushPromises();
    expect(wrapper.get('[role="alert"]').text()).toContain('12');
    expect(readPersonalShortcuts(localStorage, scope)).toEqual(routes);
    changeFromOtherTab(routes.slice(1)); await flushPromises();
    await wrapper.get(toggle).trigger('click'); await flushPromises();
    expect(readPersonalShortcuts(localStorage, scope)).toEqual([...routes.slice(1), 'orders']);
    expect(wrapper.find('[role="alert"]').exists()).toBe(false);
  });
  it('当前白名单路由可收藏、恢复和按名称跳转', async () => {
    const { wrapper, router } = await render(); await wrapper.get('[data-testid="shortcut-toggle-current"]').trigger('click');
    await router.push('/other'); await wrapper.get('[data-shortcut-route="orders"]').trigger('click'); await flushPromises(); expect(router.currentRoute.value.name).toBe('orders');
    expect(wrapper.text()).toContain('取消当前收藏');
  });
  it('撤权立即隐藏目标；切换上下文不显示旧账号或租户的收藏', async () => {
    const { wrapper } = await render(); await wrapper.get('[data-testid="shortcut-toggle-current"]').trigger('click');
    await wrapper.setProps({ navigation: [] }); expect(wrapper.find('[data-shortcut-route]').exists()).toBe(false);
    await wrapper.setProps({ navigation: [{ routeName: 'orders', title: 'Orders' }], scope: { userId: 'one', tenantId: 'b' } });
    expect(wrapper.find('[data-shortcut-route]').exists()).toBe(false);
    await wrapper.setProps({ scope: { userId: 'one', tenantId: 'a' }, switching: true }); expect(wrapper.find('[data-shortcut-route]').exists()).toBe(false);
    expect(wrapper.get('[data-testid="shortcut-toggle-current"]').attributes('disabled')).toBeDefined();
  });
  it('存储不可用时明确提示，不虚构持久化成功', async () => {
    const { wrapper } = await render(); vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => { throw new Error('blocked'); });
    await wrapper.get('[data-testid="shortcut-toggle-current"]').trigger('click'); expect(wrapper.get('[role="alert"]').text()).toContain('无法保存');
    expect(wrapper.find('[data-shortcut-route]').exists()).toBe(false);
  });
});
