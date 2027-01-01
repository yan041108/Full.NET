/** 空值沿用 Worker 策略。重试次数不包含首次执行。 */
export interface HostJobExecutionPolicy {
  retryCount?: number | null;
  retryDelaySeconds?: number | null;
  executionTimeoutSeconds?: number | null;
}

export interface HostJobDefinitionPolicy extends HostJobExecutionPolicy {
  maxConcurrentExecutions?: number | null;
}

export interface HostJobDefinition extends HostJobDefinitionPolicy {
  id: string;
  jobKey: string;
  handlerKind: string;
  args: HttpJobArgs | null;
  displayName: string;
  description: string | null;
  groupName: string | null;
  isEnabled: boolean;
  allowConcurrentExecutions: boolean;
  createdAtUtc: string;
  updatedAtUtc: string | null;
  version: number;
}

export interface HostJobDefinitionPage {
  items: HostJobDefinition[];
  page: number;
  pageSize: number;
  total: number;
}

export interface HostJobChainStep {
  jobDefinitionId: string;
  executionId: string | null;
  status: HostJobExecution['status'] | 'waiting' | 'skipped' | 'unavailable';
  attemptCount: number | null;
}

export interface HostJobAttempt {
  number: number;
  startedAtUtc: string;
  finishedAtUtc: string;
  status: 'succeeded' | 'failed' | 'cancelled' | 'retry_scheduled';
  errorCode: string | null;
  nextAttemptAtUtc: string | null;
}

export interface HostJobExecution {
  attempts?: HostJobAttempt[] | null;
  restartExecutionId?: string | null;
  id: string;
  chainRootId?: string | null;
  chainStep?: number | null;
  chainLength?: number | null;
  previousExecutionId?: string | null;
  nextExecutionId?: string | null;
  chainSteps?: HostJobChainStep[] | null;
  jobDefinitionId: string;
  jobScheduleId: string | null;
  status: 'pending' | 'running' | 'cancelling' | 'cancelled' | 'succeeded' | 'failed';
  triggerKind: string;
  scheduledForUtc: string | null;
  errorMessage: string | null;
  startedAtUtc: string | null;
  finishedAtUtc: string | null;
  nextAttemptAtUtc: string | null;
  attemptCount: number;
  createdAtUtc: string;
}

export interface HostJobExecutionListQuery {
  page?: number;
  pageSize?: number;
  jobDefinitionId?: string;
  jobScheduleId?: string;
  status?: string;
  fromUtc?: string;
  toUtc?: string;
}

export interface HostJobExecutionPage {
  items: HostJobExecution[];
  page: number;
  pageSize: number;
  total: number;
}

export interface CreateHostJobDefinitionRequest extends HostJobDefinitionPolicy {
  jobKey: string;
  handlerKind: string;
  args?: HttpJobArgs | null;
  displayName: string;
  description?: string | null;
  groupName?: string | null;
  allowConcurrentExecutions?: boolean;
}

export interface UpdateHostJobDefinitionRequest extends HostJobDefinitionPolicy {
  displayName: string;
  description?: string | null;
  groupName?: string | null;
  handlerKind: string;
  args?: HttpJobArgs | null;
  allowConcurrentExecutions: boolean;
  version: number;
}

export interface DisableHostJobDefinitionRequest {
  version: number;
}

export interface EnableHostJobDefinitionRequest {
  version: number;
}

export interface DeleteHostJobDefinitionRequest {
  version: number;
}

/** 作业分组去重选项，对应 Admin.NET ListJobGroup。 */
export interface HostJobGroup {
  groupName: string;
}

export const JOBS_WELL_KNOWN_KEYS = {
  ping: 'jobs.ping'
} as const;

export const JOB_HANDLER_KINDS = {
  ping: 'ping',
  http: 'http'
} as const;

export type JobHandlerKind =
  (typeof JOB_HANDLER_KINDS)[keyof typeof JOB_HANDLER_KINDS];

