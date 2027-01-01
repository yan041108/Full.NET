namespace Full.NET.Modules.Points.Contracts;

/// <summary>到账前从首次激活原件核实账号归属，身份关联已撤销或合并时保持待审。</summary>
public interface IActivationApproval
{
    /// <summary>在积分本地事务外核验，不能变更原钱包或发放额。</summary>
    /// <param name="product">已授权产品。</param>
    /// <param name="program">原计划。</param>
    /// <param name="reward">首次发奖业务键。</param>
    /// <param name="user">原受益人。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>原资格仍成立时为真。</returns>
    Task<bool> CanApproveAsync(string product, Guid program, Guid reward, Guid user, CancellationToken token);
}
