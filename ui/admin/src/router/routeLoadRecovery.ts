import { ElMessageBox } from 'element-plus';
import { START_LOCATION, type Router } from 'vue-router';
import { useAdminI18n } from '../i18n/adminI18n';

/** 只处理浏览器动态导入和 Vite 样式预加载失败，业务接口、权限及普通脚本异常不触发刷新。 */
export function isRouteAssetError(error: unknown): boolean {
  return error instanceof Error &&
    /^(Failed to fetch dynamically imported module|error loading dynamically imported module|Importing a module script failed|Unable to preload CSS for)/i.test(error.message);
}

function reloadRoute(fullPath: string): void {
  // 只改变当前站点的 hash，不使用错误消息内的 URL。重新启动时仍经过完整的会话和路由守卫。
  const target = new URL(window.location.href);
  target.hash = fullPath;
  window.history.replaceState(window.history.state, '', target.href);
  window.location.reload();
}

/** 保留未提交的表单，用户确认后才从最新入口打开目标页面。禁止在网络故障时循环刷新。 */
export function installRouteLoadRecovery(router: Router, reload = reloadRoute): void {
  let prompting = false;
  router.onError((error, to, from) => {
    if (!isRouteAssetError(error)) {
      console.error(error);
      return;
    }
    if (prompting || router.currentRoute.value !== from) return;
    prompting = true;
    const initial = from === START_LOCATION;
    const { t } = useAdminI18n();
    const message = t(initial ? 'routeLoad.initial' : 'routeLoad.message');
    void ElMessageBox.confirm(message, t('routeLoad.title'), {
      type: 'warning',
      confirmButtonText: t('routeLoad.retry'),
      cancelButtonText: t('common.cancel'),
      showCancelButton: !initial,
      showClose: !initial,
      closeOnClickModal: !initial,
      closeOnPressEscape: !initial
    }).then(() => {
      if (router.currentRoute.value === from) reload(to.fullPath);
    }, () => {
      // 取消时保持当前页面和草稿。
    }).finally(() => { prompting = false; });
  });
}
