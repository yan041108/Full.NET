import {
  isHostJobDefinition,
  isHostJobDefinitionPage,
  isHostJobExecution,
  isHostJobExecutionPage,
  isHostJobGroupList,
  JOB_HANDLER_KINDS,
  jobsClearHostJobExecutions,
  jobsCancelHostJobExecution,
  jobsRestartHostJobExecution,
  jobsCreateHostJobDefinition,
  jobsDeleteHostJobDefinition,
  jobsDisableHostJobDefinition,
  jobsEnableHostJobDefinition,
  jobsGetHostJobExecution,
  jobsGetHostJobDefinition,
  jobsListHostJobDefinitions,
  jobsListHostJobExecutions,
  jobsListHostJobGroups,
  jobsTriggerHostJobDefinition,
  jobsTriggerHostJobChain,
  jobsUpdateHostJobDefinition,
  type HostJobDefinition,
  type HostJobDefinitionPolicy,
  type HostJobDefinitionPage,
  type HostJobExecution,
  type HostJobExecutionListQuery,
  type HostJobExecutionPage,
  type HostJobGroup,
  type HttpJobArgs
} from '@fullnet/client-contracts';
import { http } from './http';

/** 按执行记录的来源 ID 查询当前配置，拒绝显示其他对象的响应。 */
export async function getHostJobDefinition(id: string, signal?: AbortSignal): Promise<HostJobDefinition> {
  const value = await jobsGetHostJobDefinition(http, { definitionId: id }, signal);
  if (!isHostJobDefinition(value) || value.id !== id) throw new Error('client.invalid_host_job_definition');
  return value;
}

/** 分页查询 Host 作业定义列表，并对响应页做失败关闭校验。 */
export async function listHostJobDefinitions(
  page = 1,
  pageSize = 20,
  signal?: AbortSignal,
  filters: { jobKey?: string; displayName?: string; groupName?: string; status?: string } = {}
): Promise<HostJobDefinitionPage> {
  const value = await jobsListHostJobDefinitions(
    http,
    { page, pageSize, ...filters },
    signal
  );
  if (!isHostJobDefinitionPage(value)) {
    throw new Error('client.invalid_host_job_definition_page');
  }

  return value;
}

/** 查询 Host 作业分组目录。 */
export async function listHostJobGroups(
  signal?: AbortSignal
): Promise<HostJobGroup[]> {
  const value = await jobsListHostJobGroups(http, {}, signal);
  if (!isHostJobGroupList(value)) {
    throw new Error('client.invalid_host_job_group_list');
  }

  return value;
}

/** 创建 Host 作业定义，并允许声明初始处理器参数与分组信息。 */
export async function createHostJobDefinition(
  jobKey: string,
  handlerKind: string,
  displayName: string,
  args?: HttpJobArgs | null,
  description?: string | null,
  groupName?: string | null,
  allowConcurrentExecutions = false,
  policy: HostJobDefinitionPolicy = {},
  signal?: AbortSignal
): Promise<HostJobDefinition> {
  const value = await jobsCreateHostJobDefinition(
    http,
    {
      body: {
        jobKey,
        handlerKind,
        args: args ?? null,
        displayName,
        description: description ?? null,
        groupName: groupName ?? null,
        allowConcurrentExecutions,
        retryCount: policy.retryCount,
        retryDelaySeconds: policy.retryDelaySeconds,
        maxConcurrentExecutions: policy.maxConcurrentExecutions,
        executionTimeoutSeconds: policy.executionTimeoutSeconds
      }
    },
    signal
  );
  if (!isHostJobDefinition(value)) {
    throw new Error('client.invalid_host_job_definition');
  }

  return value;
}

/** 更新 Host 作业定义，并携带版本号维持乐观并发。 */
export async function updateHostJobDefinition(
  id: string,
  displayName: string,
  description: string | null,
  handlerKind: string,
  args: HttpJobArgs | null,
  version: number,
  groupName?: string | null,
  allowConcurrentExecutions = false,
  policy: HostJobDefinitionPolicy = {},
  signal?: AbortSignal
): Promise<HostJobDefinition> {
  const value = await jobsUpdateHostJobDefinition(
    http,
    {
      definitionId: id,
      body: {
        displayName,
        description,
        handlerKind,
        args,
        groupName: groupName ?? null,
        allowConcurrentExecutions,
        retryCount: policy.retryCount,
        retryDelaySeconds: policy.retryDelaySeconds,
        maxConcurrentExecutions: policy.maxConcurrentExecutions,
        executionTimeoutSeconds: policy.executionTimeoutSeconds,
        version
      }
    },
    signal
  );
  if (!isHostJobDefinition(value)) {
    throw new Error('client.invalid_host_job_definition');
  }

  return value;
}