export interface HttpJobSecretHeaderRef {
  configKey: string;
}

export interface HttpJobArgs {
  url: string;
  method: string;
  headers?: Record<string, string> | null;
  secretHeaders?: Record<string, HttpJobSecretHeaderRef> | null;
  timeoutSeconds?: number | null;
  successStatusCodes?: number[] | null;
}

export const JOB_TRIGGER_KINDS = {
  cron: 'cron',
  oneTime: 'one_time'
} as const;

export const JOB_MISFIRE_POLICIES = {
  skip: 'skip',
  fireOnce: 'fire_once'
} as const;

export interface HostJobSchedulePolicy extends HostJobExecutionPolicy {
  maxRuns?: number | null;
  maxConsecutiveFailures?: number | null;
  maxTotalFailures?: number | null;
  maxCatchUpRuns?: number | null;
  excludedDates?: string[] | null;
  runOnStart?: boolean;
}

export interface HostJobSchedule {
  description?: string | null;
  failureStreak?: number;
  successorIds?: string[] | null;
  policy?: HostJobSchedulePolicy | null;
  id: string;
  jobDefinitionId: string;
  jobDefinitionJobKey: string;
  jobDefinitionDisplayName: string;
  triggerKind: string;
  cronExpression: string | null;
  timeZoneId: string;
  oneTimeAtUtc: string | null;
  misfirePolicy: string;
  isEnabled: boolean;
  nextExecutionAtUtc: string | null;
  lastExecutionAtUtc: string | null;
  completedAtUtc: string | null;
  numberOfRuns: number;
  numberOfErrors: number;
  startTime: string | null;
  endTime: string | null;
  args: string | null;
  createdAtUtc: string;
  updatedAtUtc: string | null;
  version: number;
}

export interface HostJobSchedulePage {
  items: HostJobSchedule[];
  page: number;
  pageSize: number;
  total: number;
}

export interface CreateHostJobScheduleRequest {
  description?: string | null;
  startPaused?: boolean;
  successorIds?: string[] | null;
  policy?: HostJobSchedulePolicy | null;
  jobDefinitionId: string;
  triggerKind: string;
  cronExpression?: string | null;
  timeZoneId: string;
  oneTimeAtUtc?: string | null;
  misfirePolicy: string;
  startTime?: string | null;
  endTime?: string | null;
  args?: string | null;
}

export interface UpdateHostJobScheduleRequest {
  description?: string | null;
  /** 未传时保持原有后继，显式空数组清除。 */
  successorIds?: string[] | null;
  policy?: HostJobSchedulePolicy | null;
  triggerKind: string;
  cronExpression?: string | null;
  timeZoneId: string;
  oneTimeAtUtc?: string | null;
  misfirePolicy: string;
  startTime?: string | null;
  endTime?: string | null;
  args?: string | null;
  version: number;
}

export interface ChangeHostJobScheduleStateRequest {
  version: number;
}

export interface HostJobScheduleDefinitionOption {
  id: string;
  jobKey: string;
  handlerKind: string;
  displayName: string;
}

export interface HostJobScheduleCronPreview {
  humanDescription: string;
  nextExecutionAtUtc: string;
  nextOccurrencesUtc: string[];
}

export interface HostJobHealthBacklog {
  pendingCount: number;
  oldestClaimableCreatedAtUtc: string | null;
  dueRetryCount: number;
  oldestDueRetryAtUtc: string | null;
}

export interface HostJobWorkerInstance {
  instanceId: string;
  hostProfile: string;
  startedAtUtc: string;
  lastHeartbeatAtUtc: string;
  workerVersion: string | null;
  isStale: boolean;
}

export interface HostJobControl {
  dispatchMode: 'running' | 'paused' | 'stopped';
  version: number;
}

export interface HostJobHealth {
  control?: HostJobControl | null;
  registeredHandlers: string[];
  backlog: HostJobHealthBacklog;
  workers: HostJobWorkerInstance[];
}

