export const databaseProviders = Object.freeze(['SqlServer', 'MySql', 'PostgreSql', 'Oracle']);

// 新接入的提供程序从首轮开始要求原始遥测带数据库身份，历史双库报告仍可复算。
export function requiresDatabaseProviderLabel(provider) {
  return provider === 'PostgreSql' || provider === 'Oracle';
}
