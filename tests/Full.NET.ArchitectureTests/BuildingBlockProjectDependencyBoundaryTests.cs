using System.Xml.Linq;

namespace Full.NET.ArchitectureTests;

/// <summary>架构测试：BuildingBlocks 项目引用须符合分层，业务模块不得反向依赖基础设施内部实现。</summary>
[TestClass]
public sealed class BuildingBlockProjectDependencyBoundaryTests
{
    [TestMethod]
    public void Building_block_projects_must_not_reference_business_module_projects()
    {
        var offenders = BuildingBlockProjectDependencyGuard.FindModuleReferences(
            Path.Combine(ArchitectureRepositoryRoot.Find(), "src", "BuildingBlocks"));

        Assert.HasCount(
            0,
            offenders,
            "BuildingBlocks 不得反向引用 Full.NET.Modules.* 项目。违规: "
            + string.Join("; ", offenders));
    }

    [TestMethod]
    public void Module_contract_project_reference_is_detected_by_prefix()
    {
        Assert.IsTrue(
            BuildingBlockProjectDependencyGuard.IsModuleReference(
                @"..\..\Modules\Full.NET.Modules.Settings.Contracts\Full.NET.Modules.Settings.Contracts.csproj"));
    }
}

internal static class BuildingBlockProjectDependencyGuard
{
    internal static IReadOnlyList<string> FindModuleReferences(string buildingBlocksRoot)
    {
        var offenders = new List<string>();
        foreach (var projectPath in Directory.EnumerateFiles(
                     buildingBlocksRoot,
                     "*.csproj",
                     SearchOption.AllDirectories))
        {
            var projectName = Path.GetFileName(projectPath);
            foreach (var reference in XDocument.Load(projectPath)
                         .Descendants("ProjectReference")
                         .Select(element => (string?)element.Attribute("Include"))
                         .Where(include => !string.IsNullOrWhiteSpace(include)))
            {
                if (IsModuleReference(reference!))
                {
                    offenders.Add($"{projectName} -> {reference}");
                }
            }
        }

        return offenders;
    }

    internal static bool IsModuleReference(string projectReference)
    {
        var referencedProject = Path.GetFileNameWithoutExtension(
            projectReference.Replace('\u005c', Path.DirectorySeparatorChar)
                .Replace('/', Path.DirectorySeparatorChar));
        return referencedProject.StartsWith("Full.NET.Modules.", StringComparison.OrdinalIgnoreCase);
    }
}
