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
        foreach (var module in new[] { "GoView", "K3Cloud", "Ocr", "SerialNumbers", "Payments" })
        {
            var sibling = Path.Combine(root, "src", "Modules", $"Full.NET.Modules.{module}.Contracts");
            // 独立项目收回后，本机可能仍保留 bin/obj。检查源文件和项目文件，不能由旧构建目录决定架构结果。
            var remaining = Directory.Exists(sibling)
                ? Directory.EnumerateFiles(sibling, "*", SearchOption.AllDirectories)
                    .Where(file => !IsBuildOutputPath(file)).ToArray()
                : Array.Empty<string>();
            Assert.HasCount(0, remaining, $"{module} 不得保留独立 Contracts 文件。\n" + string.Join('\n', remaining));
            Assert.IsTrue(
                Directory.EnumerateFiles(Path.Combine(root, "src", "Modules", $"Full.NET.Modules.{module}", "Contracts"),
                    "*.cs", SearchOption.AllDirectories).Any(file => !IsBuildOutputPath(file)),
                $"{module} 必须在主项目内保留 Contracts 目录。");
        }
    }

    [TestMethod]
    public void Standalone_contracts_require_a_consumer_outside_the_owner_and_composition()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var projects = new[] { "src", "samples" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.csproj", SearchOption.AllDirectories))
            .Where(path => !IsBuildOutputPath(path))
            .ToArray();
        var consumers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var project in projects)
        {
            var owner = Path.GetFileNameWithoutExtension(project);
            foreach (var reference in System.Xml.Linq.XDocument.Load(project).Descendants("ProjectReference"))
            {
                var include = (string?)reference.Attribute("Include");
                if (include is null || !include.EndsWith(".Contracts.csproj", StringComparison.Ordinal))
                    continue;

                var path = Path.GetFullPath(include.Replace('\\', '/'), Path.GetDirectoryName(project)!);
                if (!Path.GetFileName(path).StartsWith("Full.NET.Modules.", StringComparison.Ordinal))
                    continue;

                Assert.AreNotEqual("Full.NET.Composition", owner, $"组合根应通过模块入口装配，移除冗余的 {include}。");
                if (!string.Equals(Path.GetFileName(path), owner + ".Contracts.csproj", StringComparison.Ordinal))
                    consumers.Add(path);
            }
        }

        var unused = projects.Where(path => Path.GetFileName(path).StartsWith("Full.NET.Modules.", StringComparison.Ordinal)
            && path.EndsWith(".Contracts.csproj", StringComparison.Ordinal)
            && !consumers.Contains(path)).ToArray();
        Assert.HasCount(0, unused, "没有独立消费方的契约应收回所属主模块。\n" + string.Join('\n', unused));
    }

    private static bool IsBuildOutputPath(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
        || path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
        || path.Contains($"{Path.DirectorySeparatorChar}artifacts{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);
}
