import path from 'node:path';

const allowedWarnings = new Map([
  ['MemoryPack.Core.dll', new Set(['IL2104', 'IL3053'])],
  ['Dapper.dll', new Set(['IL2104', 'IL3053'])],
  ['Microsoft.Data.SqlClient.dll', new Set(['IL2104', 'IL3053'])],
  ['Microsoft.Data.SqlClient.Internal.Logging.dll', new Set(['IL2104'])],
  ['System.Configuration.ConfigurationManager.dll', new Set(['IL2104'])],
  ['Confluent.Kafka.dll', new Set(['IL2104'])],
  ['System.Linq.Expressions.dll', new Set(['IL3053'])],
]);

/**
 * ADR-0016：仅 FullNetOracleNative 选装发布才会把 ODP.NET 纳入原生闭包。
 * 默认发布不引用该程序集，因此这些告警码只在选装门禁范围内生效。
 * 注意 NuGet 包名是 Oracle.ManagedDataAccess.Core，但实际程序集文件名是 Oracle.ManagedDataAccess.dll。
 * - IL2104/IL3053：UDT、配置与读取器元数据的反射、Enum.GetValues(Type) 动态路径；
 * - IL3000：ProviderConfig 跟踪参数与 OracleUdt 程序集解析访问 Assembly.Location，
 *   真实发布中由 ILC 以前缀行报告（origin 为 ILC），消息成员必须属于 ODP.NET 才登记。
 */
const oracleNativeWarnings = new Map([
  ['Oracle.ManagedDataAccess.dll', new Set(['IL2104', 'IL3053'])],
  ['ILC', new Set(['IL3000'])],
]);

/**
 * ILC 前缀的 IL3000 不带程序集路径，只有消息成员指向 ODP.NET 时才属于选装登记范围，
 * 避免把其他程序集的同码 Assembly.Location 告警一并放行。
 */
const oracleIlcIl3000Pattern = /IL3000:.*(?:OracleInternal\.|Oracle\.ManagedDataAccess\.)/u;

/**
 * 只接受 ADR-0008/ADR-0016 已登记的第三方程序集级 ILC 告警；自有代码或新告警码必须失败关闭。
 */
export function validatePublishWarnings(publishOutput, host = 'api', options = {}) {
  if (!['api', 'worker', 'migrator', 'log-consumer'].includes(host)) throw new Error('未知 Native 发布告警范围。');
  const scopedWarnings = host === 'log-consumer'
    ? new Map([['Confluent.Kafka.dll', new Set(['IL2104'])]])
    : host === 'migrator' ? new Map([...allowedWarnings].filter(([assembly]) => assembly !== 'Confluent.Kafka.dll')) : allowedWarnings;
  const effectiveWarnings = options.oracleNative
    ? new Map([...scopedWarnings, ...oracleNativeWarnings])
    : scopedWarnings;
  const warnings = [];
  const rejected = [];
  for (const line of publishOutput.split(/\r?\n/)) {
    if (!/warning IL\d{4}:/.test(line)) {
      continue;
    }

    const match = /^(?<origin>.+?)\s+:\s+warning (?<code>IL\d{4}):/.exec(line);
    if (!match?.groups) {
      rejected.push(line.trim());
      continue;
    }

    const assembly = path.basename(match.groups.origin.replace(/\\/g, '/'));
    const code = match.groups.code;
    const allowedCodes = effectiveWarnings.get(assembly);
    const warning = { assembly, code, line: line.trim() };
    warnings.push(warning);
    if (assembly === 'ILC' && code === 'IL3000' && !oracleIlcIl3000Pattern.test(line)) {
      rejected.push(warning.line);
      continue;
    }
    if (!allowedCodes?.has(code)) {
      rejected.push(warning.line);
    }
  }

  if (rejected.length > 0) {
    throw new Error(
      `发现未登记的 Native AOT publish warning：\n${rejected.join('\n')}`
    );
  }

  return warnings;
}
