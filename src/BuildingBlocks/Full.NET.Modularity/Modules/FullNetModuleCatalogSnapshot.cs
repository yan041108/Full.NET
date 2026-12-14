namespace Full.NET.Modularity.Modules;

/// <summary>不可变模块清单实现，供 Host API 与架构测试读取。</summary>
public sealed class FullNetModuleCatalogSnapshot : IFullNetModuleCatalog
{
    private readonly IReadOnlyList<FullNetModuleDescriptor> _modules;
    private readonly IReadOnlyDictionary<string, FullNetModuleDescriptor> _byKey;

    private FullNetModuleCatalogSnapshot(IReadOnlyList<FullNetModuleDescriptor> modules)
    {
        _modules = modules;
        _byKey = modules.ToDictionary(
            module => module.ModuleKey,
            StringComparer.Ordinal);
    }

    /// <summary>空清单，供未物化完整 Composition 的测试/Migrator 装配兜底。</summary>
    public static FullNetModuleCatalogSnapshot Empty { get; } = new([]);

    /// <summary>
    /// 对注册表进行依赖校验与排序，再将模块描述符物化为目录快照。
    /// </summary>
    /// <param name="registry">已完成模块收集的注册表。</param>
    /// <param name="descriptorFactory">依次为每个模块生成描述符；描述符键须和注册名称完全一致。</param>
    /// <returns>按依赖顺序固定的目录快照；无模块时为空目录。</returns>
    /// <exception cref="ArgumentNullException">未提供注册表或描述符工厂。</exception>
    /// <exception cref="InvalidOperationException">依赖图无效，或工厂未返回有效且键唯一的匹配描述符。</exception>
    public static FullNetModuleCatalogSnapshot FromRegistry(
        FullNetModuleRegistry registry,
        Func<IFullNetModule, FullNetModuleDescriptor> descriptorFactory)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(descriptorFactory);

        var modules = registry.GetOrderedModules();
        var descriptors = new List<FullNetModuleDescriptor>(modules.Count);
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var module in modules)
        {
            var descriptor = descriptorFactory(module)
                ?? throw new InvalidOperationException(
                    $"Descriptor factory returned null for module '{module.Name}'.");
            if (!string.Equals(descriptor.ModuleKey, module.Name, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Descriptor key '{descriptor.ModuleKey}' does not match module name "
                    + $"'{module.Name}'.");
            }

            if (!seenKeys.Add(descriptor.ModuleKey))
            {
                throw new InvalidOperationException(
                    $"Duplicate module descriptor key '{descriptor.ModuleKey}'.");
            }

            descriptors.Add(descriptor);
        }

        return new FullNetModuleCatalogSnapshot(descriptors);
    }

    /// <inheritdoc />
    public IReadOnlyList<FullNetModuleDescriptor> List() => _modules;

    /// <inheritdoc />
    public FullNetModuleDescriptor? FindByKey(string moduleKey)
    {
        if (string.IsNullOrWhiteSpace(moduleKey))
        {
            return null;
        }

        return _byKey.TryGetValue(moduleKey.Trim(), out var descriptor)
            ? descriptor
            : null;
    }
}
