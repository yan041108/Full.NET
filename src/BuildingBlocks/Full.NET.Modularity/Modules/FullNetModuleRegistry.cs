namespace Full.NET.Modularity.Modules;

/// <summary>
/// 在 Composition 启动阶段收集模块注册并执行依赖图去重、循环检测与稳定键唯一性校验。
/// </summary>
/// <remarks>仅在启动装配时修改，不支持并发注册或热加载。注册时复制依赖列表，模块名称必须保持稳定。</remarks>
public sealed class FullNetModuleRegistry
{
    private readonly Dictionary<string, ModuleRegistration> _modules =
        new(StringComparer.Ordinal);

    /// <summary>
    /// 注册一个模块实例；立即校验稳定键和依赖声明，允许依赖模块随后注册。
    /// </summary>
    /// <param name="module">已实现 <see cref="IFullNetModule"/> 的模块实例。</param>
    /// <exception cref="ArgumentNullException">未提供模块实例。</exception>
    /// <exception cref="InvalidOperationException">键缺失或带首尾空白、模块重复注册，或依赖声明缺失、含空白项或重复项。</exception>
    public void Add(IFullNetModule module)
    {
        ArgumentNullException.ThrowIfNull(module);

        var moduleKey = module.Name;
        if (string.IsNullOrWhiteSpace(moduleKey))
        {
            throw new InvalidOperationException(
                $"Module key '{moduleKey}' must not be blank.");
        }

        // 先保证目录快照与注册图使用同一个稳定键，不能等模块回调执行后才发现非法键。
        if (!string.Equals(moduleKey, FullNetModuleDescriptor.NormalizeModuleKey(moduleKey), StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Module key '{moduleKey}' must not contain leading or trailing whitespace.");
        }

        var dependencyKeys = module.Dependencies?.ToArray()
            ?? throw new InvalidOperationException(
                $"Module key '{moduleKey}' must declare a dependency collection.");
        var declaredDependencyKeys = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < dependencyKeys.Length; index++)
        {
            var dependencyKey = dependencyKeys[index];
            if (string.IsNullOrWhiteSpace(dependencyKey))
            {
                throw new InvalidOperationException(
                    $"Module key '{moduleKey}' declares a null or blank dependency key "
                    + $"at index {index}.");
            }

            if (!declaredDependencyKeys.Add(dependencyKey))
            {
                throw new InvalidOperationException(
                    $"Module key '{moduleKey}' declares duplicate dependency key "
                    + $"'{dependencyKey}'.");
            }
        }

        var registration = new ModuleRegistration(moduleKey, dependencyKeys, module);
        if (!_modules.TryAdd(moduleKey, registration))
        {
            var registeredModule = _modules[moduleKey];
            throw new InvalidOperationException(
                $"Module key '{moduleKey}' is already registered by "
                + $"'{registeredModule.Module.GetType().FullName}' and cannot also identify "
                + $"'{module.GetType().FullName}'.");
        }
    }

    /// <summary>
    /// 基于 DFS 拓扑排序返回按依赖顺序排列的模块列表；先执行依赖的模块先出列。
    /// </summary>
    /// <remarks>
    /// 每次调用重新校验依赖图。遍历起点和每个模块的依赖都按稳定键的序号顺序访问；
    /// 最终顺序以先满足依赖为准，不保证全局按键排序。
    /// </remarks>
    /// <returns>当前注册模块的依赖顺序快照；没有模块时返回空列表。</returns>
    /// <exception cref="InvalidOperationException">依赖缺失、依赖图存在环，或模块名称在注册后改变。</exception>
    public IReadOnlyList<IFullNetModule> GetOrderedModules()
    {
        var ordered = new List<IFullNetModule>(_modules.Count);
        var permanent = new HashSet<string>(StringComparer.Ordinal);
        var temporary = new HashSet<string>(StringComparer.Ordinal);

        foreach (var moduleKey in _modules.Keys.OrderBy(key => key, StringComparer.Ordinal))
        {
            Visit(moduleKey, permanent, temporary, ordered);
        }

        return ordered;
    }

    private void Visit(
        string moduleKey,
        ISet<string> permanent,
        ISet<string> temporary,
        ICollection<IFullNetModule> ordered)
    {
        if (permanent.Contains(moduleKey))
        {
            return;
        }

        if (!temporary.Add(moduleKey))
        {
            throw new InvalidOperationException(
                $"A module dependency cycle contains module key '{moduleKey}'.");
        }

        if (!_modules.TryGetValue(moduleKey, out var registration))
        {
            throw new InvalidOperationException(
                $"Module dependency key '{moduleKey}' is not registered.");
        }

        var currentModuleKey = registration.Module.Name;
        if (!string.Equals(registration.Key, currentModuleKey, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Module registered with stable key '{registration.Key}' now reports "
                + $"mutable key '{currentModuleKey ?? "<null>"}'. Module keys must not change "
                + "after registration.");
        }

        foreach (var dependencyKey in registration.Dependencies
                     .OrderBy(key => key, StringComparer.Ordinal))
        {
            if (!_modules.ContainsKey(dependencyKey))
            {
                throw new InvalidOperationException(
                    $"Module key '{moduleKey}' depends on unknown module key "
                    + $"'{dependencyKey}'.");
            }

            Visit(dependencyKey, permanent, temporary, ordered);
        }

        temporary.Remove(moduleKey);
        permanent.Add(moduleKey);
        ordered.Add(registration.Module);
    }

    private sealed record ModuleRegistration(
        string Key,
        IReadOnlyList<string> Dependencies,
        IFullNetModule Module);
}