/** 禁用 Host 作业定义。 */
export async function disableHostJobDefinition(
  id: string,
  version: number,
  signal?: AbortSignal
): Promise<HostJobDefinition> {
  const value = await jobsDisableHostJobDefinition(
    http,
    {
      definitionId: id,
      body: { version }
    },
    signal
  );
  if (!isHostJobDefinition(value)) {
    throw new Error('client.invalid_host_job_definition');
  }

  return value;
}

/** 启用 Host 作业定义。 */
export async function enableHostJobDefinition(
  id: string,
  version: number,
  signal?: AbortSignal
): Promise<HostJobDefinition> {
  const value = await jobsEnableHostJobDefinition(
    http,
    {
      definitionId: id,
      body: { version }
    },
    signal
  );
  if (!isHostJobDefinition(value)) {
    throw new Error('client.invalid_host_job_definition');
  }

  return value;
}

/** 删除 Host 作业定义。 */
export async function deleteHostJobDefinition(
  id: string,
  version: number,
  signal?: AbortSignal
): Promise<void> {
  await jobsDeleteHostJobDefinition(
    http,
    {
      definitionId: id,
      body: { version }
    },
    signal
  );
}

/** 立即触发一次 Host 作业定义执行。 */
export async function triggerHostJobDefinition(
  id: string,
  signal?: AbortSignal, requestId?: string
): Promise<HostJobExecution> {
  const value = await jobsTriggerHostJobDefinition(
    http,
    { definitionId: id, requestId },
    signal
  );
  if (!isHostJobExecution(value) || value.jobDefinitionId !== id || value.triggerKind !== 'manual') {
    throw new Error('client.invalid_host_job_execution');
  }

  return value;
}

/** 整条链仅提交一次，浏览器不自行触发后续任务。 */
export async function triggerHostJobChain(
  definitionId: string, successorIds: string[], signal?: AbortSignal, requestId?: string
): Promise<HostJobExecution> {
  const value = await jobsTriggerHostJobChain(http, { definitionId, requestId, body: { successorIds } }, signal);
  if (!isHostJobExecution(value) || value.jobDefinitionId !== definitionId ||
      value.chainStep !== 1 || value.chainLength !== successorIds.length + 1) {
    throw new Error('client.invalid_host_job_execution');
  }
  return value;
}

/** 分页查询 Host 作业执行记录。 */
export async function listHostJobExecutions(
  query: HostJobExecutionListQuery = {},
  signal?: AbortSignal
): Promise<HostJobExecutionPage> {
  const value = await jobsListHostJobExecutions(
    http,
    {
      page: query.page ?? 1,
      pageSize: query.pageSize ?? 20,
      jobDefinitionId: query.jobDefinitionId,
      jobScheduleId: query.jobScheduleId,
      status: query.status,
      fromUtc: query.fromUtc,
      toUtc: query.toUtc
    },
    signal
  );
  if (!isHostJobExecutionPage(value)) {
    throw new Error('client.invalid_host_job_execution_page');
  }

  return value;
}

/** 查询单条 Host 作业执行详情。 */
export async function getHostJobExecution(
  id: string,
  signal?: AbortSignal
): Promise<HostJobExecution> {
  const value = await jobsGetHostJobExecution(
    http,
    { executionId: id },
    signal
  );
  if (!isHostJobExecution(value)) {
    throw new Error('client.invalid_host_job_execution');
  }

  return value;
}

/** 请求取消 Host 作业执行；pending 直接终态，running 进入 cancelling 并由 Worker 协作停止。 */
export async function cancelHostJobExecution(
  id: string,
  signal?: AbortSignal
): Promise<HostJobExecution> {
  const value = await jobsCancelHostJobExecution(
    http,
    { executionId: id },
    signal
  );
  if (!isHostJobExecution(value)) {
    throw new Error('client.invalid_host_job_execution');
  }

  return value;
}

/** 清空指定作业定义的历史执行记录。 */
export async function clearHostJobExecutions(
  jobDefinitionId: string,
  signal?: AbortSignal
): Promise<void> {
  await jobsClearHostJobExecutions(
    http,
    { jobDefinitionId },
    signal
  );
}

/** 透传作业处理器种类目录，供定义编辑页限制可选处理器并保持与服务端枚举对齐。 */
export { JOB_HANDLER_KINDS };

/** 导出作业定义、执行记录、筛选条件与处理器参数模型，供定义页与执行审计页共享同一契约。 */
export type {
  HostJobDefinition,
  HostJobDefinitionPage,
  HostJobExecution,
  HostJobExecutionListQuery,
  HostJobExecutionPage,
  HostJobGroup,
  HttpJobArgs
};

/** 服务端由中止记录恢复完整顺序，重复提交取得同一回执。 */
export async function restartHostJobExecution(executionId: string, signal?: AbortSignal): Promise<HostJobExecution> {
  const value = await jobsRestartHostJobExecution(http, { executionId }, signal);
  if (!isHostJobExecution(value) || value.id === executionId || value.triggerKind !== 'manual') {
    throw new Error('client.invalid_host_job_execution');
  }
  return value;
}
