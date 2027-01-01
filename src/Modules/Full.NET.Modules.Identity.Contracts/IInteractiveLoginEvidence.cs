namespace Full.NET.Modules.Identity.Contracts;

/// <summary>已核实的交互登录，仅暴露核销标识和发生时间。</summary>
/// <param name="Id">登录事实标识。</param>
/// <param name="OccurredAtUtc">认证通过的时间。</param>
public sealed record InteractiveLogin(Guid Id, DateTimeOffset OccurredAtUtc);

/// <summary>仅核验当前租户用户的原始密码登录，不将切换租户或续期视为登录。</summary>
public interface IInteractiveLoginEvidence
{
    /// <summary>核实当前会话在最近十分钟内的成功登录。</summary>
    /// <param name="binding">认证中间件验证的当前用户绑定。</param>
    /// <param name="clientId">配置中指定的登录客户端。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>有效原件，缺失或不符合条件时为空。</returns>
    Task<InteractiveLogin?> FindAsync(SessionBindingSnapshot binding, string clientId, CancellationToken token);
}
