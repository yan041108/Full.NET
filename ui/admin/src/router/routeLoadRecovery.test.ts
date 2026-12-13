import { afterEach, describe, expect, it, vi } from 'vitest';
import { flushPromises } from '@vue/test-utils';
import { createMemoryHistory, createRouter } from 'vue-router';
import { ElMessageBox, type MessageBoxData } from 'element-plus';
import { installRouteLoadRecovery, isRouteAssetError } from './routeLoadRecovery';

const confirmed = 'confirm' as unknown as MessageBoxData;

function setup() {
  const error = new TypeError('Failed to fetch dynamically imported module: https://example.invalid/assets/MenusView-old.js');
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: {} },
      { path: '/other', component: {} },
      { path: '/menus', component: () => Promise.reject(error) }
    ]
  });
  const reload = vi.fn();
  const confirm = vi.spyOn(ElMessageBox, 'confirm');
  installRouteLoadRecovery(router, reload);
  return { router, error, reload, confirm };
}

afterEach(() => vi.restoreAllMocks());

describe('路由资源加载失败恢复', () => {
  it('取消保留原页，确认后只刷新到用户选择的路由', async () => {
    const { router, error, confirm, reload } = setup();
    await router.push('/');
    confirm.mockRejectedValueOnce('cancel').mockResolvedValueOnce(confirmed);
    await expect(router.push('/menus')).rejects.toBe(error);
    await flushPromises();
    expect(router.currentRoute.value.path).toBe('/');
    expect(reload).not.toHaveBeenCalled();
    await expect(router.push('/menus?tab=one')).rejects.toBe(error);
    await flushPromises();
    expect(reload).toHaveBeenCalledExactlyOnceWith('/menus?tab=one');
  });

  it('首次进入失败时仍可显式重试，不自动刷新', async () => {
    const { router, error, confirm, reload } = setup();
    confirm.mockResolvedValueOnce(confirmed);
    await expect(router.push('/menus')).rejects.toBe(error);
    await flushPromises();
    expect(confirm.mock.calls[0]?.[2]).toMatchObject({ showCancelButton: false, showClose: false });
    expect(reload).toHaveBeenCalledExactlyOnceWith('/menus');
  });

  it('重复失败只提示一次，成功切换页面后不再重放旧导航', async () => {
    const { router, error, confirm, reload } = setup();
    let approve!: () => void;
    confirm.mockImplementation(() => new Promise(resolve => { approve = () => resolve(confirmed); }));
    await router.push('/');
    await expect(router.push('/menus')).rejects.toBe(error);
    await expect(router.push('/menus')).rejects.toBe(error);
    expect(confirm).toHaveBeenCalledTimes(1);
    await router.push('/other');
    approve();
    await flushPromises();
    expect(reload).not.toHaveBeenCalled();
  });

  it('区分浏览器资源错误和普通接口错误', () => {
    expect(isRouteAssetError(new Error('Unable to preload CSS for /assets/page.css'))).toBe(true);
    expect(isRouteAssetError(new TypeError('Importing a module script failed.'))).toBe(true);
    expect(isRouteAssetError(new TypeError('error loading dynamically imported module: /assets/page.js'))).toBe(true);
    expect(isRouteAssetError(new TypeError('Failed to fetch'))).toBe(false);
    expect(isRouteAssetError(new Error('403'))).toBe(false);
  });
});