function validScheduleDescription(value: unknown): boolean {
  return value == null || (typeof value === 'string' && value.trim().length <= 500 && !value.includes('\0'));
}

export const MAX_JOB_EXCLUDED_DATES = 50;

export function isJobExcludedDate(value: unknown): value is string {
  if (typeof value !== 'string' || !/^[0-9]{4}-[0-9]{2}-[0-9]{2}$/.test(value) || value.startsWith('0000')) return false;
  const date = new Date(value + 'T00:00:00Z');
  return Number.isFinite(date.valueOf()) && date.toISOString().slice(0, 10) === value;
}

function validSchedulePolicy(value: unknown, trigger: unknown, misfire: unknown): boolean {
  if (value == null) return true;
  const range = (n: unknown, min: number, max: number) =>
    n == null || (typeof n === 'number' && Number.isInteger(n) && n >= min && n <= max);
  return isRecord(value) && range(value.maxRuns, 1, 2147483647) && range(value.maxConsecutiveFailures, 1, 2147483647)
    && (value.maxCatchUpRuns == null || (trigger === JOB_TRIGGER_KINDS.cron
      && misfire === JOB_MISFIRE_POLICIES.fireOnce && range(value.maxCatchUpRuns, 2, 10)))
    && (value.excludedDates == null || (Array.isArray(value.excludedDates)
      && value.excludedDates.length <= MAX_JOB_EXCLUDED_DATES
      && (trigger === JOB_TRIGGER_KINDS.cron || value.excludedDates.length === 0)
      && value.excludedDates.every(isJobExcludedDate)
      && new Set(value.excludedDates).size === value.excludedDates.length))
    && range(value.maxTotalFailures, 1, 2147483647)
    && range(value.retryCount, 0, 9) && range(value.retryDelaySeconds, 1, 86400)
    && range(value.executionTimeoutSeconds, 1, 86400)
    && (value.runOnStart === undefined || typeof value.runOnStart === 'boolean');
}

function validSuccessors(ids: unknown, first?: string): boolean {
  if (ids == null) return true;
  if (!Array.isArray(ids) || ids.length > 9 || !ids.every(isGuid)) return false;
  const unique = new Set(ids.map(id => id.toLowerCase()));
  return unique.size === ids.length && !unique.has('00000000-0000-0000-0000-000000000000')
    && (!first || !unique.has(first.toLowerCase()));
}

export function isHostJobSchedule(value: unknown): value is HostJobSchedule {
  return isRecord(value)
    && isGuid(value.id)
    && isGuid(value.jobDefinitionId)
    && validScheduleDescription(value.description)
    && validSchedulePolicy(value.policy, value.triggerKind, value.misfirePolicy)
    && validSuccessors(value.successorIds, value.jobDefinitionId)
    && isNonEmptyString(value.jobDefinitionJobKey)
    && isNonEmptyString(value.jobDefinitionDisplayName)
    && isNonEmptyString(value.triggerKind)
    && (value.cronExpression === null || typeof value.cronExpression === 'string')
    && isNonEmptyString(value.timeZoneId)
    && (value.oneTimeAtUtc === null || typeof value.oneTimeAtUtc === 'string')
    && isNonEmptyString(value.misfirePolicy)
    && typeof value.isEnabled === 'boolean'
    && (value.nextExecutionAtUtc === null || typeof value.nextExecutionAtUtc === 'string')
    && (value.lastExecutionAtUtc === null || typeof value.lastExecutionAtUtc === 'string')
    && (value.completedAtUtc === null || typeof value.completedAtUtc === 'string')
    && (value.failureStreak === undefined || Number.isInteger(value.failureStreak))
    && Number.isInteger(value.numberOfRuns)
    && Number.isInteger(value.numberOfErrors)
    && (value.startTime === null || typeof value.startTime === 'string')
    && (value.endTime === null || typeof value.endTime === 'string')
    && (value.args === null || typeof value.args === 'string')
    && typeof value.createdAtUtc === 'string'
    && (value.updatedAtUtc === null || typeof value.updatedAtUtc === 'string')
    && Number.isInteger(value.version);
}

