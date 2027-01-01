import { computed, inject, watch, type ComputedRef } from 'vue';
import { routerKey } from 'vue-router';

/** 仅接受单一非空 GUID，重复参数、空值和非法输入不能退化为查全部。 */
export function jobReferenceId(value: unknown): string {
  const id = typeof value === 'string' ? value.trim().toLowerCase() : '';
  return /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/.test(id)
    && id !== '00000000-0000-0000-0000-000000000000' ? id : '';
}

/** 同一路由复用页面时，同步取消上一个对象的读写和确认框。嵌入列表保持父组件给定的范围。 */
export function useHostJobTarget(
  key: 'definitionId' | 'scheduleId',
  canRead: ComputedRef<boolean>,
  invalidate: () => void,
  reload: () => Promise<void>,
  embedded = false
) {
  const router = inject(routerKey, null);
  const name = key === 'definitionId' ? 'host-jobs' : 'host-job-schedules';
  const active = computed(() => !embedded && router?.currentRoute.value.name === name);
  const targetId = computed(() => {
    const value = active.value ? router?.currentRoute.value.query[key] : undefined;
    return value === undefined ? undefined : jobReferenceId(value);
  });

  watch(targetId, () => {
    if (!active.value || !canRead.value) return;
    invalidate();
    void reload();
  }, { flush: 'sync' });

  function clearTarget(): void {
    if (!router || !active.value) return;
    const query = { ...router.currentRoute.value.query };
    delete query[key];
    void router.replace({ name, query });
  }

  return { targetId, clearTarget };
}
