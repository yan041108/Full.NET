namespace Full.NET.Modularity.Modules;

/// <summary>只读模块清单快照；由 Composition 在装配时物化，禁止运行时变更。</summary>
public interface IFullNetModuleCatalog
{
    /// <summary>按依赖拓扑顺序返回全部模块描述符。</summary>
    /// <returns>当前目录已物化的模块，按依赖拓扑顺序排列；无模块时返回空列表。</returns>
    IReadOnlyList<FullNetModuleDescriptor> List();

    /// <summary>按稳定模块键查找描述符。</summary>
    /// <param name="moduleKey">稳定模块键；查找时忽略首尾空白，使用区分大小写的序号比较。</param>
    /// <returns>匹配的模块描述符；键为空、仅含空白或未登记时返回 <see langword="null"/>。</returns>
    FullNetModuleDescriptor? FindByKey(string moduleKey);
}
