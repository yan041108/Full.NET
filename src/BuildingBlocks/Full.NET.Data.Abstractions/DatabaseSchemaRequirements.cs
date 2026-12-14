namespace Full.NET.Data.Abstractions;

/// <summary>当前编译版本要求的迁移清单；生成应用按与 Migrator 相同的冻结清单收窄。</summary>
public static class DatabaseSchemaRequirements
{
    /// <summary>读取当前 Provider 的必需 DbUp 脚本名；缺失资源或非法预设均失败关闭。</summary>
    /// <param name="provider">正式数据库提供程序。</param>
    /// <param name="options">应用冻结迁移清单的位置。</param>
    /// <returns>必须已经在数据库记账的完整脚本名。</returns>
    /// <exception cref="InvalidOperationException">必需的迁移资源缺失，或冻结清单与提供程序不匹配。</exception>
    public static IReadOnlyCollection<string> Read(DatabaseProvider provider, FrameworkManifestMigrationOptions options)
    {
        var selected = FrameworkManifestMigrationScope.TryLoadAllowedScriptNames(options);
        if (provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle)
            return ProviderScripts(provider, selected);
        var available = Available(provider);
        selected ??= available;
        if (selected.Count == 0 || !selected.IsSubsetOf(available))
            throw new InvalidOperationException("Database schema requirements do not match the application manifest.");
        return selected.Select(script => $"Full.NET.Migrations.DbUp.Migrations.{provider}.{script}").ToArray();
    }

    /// <summary>冻结清单的基线范围单独记账，增量按同名脚本依次执行。就绪探针与迁移器共用此方法。</summary>
    /// <param name="provider">使用基线的提供程序，应为 PostgreSQL 或 Oracle。</param>
    /// <param name="selected">生成应用冻结的脚本名集合；为空时使用完整迁移范围。</param>
    /// <returns>基线、增量及适用修复的记账名称，顺序与迁移流程一致。</returns>
    /// <exception cref="InvalidOperationException">迁移资源缺失，或冻结清单缺少 UUID 契约或包含未知脚本。</exception>
    public static string[] ProviderScripts(DatabaseProvider provider, HashSet<string>? selected)
    {
        var incremental = Available(provider);
        var baseline = $"Full.NET.Migrations.DbUp.Baselines.{provider}.sql";
        if (selected is not null)
        {
            var available = Available(DatabaseProvider.MySql);
            if (!selected.IsSubsetOf(available) || !selected.Contains("009_UuidBinaryContract.sql"))
                throw new InvalidOperationException("预设迁移清单缺少 UUID 契约或包含未知脚本。");
            // 基线摘要只覆盖折入基线的脚本；新增独立增量不应使数据库重新执行基线。
            var scope = string.Join("\n", selected.Except(incremental).Order(StringComparer.Ordinal));
            baseline += "." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(scope)));
            incremental.IntersectWith(selected);
        }

        // 单库基线修复单独记账，沿用初建表归属，不改变四库业务迁移清单或已安装的基线摘要。
        List<string> scripts = [baseline];
        if (provider == DatabaseProvider.Oracle)
            scripts.Add("Full.NET.Migrations.DbUp.BaselineRepairs.Oracle.001_ConditionalUniqueness.sql");
        scripts.AddRange(incremental.Order(StringComparer.Ordinal)
            .Select(script => $"Full.NET.Migrations.DbUp.Migrations.{provider}.{script}"));
        if (selected is null || selected.Contains("053_DocumentHostFoundation.sql") || selected.Contains("130_FilesFolder.sql"))
            scripts.Add($"Full.NET.Migrations.DbUp.BaselineRepairs.{provider}.002_ActiveNames.sql");
        return [.. scripts];
    }

    private static HashSet<string> Available(DatabaseProvider name)
    {
        using var stream = typeof(DatabaseSchemaRequirements).Assembly.GetManifestResourceStream($"Full.NET.Schema.{name}")
            ?? throw new InvalidOperationException("Database schema requirements are missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
    }
}
