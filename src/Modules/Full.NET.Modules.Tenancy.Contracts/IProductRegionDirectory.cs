namespace Full.NET.Modules.Tenancy.Contracts;

/// <summary>只使用产品方核验的账号地域归属，禁止根据请求地址、界面语言或客户端参数推断。</summary>
public interface IProductRegionDirectory
{
    /// <summary>在当前租户内检查指定时刻是否有且仅有一份有效地域证明。</summary>
    /// <param name="productCode">产品稳定编码。</param>
    /// <param name="admissionVersion">产品准入版本。</param>
    /// <param name="userId">参与账号。</param>
    /// <param name="at">业务事实发生时间。</param>
    /// <param name="regionCode">活动允许的地域编码。</param>
    /// <returns>地域唯一且与活动一致时为真。</returns>
    bool Matches(string productCode, int admissionVersion, Guid userId, DateTimeOffset at, string regionCode);
}
