import { workloadOptions, runOperation, summarizeWorkload } from '../lib/isolated-workload.js';

const scenario = 'audit-logging';
export const options = workloadOptions;

export default function () {
  runOperation(scenario);
}

export function handleSummary(data) {
  return summarizeWorkload(scenario, data);
}
