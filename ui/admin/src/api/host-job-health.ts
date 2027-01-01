import {
  isHostJobHealth,
  jobsGetHostJobHealth,
  jobsChangeHostJobControl,
  type HostJobControl,
  type HostJobHealth
} from '@fullnet/client-contracts';
import { http } from './http';

/** 读取 Host 作业健康摘要，并对响应结构做失败关闭校验。 */
export async function getHostJobHealth(
  signal?: AbortSignal
): Promise<HostJobHealth> {
  const value = await jobsGetHostJobHealth(http, {}, signal);
  if (!isHostJobHealth(value)) {
    throw new Error('client.invalid_host_job_health');
  }

  return value;
}

/** 导出作业健康聚合模型，供作业监控页与轮询器共享同一权威摘要结构。 */
export type { HostJobHealth };

/** 调度开关必须按确认时的版本提交，冲突后由管理员重新确认。 */
export async function changeHostJobControl(control: HostJobControl, signal: AbortSignal): Promise<void> {
  const result = await jobsChangeHostJobControl(http, { body: control }, signal);
  if (result.dispatchMode !== control.dispatchMode || result.version !== control.version + 1)
    throw new Error('client.invalid_host_job_control');
}
