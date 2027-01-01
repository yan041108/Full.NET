import { ref, shallowRef } from 'vue';
import { ElMessage } from 'element-plus';
import { isFullNetProblemDetails } from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import { useHostOperationScope } from './useHostOperationScope';

interface Change {
  permission: string;
  write: (signal: AbortSignal) => Promise<string | { type: 'warning' | 'error'; message: string }>;
  success?: () => void;
  confirm?: { title: string; message: string };
}

/** Host 管理页共用的会话边界。确认框与写请求都归属打开它们的页面和会话。 */
export function useHostManagement(
  readPermission: string,
  reset: () => void,
  reload: () => Promise<void>,
  failed: (error: unknown) => void
) {
  const session = useSessionStore();
  const changing = ref(false);
  const confirmation = shallowRef<Change>();
  const { canRead, begin, invalidate } = useHostOperationScope(session, readPermission, () => {
    confirmation.value = undefined;
    changing.value = false;
    reset();
  }, reload);

  // 列表重读会替换确认时看到的对象，禁止再用旧行或旧选区执行操作。
  function beginList() {
    const request = begin();
    if (request) confirmation.value = undefined;
    return request;
  }

  function change(action: Change): void {
    if (changing.value || confirmation.value || !canRead.value || !session.can(action.permission)) return;
    if (action.confirm) confirmation.value = action;
    else void execute(action);
  }

  function confirmChange(): void {
    const action = confirmation.value;
    confirmation.value = undefined;
    if (action) void execute(action);
  }

  async function execute(action: Change): Promise<void> {
    const request = begin(action.permission);
    if (!request) return;
    changing.value = true;
    try {
      const message = await action.write(request.signal);
      if (!request.current()) return;
      action.success?.();
      if (typeof message === 'string') ElMessage.success(message);
      else ElMessage[message.type](message.message);
      await reload();
    } catch (error) {
      if (!request.current()) return;
      // 冲突后读回最新列表，保留原草稿；禁止用新版本号自动重试旧写入。
      if (isFullNetProblemDetails(error) && error.status === 409) await reload();
      if (request.current()) failed(error);
    } finally {
      if (request.current()) changing.value = false;
      request.finish();
    }
  }

  return { canRead, changing, invalidate, begin, beginList, change, confirmation, confirmChange };
}
