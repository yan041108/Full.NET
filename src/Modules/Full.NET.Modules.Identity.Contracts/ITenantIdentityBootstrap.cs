using Full.NET.Abstractions.Results;

namespace Full.NET.Modules.Identity.Contracts;

/// <summary>租户开通通过 Identity 契约初始化默认角色，不参与 Tenancy 的本地事务。</summary>
public interface ITenantDefaultRoleInitializer
{
    /// <summary>初始化租户默认角色，重复调用保留已经写入的角色和权限。</summary>
    /// <param name="tenantId">要初始化默认角色的租户标识。</param>
    /// <param name="cancellationToken">请求取消令牌。</param>
    /// <returns>默认角色均已就绪时返回成功且值为 true；角色编码冲突等业务拒绝作为失败结果返回。</returns>
    Task<Result<bool>> EnsureRolesAsync(Guid tenantId, CancellationToken cancellationToken);
}

/// <summary>由经验证的平台会话初始化首批账号与成员。</summary>
public interface ITenantIdentityBootstrap
{
    /// <summary>验证操作人当前仍持有真实的平台超管会话，可重试租户身份初始化。</summary>
    /// <param name="cancellationToken">请求取消令牌。</param>
    /// <returns>当前 Host 会话具备初始化权限且主体仍为平台超级管理员时返回 true。</returns>
    /// <remarks>这是操作前检查；实际初始化还会重新验证会话并要求强身份复核。</remarks>
    Task<bool> CanInitializeAsync(CancellationToken cancellationToken);

    /// <summary>在已认证平台会话中安装默认角色，并按请求建立首批成员。</summary>
    /// <param name="tenantId">目标活动租户标识。</param>
    /// <param name="request">首批成员配置和当前操作人的身份复核凭据。</param>
    /// <param name="cancellationToken">请求取消令牌。</param>
    /// <returns>只安装角色时返回空数组；初始化成员时返回各成员当前状态，待激活不等于已取得席位。</returns>
    /// <remarks>成员建立和席位激活分阶段执行；业务失败不表示此前已提交的工作已回滚。</remarks>
    Task<Result<TenantInitialMember[]>> InitializeAsync(Guid tenantId, InitializeTenantIdentityRequest request,
        CancellationToken cancellationToken);
}

/// <summary>选择已有账号时只传用户名，新建账号时同时提供接收邮箱。</summary>
/// <param name="Username">已有账号的用户名或要创建的用户名。</param>
/// <param name="Email">新账号的接收邮箱；选择已有账号时省略。</param>
public sealed record TenantInitialAccount(string Username, string? Email = null);

/// <summary>可先只安装三种角色，首批成员配置需要指定所有者并验证平台超管身份。</summary>
/// <param name="Owner">首任所有者账号；初始化成员时必填。</param>
/// <param name="Admin">可选的首批管理员账号。</param>
/// <param name="Member">可选的首批普通成员账号。</param>
/// <param name="CurrentPassword">当前平台操作人的密码，用于强身份复核。</param>
/// <param name="TotpCode">当前平台操作人的一次性验证码，是否需要由复核策略决定。</param>
/// <remarks>三个账号参数均省略时仅安装角色，仍需强身份复核。</remarks>
public sealed record InitializeTenantIdentityRequest(TenantInitialAccount? Owner = null,
    TenantInitialAccount? Admin = null, TenantInitialAccount? Member = null,
    string? CurrentPassword = null, string? TotpCode = null);

/// <summary>首批成员的真实激活状态。邮箱自助设置密码独立于租户席位激活。</summary>
/// <param name="UserId">成员关联的统一账号标识。</param>
/// <param name="Username">成员关联的账号用户名。</param>
/// <param name="MemberRole">租户成员角色机器码。</param>
/// <param name="Status">当前成员状态机器码；待激活时不得视为已加入。</param>
/// <param name="SetPasswordByEmail">是否需要通过邮箱自助设置密码；不表示邮件已送达。</param>
public sealed record TenantInitialMember(Guid UserId, string Username, string MemberRole, string Status, bool SetPasswordByEmail);

/// <summary>Host 操作者初始化租户身份的精确权限。</summary>
public static class TenantIdentityBootstrapPermissions
{
    /// <summary>允许 Host 操作者发起租户身份初始化；执行时仍需校验超管会话并完成身份复核。</summary>
    public const string Initialize = "tenancy.tenants.initialize_identity";
}
