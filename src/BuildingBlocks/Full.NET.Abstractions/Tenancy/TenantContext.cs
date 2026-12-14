namespace Full.NET.Abstractions.Tenancy;

/// <summary>
/// 表示已解析的租户上下文，封装唯一标识与显示信息，用于在 Scoped 服务间传递。
/// </summary>
/// <remarks>
/// 该 record 为不可变值语义；创建后代表一次成功的租户解析，字段均不可为 <see langword="null"/> 或空。
/// Host 级别操作不使用该类型，而是通过 <see cref="ICurrentTenant.IsHost"/> 判定。
/// </remarks>
/// <param name="Id">租户的稳定唯一标识，用于数据库过滤和跨服务关联。</param>
/// <param name="Identifier">租户的可读标识符，可用于解析租户，但不能替代已解析的租户 ID 进行数据过滤。</param>
/// <param name="Name">租户的显示名称，用于界面和日志展示。</param>
public sealed record TenantContext(
    Guid Id,
    string Identifier,
    string Name);