export function isHostJobSchedulePage(
  value: unknown
): value is HostJobSchedulePage {
  return isRecord(value)
    && Array.isArray(value.items)
    && value.items.every(isHostJobSchedule)
    && Number.isInteger(value.page)
    && Number.isInteger(value.pageSize)
    && Number.isInteger(value.total);
}

export function isCreateHostJobScheduleRequest(
  value: unknown
): value is CreateHostJobScheduleRequest {
  return isRecord(value)
    && isGuid(value.jobDefinitionId)
    && validScheduleDescription(value.description)
    && validSchedulePolicy(value.policy, value.triggerKind, value.misfirePolicy)
    && validSuccessors(value.successorIds, value.jobDefinitionId)
    && isNonEmptyString(value.triggerKind)
    && isNonEmptyString(value.timeZoneId)
    && isNonEmptyString(value.misfirePolicy)
    && (value.cronExpression === undefined
      || value.cronExpression === null
      || typeof value.cronExpression === 'string')
    && (value.oneTimeAtUtc === undefined
      || value.oneTimeAtUtc === null
      || typeof value.oneTimeAtUtc === 'string')
    && (value.startTime === undefined
      || value.startTime === null
      || typeof value.startTime === 'string')
    && (value.endTime === undefined
      || value.endTime === null
      || typeof value.endTime === 'string')
    && (value.args === undefined
      || value.args === null
      || typeof value.args === 'string');
}

export function isUpdateHostJobScheduleRequest(
  value: unknown
): value is UpdateHostJobScheduleRequest {
  return isRecord(value)
    && validScheduleDescription(value.description)
    && validSchedulePolicy(value.policy, value.triggerKind, value.misfirePolicy)
    && validSuccessors(value.successorIds)
    && isNonEmptyString(value.triggerKind)
    && isNonEmptyString(value.timeZoneId)
    && isNonEmptyString(value.misfirePolicy)
    && Number.isInteger(value.version)
    && (value.cronExpression === undefined
      || value.cronExpression === null
      || typeof value.cronExpression === 'string')
    && (value.oneTimeAtUtc === undefined
      || value.oneTimeAtUtc === null
      || typeof value.oneTimeAtUtc === 'string')
    && (value.startTime === undefined
      || value.startTime === null
      || typeof value.startTime === 'string')
    && (value.endTime === undefined
      || value.endTime === null
      || typeof value.endTime === 'string')
    && (value.args === undefined
      || value.args === null
      || typeof value.args === 'string');
}

export function isChangeHostJobScheduleStateRequest(
  value: unknown
): value is ChangeHostJobScheduleStateRequest {
  return isRecord(value) && Number.isInteger(value.version);
}

export function isHostJobScheduleDefinitionOption(
  value: unknown
): value is HostJobScheduleDefinitionOption {
  return isRecord(value)
    && isGuid(value.id)
    && isNonEmptyString(value.jobKey)
    && isNonEmptyString(value.handlerKind)
    && isNonEmptyString(value.displayName);
}

function isHttpJobArgs(value: unknown): value is HttpJobArgs {
  return isRecord(value)
    && isNonEmptyString(value.url)
    && isNonEmptyString(value.method)
    && (value.headers === undefined
      || value.headers === null
      || (isRecord(value.headers)
        && Object.values(value.headers).every(item => typeof item === 'string')))
    && (value.secretHeaders === undefined
      || value.secretHeaders === null
      || (isRecord(value.secretHeaders)
        && Object.values(value.secretHeaders).every(
          item => isRecord(item) && typeof item.configKey === 'string'
        )))
    && (value.timeoutSeconds === undefined
      || value.timeoutSeconds === null
      || typeof value.timeoutSeconds === 'number')
    && (value.successStatusCodes === undefined
      || value.successStatusCodes === null
      || (Array.isArray(value.successStatusCodes)
        && value.successStatusCodes.every(code => Number.isInteger(code))));
}

