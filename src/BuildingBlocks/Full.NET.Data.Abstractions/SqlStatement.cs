namespace Full.NET.Data.Abstractions;

/// <summary>
/// 携带 Scope + Binding 元数据的 SQL 语句不可变包装器，是数据访问层的核心执行单元。
/// </summary>
/// <remarks>
/// <para>
/// 设计意图：将原本裸字符串 SQL 提升为包含租户边界声明的强类型对象，配合 SqlScopeGuard
/// 在执行前进行静态安全校验。所有属性在构造时一次性初始化，record 语义保证不可变性，
/// 避免执行途中被修改导致校验失效。
/// </para>
/// <para>
/// 不变量约束：
/// 1) Name 非空且在当前模块内唯一，用于异常定位与性能观测；
/// 2) Text 为有效 SQL，当 Scope = TenantRequired 时必须在受支持的谓词或 INSERT VALUES
///    形状中使用 @TenantId 参数；
/// 3) Scope 与 TenantBinding 的组合必须符合 SqlScopeGuard 合法矩阵。
/// </para>
/// </remarks>
/// <param name="Name">模块内唯一的语句名称，例如 <c>organization.unit.insert</c>；用于诊断和指标，不参与 SQL 执行。</param>
/// <param name="Text">受信 SQL 文本；数据值通过 Dapper 命名参数传入，不拼接到文本。执行前先校验作用域，提供程序可按目标方言转换文本。</param>
/// <param name="Scope">决定语句允许在哪种数据访问上下文中执行。</param>
/// <param name="TenantBinding">决定是否由执行器注入可信的租户参数。</param>
public sealed record SqlStatement(
    string Name,
    string Text,
    SqlDataScope Scope,
    SqlTenantBinding TenantBinding)
{
    /// <summary>生成的多结果查询在 PostgreSQL 和 Oracle 使用已登记的静态行读取器。</summary>
    public bool UseStaticRowMaterializers { get; init; }

    /// <summary>
    /// 使用默认 None 绑定构造语句，适用于 Global 或 HostOnly Scope。
    /// </summary>
    /// <param name="Name">语句唯一标识名称。</param>
    /// <param name="Text">原始 SQL 文本。</param>
    /// <param name="Scope">数据访问边界声明。</param>
    public SqlStatement(
        string Name,
        string Text,
        SqlDataScope Scope)
        : this(Name, Text, Scope, SqlTenantBinding.None)
    {
    }

    /// <summary>
    /// 三元解构器，用于不需要 TenantBinding 的场景（如多结果集投影器）。
    /// </summary>
    /// <param name="Name">语句名称输出。</param>
    /// <param name="Text">SQL 文本输出。</param>
    /// <param name="Scope">数据边界输出。</param>
    public void Deconstruct(
        out string Name,
        out string Text,
        out SqlDataScope Scope)
    {
        Name = this.Name;
        Text = this.Text;
        Scope = this.Scope;
    }
}
