namespace Full.NET.Seeding.Dapper;

/// <summary>
/// 定义 Seed Orchestrator 的非敏感运行选项；账号密码等 Secret 不得放入本节。
/// </summary>
public sealed class SeedOptions
{
    /// <summary>配置节名称。</summary>
    public const string SectionName = "Seeding";

    /// <summary>传给种子贡献者的规范 BCP 47 默认语言标签，默认 <c>zh-CN</c>。</summary>
    public string DefaultLocale { get; set; } = "zh-CN";

    /// <summary>等待数据库级种子独占锁的上限，单位为秒，默认 30，允许 1 到 300；不限制拿到锁后的执行时间。</summary>
    public int LockTimeoutSeconds { get; set; } = 30;
}
