namespace Full.NET.Data.Abstractions;

/// <summary>从显式登记的参考 SQL 中选择语句，最终方言由数据执行边界处理。</summary>
public static class SqlStatementSelector
{
    /// <summary>为已支持的数据库选择显式登记的参考语句。</summary>
    /// <param name="provider">连接实际使用的数据库提供程序。</param>
    /// <param name="sqlServer">SQL Server 的原生语句。</param>
    /// <param name="mySqlReference">MySQL 原文，也是 PostgreSQL 和 Oracle 方言适配的输入。</param>
    /// <param name="distributedReference">已在 TiDB 和 OceanBase 验证的语句。未登记时，两库均拒绝执行。</param>
    /// <returns>保留租户作用域和绑定元数据的原始语句。</returns>
    /// <exception cref="ArgumentOutOfRangeException">提供程序尚未登记参考方言。</exception>
    /// <remarks>锁语义和其他数据库能力需要在实际提供程序上独立验证。</remarks>
    public static SqlStatement SelectReference(
        DatabaseProvider provider,
        SqlStatement sqlServer,
        SqlStatement mySqlReference,
        SqlStatement? distributedReference = null) =>
        provider switch
        {
            DatabaseProvider.SqlServer => sqlServer,
            DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => mySqlReference,
            DatabaseProvider.TiDb or DatabaseProvider.OceanBase when distributedReference is not null => distributedReference,
            _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, "数据库提供程序未登记参考 SQL。"),
        };
}
