const maxRampSeconds = 300;

export function readOpenRampSeconds(value, model) {
  if (value === undefined) return 0;
  if (!/^[1-9]\d*$/.test(value) || !isValidOpenRamp(Number(value), model)) {
    throw new Error('FULLNET_READ_OPEN_RAMP_SECONDS must be an integer from 1 to 300 and requires open_loop');
  }
  return Number(value);
}

export function isValidOpenRamp(rampSeconds, model) {
  return Number.isInteger(rampSeconds) && rampSeconds >= 0 && rampSeconds <= maxRampSeconds &&
    (rampSeconds === 0 || model === 'open_loop');
}

export function readMetric(name, steady, managedCredentials) {
  const tags = [];
  if (steady) tags.push('phase:steady');
  if (managedCredentials && name.startsWith('http_')) tags.push('name:read-heavy-request');
  return tags.length ? `${name}{${tags.join(',')}}` : name;
}

export function readThresholds(profile, model, rampSeconds, managedCredentials = false) {
  const thresholds = Object.fromEntries(Object.entries(profile.thresholds).map(([name, budget]) =>
    [readMetric(name, false, managedCredentials), budget]));
  if (model === 'open_loop') thresholds.dropped_iterations = ['count==0'];
  if (managedCredentials) thresholds[readMetric('http_reqs', false, true)] = ['count>0'];
  if (rampSeconds > 0) {
    // 全程仍须满足原预算，同时独立检查稳态，防止低负载升压稀释稳态结果。
    for (const [name, budget] of Object.entries(profile.thresholds)) {
      thresholds[readMetric(name, true, managedCredentials)] = budget;
    }
    thresholds[readMetric('http_reqs', true, managedCredentials)] = ['count>0'];
  }
  return thresholds;
}

export function readDurationMs(value) {
  // k6 生效选项会把分钟规范化为组合时长，例如把 10m 表示为 10m0s。
  const match = /^(?:(\d+)h)?(?:(\d+)m)?(?:(\d+)s)?$/.exec(value);
  if (!match) return NaN;
  const millis = Number(match[1] ?? 0) * 3_600_000 +
    Number(match[2] ?? 0) * 60_000 + Number(match[3] ?? 0) * 1_000;
  return Number.isSafeInteger(millis) && millis > 0 ? millis : NaN;
}
