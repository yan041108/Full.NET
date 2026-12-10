using Full.NET.Abstractions.Results;

namespace Full.NET.Modules.Identity.Contracts;

/// <summary>租户开通通过 Identity 契约初始化默认角色，不参与 Tenancy 的本地事务。</summary>
public interface ITenantDefaultRoleInitializer
{
    /// <summary>初始化租户默认角色，重复调用保留已经写入的角色和权限。</summary>
    Task<Result<bool>> EnsureRolesAsync(Guid tenantId, CancellationToken cancellationToken);
}

/// <summary>由经验证的平台会话初始化首批账号与成员。</summary>
public interface ITenantIdentityBootstrap
{
    /// <summary>验证操作人当前仍持有真实的平台超管会话，可重试租户身份初始化。</summary>
    Task<bool> CanInitializeAsync(CancellationToken cancellationToken);

    /// <summary>在已认证平台会话中建立首批成员，沿用可恢复的席位激活流程。</summary>
    Task<Result<TenantInitialMember[]>> InitializeAsync(Guid tenantId, InitializeTenantIdentityRequest request,
        CancellationToken cancellationToken);
}

/// <summary>选择已有账号时只传用户名，新建账号时同时提供接收邮箱。</summary>
public sealed record TenantInitialAccount(string Username, string? Email = null);

/// <summary>可先只安装三种角色，首批成员配置需要指定所有者并验证平台超管身份。</summary>
public sealed record InitializeTenantIdentityRequest(TenantInitialAccount? Owner = null,
    TenantInitialAccount? Admin = null, TenantInitialAccount? Member = null,
    string? CurrentPassword = null, string? TotpCode = null);

/// <summary>首批成员的真实激活状态。邮箱自助设置密码独立于租户席位激活。</summary>
public sealed record TenantInitialMember(Guid UserId, string Username, string MemberRole, string Status, bool SetPasswordByEmail);

/// <summary>Host 操作者初始化租户身份的精确权限。</summary>
public static class TenantIdentityBootstrapPermissions
{
    public const string Initialize = "tenancy.tenants.initialize_identity";
}
