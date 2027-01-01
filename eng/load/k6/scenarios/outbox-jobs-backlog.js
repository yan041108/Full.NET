import { workloadOptions, runOperation, summarizeWorkload } from '../lib/isolated-workload.js';
import exec from 'k6/execution';

// 独立显式声明写入上限，隔离环境回收消息和待投递记录，达到上限中止并视为未完成。
const maxIterations = Number(__ENV.FULLNET_OUTBOX_MAX_ITERATIONS);
if (!Number.isSafeInteger(maxIterations) || maxIterations < 1) throw new Error('Set FULLNET_OUTBOX_MAX_ITERATIONS');

const scenario = 'outbox-jobs-backlog';
export const options = workloadOptions;

export default function () {
  if (exec.scenario.iterationInTest >= maxIterations) return exec.test.abort('Outbox iteration limit reached');
  runOperation(scenario);
}

export function handleSummary(data) {
  return summarizeWorkload(scenario, data);
}
