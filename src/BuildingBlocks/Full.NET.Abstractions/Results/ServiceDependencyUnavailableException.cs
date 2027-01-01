namespace Full.NET.Abstractions.Results;

/// <summary>必要依赖暂时无法给出权威结果，调用方必须停止本次操作。</summary>
/// <remarks>异常只承载稳定故障类别。底层诊断留在依赖边界，禁止将查询或连接信息送入认证管道。</remarks>
public sealed class ServiceDependencyUnavailableException()
    : Exception("A required service is temporarily unavailable.")
{
}
