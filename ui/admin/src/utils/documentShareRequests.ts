import { nonNilGuid } from './documentShareCreation';

export interface ShareIntent {
  requestKey: string;
  validDays: number;
  maxAccessCount: number | null;
  hasPassword: boolean;
}

// 同一标签页按 Host 账户与文档区分未确认请求。只保存恢复所需的非凭据字段。
export function shareIntentStore(owner: string) {
  const prefix = 'fullnet.documentShare.pending.' + owner + '.';
  const memory = new Map<string, ShareIntent>();
  function read(id: string): ShareIntent | undefined {
    try {
      const raw = sessionStorage.getItem(prefix + id);
      if (!raw) return memory.get(id);
      const value = JSON.parse(raw) as ShareIntent;
      if (nonNilGuid(value.requestKey) && Number.isInteger(value.validDays) && value.validDays > 0 && value.validDays <= 365
        && (value.maxAccessCount === null || (Number.isInteger(value.maxAccessCount) && value.maxAccessCount > 0 && value.maxAccessCount <= 2147483647))
        && typeof value.hasPassword === 'boolean') return value;
    } catch { /* 存储受限时保留当前组件内的重试保护。 */ }
    return memory.get(id);
  }
  function write(id: string, intent: ShareIntent) {
    try { sessionStorage.setItem(prefix + id, JSON.stringify(intent)); memory.delete(id); }
    catch { memory.set(id, intent); }
  }
  function clear(id: string, key: string) {
    // 迟到结果不能删除同一文档后来显式创建的新请求。
    if (read(id)?.requestKey !== key) return;
    memory.delete(id);
    try { sessionStorage.removeItem(prefix + id); }
    catch { /* 存储受限时不影响已确认响应。 */ }
  }
  return { read, write, clear };
}
