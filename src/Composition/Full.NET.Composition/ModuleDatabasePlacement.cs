using System.Collections.Frozen;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Full.NET.UnitTests")]

namespace Full.NET.Composition;

/// <summary>仅在组合根使用命名主库。物理实例和连接预算由部署预检独立校验。</summary>
internal sealed record ModuleDatabaseGroup(string Name, string Primary, IReadOnlyList<string> Modules);

/// <summary>启动时按编译模块清单建立不可变映射。此处不解析凭据，也不启用运行期切库。</summary>
internal sealed class ModuleDatabasePlacement
{
    private readonly FrozenDictionary<string, string> _primaries;

    private ModuleDatabasePlacement(Dictionary<string, string> primaries) =>
        _primaries = primaries.ToFrozenDictionary(StringComparer.Ordinal);

    // 单库同样检查归属。显式配置为空时禁止回退到单库。
    internal static ModuleDatabasePlacement Single(IReadOnlyList<string> enabled) =>
        Create(enabled, [new ModuleDatabaseGroup("default", "default", enabled)]);

    internal static ModuleDatabasePlacement Create(IReadOnlyList<string> enabled, IReadOnlyList<ModuleDatabaseGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(enabled);
        ArgumentNullException.ThrowIfNull(groups);
        FullNetModuleSelection.ValidateEnabledNames(enabled);
        var remaining = enabled.ToHashSet(StringComparer.Ordinal);
        var groupNames = new HashSet<string>(StringComparer.Ordinal);
        var sources = new HashSet<string>(StringComparer.Ordinal);
        var locations = new Dictionary<string, string>(StringComparer.Ordinal);
        var primaries = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in groups)
        {
            if (group is null || !ValidName(group.Name) || !ValidName(group.Primary)
                || !groupNames.Add(group.Name) || !sources.Add(group.Primary) || group.Modules is not { Count: > 0 })
                throw new InvalidOperationException("数据库组和主库必须具名且唯一，分组不能为空。");
            foreach (var module in group.Modules)
            {
                if (!remaining.Remove(module))
                    throw new InvalidOperationException("数据库分组包含未知、未启用或重复映射的模块。");
                locations.Add(module, group.Name);
                primaries.Add(module, group.Primary);
            }
        }
        if (remaining.Count != 0)
            throw new InvalidOperationException("存在未映射的启用模块。");
        ModuleDatabaseDependencies.Validate(locations);
        return new ModuleDatabasePlacement(primaries);
    }

    internal string PrimaryFor(string owner) =>
        !string.IsNullOrEmpty(owner) && _primaries.TryGetValue(owner, out var primary)
            ? primary : throw new InvalidOperationException("数据库操作的模块归属未登记。");

    private static bool ValidName(string? name) =>
        name is { Length: >= 1 and <= 63 } && char.IsAsciiLetterLower(name[0])
        && name.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');
}
