namespace Full.NET.Migrations.DbUp;

/// <summary>
/// 表示一次数据库迁移的执行结果；不包含 SQL 文本、连接信息或异常堆栈。
/// </summary>
/// <param name="Successful">整体迁移是否成功；任一脚本失败即为 <see langword="false"/>。</param>
/// <param name="ExecutedScriptCount">本次实际执行的脚本数量，未执行的已记账脚本不计入。</param>
public sealed record MigrationResult(bool Successful, int ExecutedScriptCount);

/// <summary>
/// 数据库迁移入口；Migrator 通过该接口按当前 Provider 加载 SQL 脚本、执行迁移并记账。
/// </summary>
/// <remarks>
/// <para>Full.NET 同时支持 SQL Server 与 MySQL，迁移脚本按 <c>Migrations.SqlServer</c> 与
/// <c>Migrations.MySql</c> 子目录成对存放，由实现按 <see cref="Full.NET.Data.Abstractions.DatabaseProvider"/>
/// 选择对应脚本集合；SQL 与索引差异必须经双库测试验证，不得以“语法相近”代替。</para>
/// <para>PostgreSQL 和 Oracle 使用提供程序专用基线与增量脚本，按相同的冻结范围记账。
/// Oracle 的 DDL 可能隐式提交，失败或取消不意味着已执行的 DDL 会回滚。</para>
/// <para>已执行脚本通过 DbUp Journal 表持久化记账，重复执行时只运行未记账的新脚本；
/// 迁移失败必须修复后重跑，<see cref="MigrationResult"/> 不携带可重试或可回滚语义。</para>
/// <para>API Host 不得引用或调用本接口；迁移只能由 Migrator 在数据库可达且权限受限的部署单元中执行。</para>
/// </remarks>
public interface IDatabaseMigrationRunner
{
    /// <summary>
    /// 按当前配置的数据库 Provider 执行全部未记账迁移脚本，并返回执行结果。
    /// </summary>
    /// <param name="cancellationToken">用于迁移前检查及支持取消的异步驱动调用；不会中断同步执行的 DbUp 升级。</param>
    /// <returns>成功时返回本次执行脚本数；已记账而跳过的脚本不计入。</returns>
    /// <exception cref="InvalidOperationException">迁移、维护门禁或迁移后的结构校验失败。</exception>
    /// <exception cref="OperationCanceledException">在支持取消的步骤观察到取消；此前已提交的变更不会自动回滚。</exception>
    Task<MigrationResult> MigrateAsync(CancellationToken cancellationToken = default);
}