export function isHostJobScheduleDefinitionOptionList(
  value: unknown
): value is HostJobScheduleDefinitionOption[] {
  return Array.isArray(value) && value.every(isHostJobScheduleDefinitionOption);
}

export function isHostJobScheduleCronPreview(
  value: unknown
): value is HostJobScheduleCronPreview {
  return isRecord(value)
    && typeof value.humanDescription === 'string'
    && typeof value.nextExecutionAtUtc === 'string'
    && Array.isArray(value.nextOccurrencesUtc)
    && value.nextOccurrencesUtc.every(item => typeof item === 'string');
}

export function isHostJobHealth(value: unknown): value is HostJobHealth {
  return isRecord(value)
    && (value.control == null || (isRecord(value.control)
      && typeof value.control.dispatchMode === 'string' && ['running', 'paused', 'stopped'].includes(value.control.dispatchMode)
      && typeof value.control.version === 'number' && Number.isSafeInteger(value.control.version) && value.control.version > 0))
    && Array.isArray(value.registeredHandlers)
    && value.registeredHandlers.every(item => typeof item === 'string')
    && isRecord(value.backlog)
    && Number.isInteger(value.backlog.pendingCount)
    && (value.backlog.oldestClaimableCreatedAtUtc === null
      || typeof value.backlog.oldestClaimableCreatedAtUtc === 'string')
    && Number.isInteger(value.backlog.dueRetryCount)
    && (value.backlog.oldestDueRetryAtUtc === null
      || typeof value.backlog.oldestDueRetryAtUtc === 'string')
    && Array.isArray(value.workers)
    && value.workers.every(isHostJobWorkerInstance);
}

function isHostJobWorkerInstance(value: unknown): value is HostJobWorkerInstance {
  return isRecord(value)
    && isGuid(value.instanceId)
    && typeof value.hostProfile === 'string'
    && typeof value.startedAtUtc === 'string'
    && typeof value.lastHeartbeatAtUtc === 'string'
    && (value.workerVersion === null || typeof value.workerVersion === 'string')
    && typeof value.isStale === 'boolean';
}

const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

function hasValidExecutionPolicy(value: Record<string, unknown>): boolean {
  const within = (n: unknown, min: number, max: number) => n == null ||
    (typeof n === 'number' && Number.isInteger(n) && n >= min && n <= max);
  return within(value.retryCount, 0, 9) && within(value.retryDelaySeconds, 1, 86400) &&
    within(value.executionTimeoutSeconds, 1, 86400) &&
    (value.retryDelaySeconds == null || (typeof value.retryCount === 'number' && value.retryCount > 0));
}

function hasValidConcurrencyLimit(value: Record<string, unknown>): boolean {
  const limit = value.maxConcurrentExecutions;
  return limit == null || (value.allowConcurrentExecutions === true && typeof limit === 'number' &&
    Number.isInteger(limit) && limit >= 2 && limit <= 64);
}

export function isHostJobDefinition(value: unknown): value is HostJobDefinition {
  return isRecord(value)
    && hasValidExecutionPolicy(value)
    && hasValidConcurrencyLimit(value)
    && isGuid(value.id)
    && isNonEmptyString(value.jobKey)
    && isNonEmptyString(value.handlerKind)
    && (value.args === null || isHttpJobArgs(value.args))
    && isNonEmptyString(value.displayName)
    && (value.description === null || typeof value.description === 'string')
    && (value.groupName === null || typeof value.groupName === 'string')
    && typeof value.isEnabled === 'boolean'
    && typeof value.allowConcurrentExecutions === 'boolean'
    && typeof value.createdAtUtc === 'string'
    && (value.updatedAtUtc === null || typeof value.updatedAtUtc === 'string')
    && Number.isInteger(value.version);
}

