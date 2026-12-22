namespace Full.NET.ArchitectureTests;

/// <summary>独立 Contracts 项目必须与主模块并列；无跨模块消费者时契约留在主项目内目录。</summary>
[TestClass]
public sealed class ContractsProjectLayoutTests
{
    [TestMethod]
    public void Standalone_contracts_projects_use_sibling_directories()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var modulesRoot = Path.Combine(root, "src", "Modules");
        var nested = Directory.EnumerateFiles(modulesRoot, "*.Contracts.csproj", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutputPath(path))
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Where(path =>
            {
                var directory = Path.GetFileName(Path.GetDirectoryName(path)!.Replace('\\', '/'));
                return directory is null
                    || !directory.StartsWith("Full.NET.Modules.", StringComparison.Ordinal)
                    || !directory.EndsWith(".Contracts", StringComparison.Ordinal);
            })
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(0, nested, "独立 Contracts 项目必须位于兄弟目录 Full.NET.Modules.<Module>.Contracts：\n" + string.Join('\n', nested));
    }

    [TestMethod]
    public void Isolation_only_modules_keep_contracts_inside_the_main_project()
    {
        var root = ArchitectureRepositoryRoot.Find();
        foreach (var module in new[] { "GoView", "K3Cloud", "Ocr", "SerialNumbers" })
        {
            var sibling = Path.Combine(root, "src", "Modules", $"Full.NET.Modules.{module}.Contracts");
            Assert.IsFalse(Directory.Exists(sibling), $"{module} 没有跨模块编译期消费者，不得保留独立 Contracts 项目。");
            Assert.IsTrue(
                Directory.Exists(Path.Combine(root, "src", "Modules", $"Full.NET.Modules.{module}", "Contracts")),
                $"{module} 必须在主项目内保留 Contracts 目录。");
        }
    }

    private static bool IsBuildOutputPath(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
        || path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
        || path.Contains($"{Path.DirectorySeparatorChar}artifacts{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);
}