export function isHostJobDefinitionPage(
  value: unknown
): value is HostJobDefinitionPage {
  return isRecord(value)
    && Array.isArray(value.items)
    && value.items.every(isHostJobDefinition)
    && Number.isInteger(value.page)
    && Number.isInteger(value.pageSize)
    && Number.isInteger(value.total);
}

function executionStatus(value: unknown): boolean {
  return value === 'pending' || value === 'running' || value === 'cancelling'
    || value === 'cancelled' || value === 'succeeded' || value === 'failed';
}

// 总览允许跨步跳转。只接受与详情、相邻链接及根执行一致的步骤，不为缺失记录生成入口。
function validSteps(value: Record<string, unknown>, step: number, length: number): boolean {
  const steps = value.chainSteps;
  if (steps == null) return true;
  if (!Array.isArray(steps) || steps.length !== length) return false;
  const jobs = new Set<string>();
  const runs = new Set<string>();
  for (const [index, item] of steps.entries()) {
    if (!isRecord(item) || !isGuid(item.jobDefinitionId) || jobs.has(item.jobDefinitionId)) return false;
    jobs.add(item.jobDefinitionId);
    if (index === step - 1 && (item.executionId !== value.id || item.jobDefinitionId !== value.jobDefinitionId
        || item.status !== value.status || item.attemptCount !== value.attemptCount)) return false;
    if (item.executionId === null) {
      if (item.attemptCount !== null ||
          !(item.status === 'unavailable' || item.status === 'waiting' || item.status === 'skipped')) return false;
      continue;
    }
    if (!isGuid(item.executionId) || runs.has(item.executionId) || !executionStatus(item.status) ||
        typeof item.attemptCount !== 'number' || !Number.isInteger(item.attemptCount) || item.attemptCount < 0 ||
        (index === 0 && item.executionId !== value.chainRootId) ||
        (index === step - 2 && item.executionId !== value.previousExecutionId) ||
        (index === step && item.executionId !== value.nextExecutionId)) return false;
    runs.add(item.executionId);
  }
  return true;
}

function validChain(value: Record<string, unknown>): boolean {
  if (value.chainRootId == null) {
    return value.chainStep == null && value.chainLength == null &&
      value.previousExecutionId == null && value.nextExecutionId == null && value.chainSteps == null;
  }
  const { chainStep: step, chainLength: length, previousExecutionId: previous, nextExecutionId: next } = value;
  return isGuid(value.chainRootId) && typeof step === 'number' && Number.isInteger(step)
    && typeof length === 'number' && Number.isInteger(length) && length >= 2 && length <= 10
    && step >= 1 && step <= length
    && (step === 1 ? previous == null && value.chainRootId === value.id : isGuid(previous) && previous !== value.id)
    && (next == null || (step < length && value.status === 'succeeded' && isGuid(next) && next !== value.id))
    && validSteps(value, step, length);
}

export function isHostJobExecution(value: unknown): value is HostJobExecution {
  return isRecord(value)
    && validChain(value)
    && (value.restartExecutionId == null || isGuid(value.restartExecutionId))
    && (value.attempts == null || (Array.isArray(value.attempts) && value.attempts.length <= 32
      && value.attempts.every(a => isRecord(a) && Number.isInteger(a.number)
        && typeof a.startedAtUtc === 'string' && typeof a.finishedAtUtc === 'string'
        && (a.status === 'succeeded' || a.status === 'failed' || a.status === 'cancelled' || a.status === 'retry_scheduled')
        && (a.nextAttemptAtUtc === null || typeof a.nextAttemptAtUtc === 'string')
        && (a.errorCode === null || (typeof a.errorCode === 'string' && /^jobs\.[a-z0-9_.]{1,91}$/i.test(a.errorCode))))))
    && isGuid(value.id)
    && isGuid(value.jobDefinitionId)
    && (value.jobScheduleId === null || isGuid(value.jobScheduleId))
    && executionStatus(value.status)
    && isNonEmptyString(value.triggerKind)
    && (value.scheduledForUtc === null || typeof value.scheduledForUtc === 'string')
    && (value.errorMessage === null || typeof value.errorMessage === 'string')
    && (value.startedAtUtc === null || typeof value.startedAtUtc === 'string')
    && (value.finishedAtUtc === null || typeof value.finishedAtUtc === 'string')
    && (value.nextAttemptAtUtc === null || typeof value.nextAttemptAtUtc === 'string')
    && Number.isInteger(value.attemptCount)
    && typeof value.createdAtUtc === 'string';
}

export function isHostJobExecutionPage(
  value: unknown
): value is HostJobExecutionPage {
  return isRecord(value)
    && Array.isArray(value.items)
    && value.items.every(isHostJobExecution)
    && Number.isInteger(value.page)
    && Number.isInteger(value.pageSize)
    && Number.isInteger(value.total);
}

/** 判断执行记录是否仍可发起取消请求。 */
export function isHostJobExecutionCancellable(
  status: HostJobExecution['status']
): boolean {
  return status === 'pending' || status === 'running';
}

/** 判断执行记录是否处于取消相关状态。 */
export function isHostJobExecutionCancellationState(
  status: HostJobExecution['status']
): boolean {
  return status === 'cancelling' || status === 'cancelled';
}

export function isCreateHostJobDefinitionRequest(
  value: unknown
): value is CreateHostJobDefinitionRequest {
  return isRecord(value)
    && hasValidExecutionPolicy(value)
    && hasValidConcurrencyLimit(value)
    && isNonEmptyString(value.jobKey)
    && isNonEmptyString(value.handlerKind)
    && (value.args === undefined || value.args === null || isHttpJobArgs(value.args))
    && isNonEmptyString(value.displayName)
    && (value.description === undefined
      || value.description === null
      || typeof value.description === 'string')
    && (value.groupName === undefined
      || value.groupName === null
      || typeof value.groupName === 'string')
    && (value.allowConcurrentExecutions === undefined
      || typeof value.allowConcurrentExecutions === 'boolean');
}

export function isUpdateHostJobDefinitionRequest(
  value: unknown
): value is UpdateHostJobDefinitionRequest {
  return isRecord(value)
    && hasValidExecutionPolicy(value)
    && hasValidConcurrencyLimit(value)
    && isNonEmptyString(value.displayName)
    && isNonEmptyString(value.handlerKind)
    && (value.args === undefined || value.args === null || isHttpJobArgs(value.args))
    && (value.description === undefined
      || value.description === null
      || typeof value.description === 'string')
    && (value.groupName === undefined
      || value.groupName === null
      || typeof value.groupName === 'string')
    && typeof value.allowConcurrentExecutions === 'boolean'
    && Number.isInteger(value.version);
}

export function isDisableHostJobDefinitionRequest(
  value: unknown
): value is DisableHostJobDefinitionRequest {
  return isRecord(value) && Number.isInteger(value.version);
}

export function isEnableHostJobDefinitionRequest(
  value: unknown
): value is EnableHostJobDefinitionRequest {
  return isRecord(value) && Number.isInteger(value.version);
}

export function isDeleteHostJobDefinitionRequest(
  value: unknown
): value is DeleteHostJobDefinitionRequest {
  return isRecord(value) && Number.isInteger(value.version);
}

export function isHostJobGroup(value: unknown): value is HostJobGroup {
  return isRecord(value) && typeof value.groupName === 'string';
}

export function isHostJobGroupList(value: unknown): value is HostJobGroup[] {
  return Array.isArray(value) && value.every(isHostJobGroup);
}

function isGuid(value: unknown): value is string {
  return typeof value === 'string' && guidPattern.test(value);
}

function isNonEmptyString(value: unknown): value is string {
  return typeof value === 'string' && value.trim().length > 0;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}
