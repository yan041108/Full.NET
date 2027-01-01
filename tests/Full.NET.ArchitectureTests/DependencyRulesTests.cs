using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Full.NET.Modules.Identity;
using Full.NET.Modules.Settings;
using Full.NET.Modules.SerialNumbers;
using Full.NET.Modules.Auditing;
using Full.NET.Modules.Files;
using Full.NET.Modules.Document;
using Full.NET.Modules.DataApproval;
using Full.NET.Modules.Tenancy;
using Full.NET.Modules.ObservabilityAdmin;
using Full.NET.Modules.Workflow;
using NetArchTest.Rules;

namespace Full.NET.ArchitectureTests;

/// <summary>架构测试：模块、Host 与 BuildingBlocks 的项目依赖图与禁止引用规则。</summary>
[TestClass]
public sealed class DependencyRulesTests
{
    private static readonly ReverseContractDependencyDebt[] AllowedReverseContractDependencies = [];

    private static readonly string[] ForbiddenRuntimeDynamicTokens =
    [
        "CSharpCompilation",
        "CSharpSyntaxTree",
        "CSharpScript",
        "Microsoft.CodeAnalysis.CSharp.Scripting",
        "ApplicationPartManager",
        "ApplicationParts.Add",
        "Assembly.LoadFrom",
        "Assembly.LoadFile",
    ];

    private static readonly Assembly[] BuildingBlockAssemblies =
    [
        typeof(Full.NET.Abstractions.Results.Result<>).Assembly,
        typeof(Full.NET.Caching.Fusion.CacheOptions).Assembly,
        typeof(Full.NET.Data.Abstractions.SqlStatement).Assembly,
        typeof(Full.NET.Data.CodeGeneration.Naming.NamingProfile).Assembly,
        typeof(Full.NET.Data.Dapper.ServiceCollectionExtensions).Assembly,
        typeof(Full.NET.Data.MySql.MySqlConnectionStringPolicy).Assembly,
        typeof(Full.NET.Data.Providers.RelationalProvider).Assembly,
        typeof(Full.NET.Hosting.Api.IApiResultMapper).Assembly,
        typeof(Full.NET.Localization.ILocaleNormalizer).Assembly,
        typeof(Full.NET.Migrations.DbUp.IDatabaseMigrationRunner).Assembly,
        typeof(Full.NET.Messaging.Abstractions.MessagingNames).Assembly,
        typeof(Full.NET.Messaging.Kafka.KafkaMessagingOptions).Assembly,
        typeof(Full.NET.Modularity.Modules.IFullNetModule).Assembly,
        typeof(Full.NET.Realtime.IRealtimePublisher).Assembly,
        typeof(Full.NET.Realtime.SignalR.RealtimeOptions).Assembly,
        typeof(Full.NET.Serialization.MemoryPack.MemoryPackIntegrationEventSerializer).Assembly,
        typeof(Full.NET.Seeding.Abstractions.SeedProfile).Assembly,
        typeof(Full.NET.Seeding.Dapper.SeedCommandLine).Assembly,
        typeof(Full.NET.Validation.FluentValidation.ServiceCollectionExtensions).Assembly,
    ];

    // 业务模块的全部程序集：Core（含跨模块契约）与 .Http 承载面都必须遵守数据与基础设施边界。
    private static readonly Assembly[] BusinessModuleAssemblies =
        ProductionAssemblies.BusinessModules;

    [TestMethod]
    public void Production_business_module_assembly_catalog_matches_official_module_projects()
    {
        var root = FindRepositoryRoot();
        const string prefix = "Full.NET.Modules.";
        var expected = Directory
            .EnumerateFiles(Path.Combine(root, "src", "Modules"), "*.csproj", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension)
            .Where(name => name is not null
                && name.StartsWith(prefix, StringComparison.Ordinal)
                && !name[prefix.Length..].Contains('.', StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var actual = BusinessModuleAssemblies
            .Select(assembly => assembly.GetName().Name)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var actualModuleNames = BusinessModuleAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => !type.IsAbstract
                && typeof(Full.NET.Modularity.Modules.IFullNetModule).IsAssignableFrom(type))
            .Select(type => ((Full.NET.Modularity.Modules.IFullNetModule)Activator.CreateInstance(type)!).Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        CollectionAssert.AreEqual(expected, actual);
        CollectionAssert.AreEqual(
            Full.NET.Composition.FullNetModuleSelection.OfficialModuleNames
                .Order(StringComparer.Ordinal)
                .ToArray(),
            actualModuleNames);
    }

    /// <summary>
    /// 锁定每个官方业务程序集都发布授权目录贡献者，避免新模块漏登记权限。
    /// </summary>
    [TestMethod]
    public void Official_business_modules_publish_authorization_catalog_contributors()
    {
        var missing = BusinessModuleAssemblies
            .Where(assembly => !assembly.GetTypes().Any(type =>
                !type.IsAbstract
                && typeof(Full.NET.Modules.Identity.Contracts.IAuthorizationCatalogContributor)
                    .IsAssignableFrom(type)))
            .Select(assembly => assembly.GetName().Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            missing,
            "下列官方模块缺少 IAuthorizationCatalogContributor："
                + string.Join(", ", missing));
    }

    [TestMethod]
    public void BuildingBlocks_DoNotDependOnModules()
    {
        var result = Types.InAssemblies(BuildingBlockAssemblies)
            .ShouldNot()
            .HaveDependencyOn("Full.NET.Modules")
            .GetResult();

        Assert.IsTrue(
            result.IsSuccessful,
            $"BuildingBlocks depending on Modules: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [TestMethod]
    public void BuildingBlock_projects_do_not_reference_business_modules()
    {
        var root = FindRepositoryRoot();
        var buildingBlocksRoot = Path.Combine(root, "src", "BuildingBlocks");
        var modulesRoot = Path.Combine(root, "src", "Modules")
            + Path.DirectorySeparatorChar;
        var offenders = Directory
            .EnumerateFiles(buildingBlocksRoot, "*.csproj", SearchOption.AllDirectories)
            .SelectMany(projectPath => XDocument
                .Load(projectPath)
                .Descendants("ProjectReference")
                .Select(reference => new
                {
                    Project = Path.GetRelativePath(root, projectPath).Replace('\\', '/'),
                    Target = Path.GetFullPath(
                        reference.Attribute("Include")?.Value ?? string.Empty,
                        Path.GetDirectoryName(projectPath)!),
                }))
            .Where(reference => reference.Target.StartsWith(
                modulesRoot,
                StringComparison.OrdinalIgnoreCase))
            .Select(reference => $"{reference.Project} -> "
                + Path.GetRelativePath(root, reference.Target).Replace('\\', '/'))
            .OrderBy(reference => reference, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            $"BuildingBlock projects referencing business modules: {string.Join(", ", offenders)}");
    }

    [TestMethod]
    public void Production_source_rejects_runtime_dynamic_csharp_and_application_part_mutation()
    {
        var root = FindRepositoryRoot();
        var sourceRoot = Path.Combine(root, "src");
        var offenders = Directory
            .EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutputPath(path))
            .Where(path => !IsApprovedCompatibilityPath(path))
            .Select(path => new
            {
                Path = Path.GetRelativePath(root, path).Replace('\\', '/'),
                Content = File.ReadAllText(path),
            })
            .Where(file => ForbiddenRuntimeDynamicTokens.Any(token =>
                file.Content.Contains(token, StringComparison.Ordinal)))
            .Select(file => file.Path)
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(
            0,
            offenders,
            "生产代码禁止运行时动态 C# 编译或 ApplicationPart 变更："
            + Environment.NewLine
            + string.Join(Environment.NewLine, offenders));
    }

    [TestMethod]
    public void Production_modules_do_not_reference_other_module_implementations_or_grant_friend_access()
    {
        var root = FindRepositoryRoot();
        var modulesRoot = Path.Combine(root, "src", "Modules");
        var offenders = Directory
            .EnumerateFiles(modulesRoot, "*.csproj", SearchOption.AllDirectories)
            .SelectMany(FindCrossModuleImplementationReferences)
            .Concat(Directory
                .EnumerateFiles(modulesRoot, "*.cs", SearchOption.AllDirectories)
                .Where(path => !IsBuildOutputPath(path))
                .SelectMany(FindCrossModuleFriendAssemblies))
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(0, offenders, string.Join(Environment.NewLine, offenders));
    }

    [TestMethod]
    public void Production_module_contract_references_are_declared_dependencies()
    {
        var modules = BusinessModuleAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => !type.IsAbstract
                && typeof(Full.NET.Modularity.Modules.IFullNetModule).IsAssignableFrom(type))
            .Select(type => (Full.NET.Modularity.Modules.IFullNetModule)Activator.CreateInstance(type)!)
            .ToArray();
        var root = FindRepositoryRoot();
        var moduleByName = modules.ToDictionary(
            module => module.Name,
            StringComparer.Ordinal);
        var violations = modules
            .SelectMany(module =>
            {
                var projectPath = ResolveBusinessModuleProjectPath(root, module.Name);
                return XDocument.Load(projectPath)
                    .Descendants("ProjectReference")
                    .Select(element => element.Attribute("Include")?.Value ?? string.Empty)
                    .Select(GetProjectNameFromReference)
                    .Where(project => project.StartsWith(
                        "Full.NET.Modules.",
                        StringComparison.Ordinal)
                        && project.EndsWith(
                            ".Contracts",
                            StringComparison.Ordinal))
                    .Select(project => project[
                        "Full.NET.Modules.".Length
                        ..^".Contracts".Length])
                    .Where(dependency =>
                        !string.Equals(
                            dependency,
                            module.Name,
                            StringComparison.Ordinal)
                        && !module.Dependencies.Contains(
                            dependency,
                            StringComparer.Ordinal)
                        && !module.OptionalContractDependencies.Contains(
                            dependency,
                            StringComparer.Ordinal)
                        && !HasReverseModuleDependency(
                            module.Name,
                            dependency,
                            moduleByName))
                    .Select(dependency =>
                        $"{module.Name} references {dependency}.Contracts without declaring required or optional {dependency}");
            })
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(0, violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void Reverse_module_dependency_does_not_implicitly_authorize_a_contract_cycle()
    {
        Full.NET.Modularity.Modules.IFullNetModule[] modules =
        [
            new TenancyModule(),
            new Full.NET.Modules.Organization.OrganizationModule(),
        ];
        var moduleByName = modules.ToDictionary(module => module.Name, StringComparer.Ordinal);

        Assert.IsFalse(HasReverseModuleDependency("Tenancy", "Organization", moduleByName));
        Assert.HasCount(0, AllowedReverseContractDependencies);
    }

    [TestMethod]
    public void Module_dependency_scanner_recognizes_negative_fixtures_and_allowed_boundaries()
    {
        var fixtureRoot = Path.Combine(
            Path.GetTempPath(),
            $"fullnet-module-boundary-{Guid.NewGuid():N}");
        var projectDirectory = Path.Combine(fixtureRoot, "Full.NET.Modules.Alpha");
        var attributeDirectory = Path.Combine(projectDirectory, "Generated", "Attributes");
        Directory.CreateDirectory(attributeDirectory);
        var projectPath = Path.Combine(
            projectDirectory,
            "Full.NET.Modules.Alpha.csproj");
        var attributePath = Path.Combine(attributeDirectory, "Friends.cs");

        try
        {
            File.WriteAllText(
                projectPath,
                """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup>
                    <ProjectReference Include="..\Full.NET.Modules.Alpha.Http\Full.NET.Modules.Alpha.Http.csproj" />
                    <ProjectReference Include="../Full.NET.Modules.Alpha.Worker/Full.NET.Modules.Alpha.Worker.csproj" />
                    <ProjectReference Include="..\Full.NET.Modules.Beta.Contracts\Full.NET.Modules.Beta.Contracts.csproj" />
                    <ProjectReference Include="../Full.NET.Modules.Gamma.Contracts/Full.NET.Modules.Gamma.Contracts.csproj" />
                    <ProjectReference Include="..\Full.NET.Modules.Beta\Full.NET.Modules.Beta.csproj" />
                    <ProjectReference Include="../Full.NET.Modules.Gamma/Full.NET.Modules.Gamma.csproj" />
                  </ItemGroup>
                </Project>
                """);
            File.WriteAllText(
                attributePath,
                """
                [assembly: InternalsVisibleTo ( "Full.NET.Modules.Beta" )]
                [assembly: System.Runtime.CompilerServices.InternalsVisibleToAttribute("Full.NET.Modules.Gamma")]
                [assembly: global::System.Runtime.CompilerServices.InternalsVisibleTo ("Full.NET.Modules.Delta")]
                [assembly: InternalsVisibleTo("Full.NET.Modules.Alpha.Http")]
                """);

            CollectionAssert.AreEqual(
                new[]
                {
                    "Full.NET.Modules.Beta",
                    "Full.NET.Modules.Gamma",
                },
                new[]
                {
                    GetProjectNameFromReference(
                        @"..\Full.NET.Modules.Beta\Full.NET.Modules.Beta.csproj"),
                    GetProjectNameFromReference(
                        "../Full.NET.Modules.Gamma/Full.NET.Modules.Gamma.csproj"),
                });

            var offenders = FindCrossModuleImplementationReferences(projectPath)
                .Concat(FindCrossModuleFriendAssemblies(attributePath))
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToArray();

            CollectionAssert.AreEqual(
                new[]
                {
                    "Full.NET.Modules.Alpha -> Full.NET.Modules.Beta",
                    "Full.NET.Modules.Alpha -> Full.NET.Modules.Beta (InternalsVisibleTo)",
                    "Full.NET.Modules.Alpha -> Full.NET.Modules.Delta (InternalsVisibleTo)",
                    "Full.NET.Modules.Alpha -> Full.NET.Modules.Gamma",
                    "Full.NET.Modules.Alpha -> Full.NET.Modules.Gamma (InternalsVisibleTo)",
                },
                offenders);
        }
        finally
        {
            Directory.Delete(fixtureRoot, recursive: true);
        }
    }

    [TestMethod]
    public void Standalone_contract_projects_do_not_depend_on_aspnetcore()
    {
        // 仅独立 Contracts 项目必须保持 web-free；当模块没有真实消费者支撑单独 .Http 时，主项目可以直接承载 Web 面。
        var coreAssemblies = new[]
        {
            typeof(Full.NET.Modules.Identity.Contracts.VerifiedTenantContext).Assembly,
            typeof(Full.NET.Modules.Organization.Contracts.OrganizationErrorCodes).Assembly,
            typeof(Full.NET.Modules.Settings.Contracts.SettingsErrorCodes).Assembly,
        };

        var offenders = coreAssemblies
            .SelectMany(assembly => assembly
                .GetReferencedAssemblies()
                .Where(reference => reference.Name is not null
                    && reference.Name.StartsWith(
                        "Microsoft.AspNetCore",
                        StringComparison.Ordinal))
                .Select(reference => $"{assembly.GetName().Name} -> {reference.Name}"))
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(0, offenders, string.Join(Environment.NewLine, offenders));
    }

    [TestMethod]
    public void Tenancy_ExportsOnlyContractsAndModuleEntryPoint_FromSingleModuleAssembly()
    {
        var exportedTypes = typeof(TenancyModule).Assembly
            .GetExportedTypes()
            .Select(type => type.FullName)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        CollectionAssert.AreEqual(
            new[]
            {
                typeof(Full.NET.Modules.Tenancy.Contracts.AssignHostTenantPackageRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.CancelTenantSubscriptionRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.ChangeTenantContextRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.CloseTenantRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.ConfirmTenantQuotaRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.CreateHostTenantPackageRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.CreatePaidTenantSubscriptionRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.CreatePaidTenantSubscriptionResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.CreateTenantEntitlementBindingRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.CreateTenantEntitlementCatalogRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.CreateTenantSubscriptionRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.HostTenantAdministratorsPageResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.HostTenantDirectoryPermissions).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.HostTenantMemberResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.HostTenantMembersPageResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.ITenantProvisioningService).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.ITenantQuotaReservationService).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.ListTenantQuotaMetricsResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.ProvisionTenantRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.ReactivateTenantRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.ReconcileTenantQuotaMetricIdsRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.ReconcileTenantQuotaMetricIdsResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.ReconcileTenantQuotaUsageBaselineRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.ReconcileTenantQuotaUsageBaselineResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.ReleaseTenantQuotaRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.ReserveTenantQuotaRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.ReserveTenantQuotaResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.SuspendTenantRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenancyErrorCodes).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenancySettingsConstants).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenancyTenantEntitlementPermissions).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenancyTenantLifecyclePermissions).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenancyTenantManagementPermissions).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenancyTenantPackagePermissions).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenancyTenantQuotaPermissions).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantBrandingPermissions).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantBrandingResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantContextSummary).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantEntitlementBackfillRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantEntitlementBackfillResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantEntitlementBindingResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantEntitlementCatalogResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantEntitlementEnforcementPhases).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantEntitlementEnforcementResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantEntitlementTypes).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantLifecycleStatuses).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantPackageOfferResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantPackageSummary).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantProvisioningStatuses).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantProvisioningSteps).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantQuotaDefaults).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantQuotaMetricCodes).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantQuotaMetricResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantQuotaReservationStatuses).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantQuotaUsageDiagnosticResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantQuotaUsageItemResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantQuotaUsageSummaryResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantRuntimeBrandingResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantSubscriptionInvoiceResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantSubscriptionRenewalPreviewResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantSubscriptionResponse).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantSubscriptionStatuses).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.TenantSummary).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.UpdateHostTenantPackageRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.UpdateHostTenantRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.UpdateTenantBrandingRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.UpdateTenantEntitlementEnforcementRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.UpsertTenantPackageOfferRequest).FullName,
                typeof(Full.NET.Modules.Tenancy.Contracts.UpsertTenantQuotaMetricRequest).FullName,
                typeof(TenancyModule).FullName,
            },
            exportedTypes);
    }

    [TestMethod]
    public void Composition_uses_tenancy_core_project_instead_of_http_split_project()
    {
        var root = FindRepositoryRoot();
        var compositionProjectPath = Path.Combine(
            root,
            "src",
            "Composition",
            "Full.NET.Composition",
            "Full.NET.Composition.csproj");
        var projectReferences = XDocument.Load(compositionProjectPath)
            .Descendants()
            .Where(element => element.Name.LocalName == "ProjectReference")
            .Select(element => element.Attribute("Include")?.Value ?? string.Empty)
            .ToArray();

        CollectionAssert.Contains(
            projectReferences,
            @"..\..\Modules\Full.NET.Modules.Tenancy\Full.NET.Modules.Tenancy.csproj");
        CollectionAssert.DoesNotContain(
            projectReferences,
            @"..\..\Modules\Full.NET.Modules.Tenancy.Http\Full.NET.Modules.Tenancy.Http.csproj");
    }

    [TestMethod]
    public void Identity_DoesNotDependOnTenancyOrHosts()
    {
        var result = Types.InAssembly(typeof(IdentityModule).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Full.NET.Modules.Tenancy",
                "Full.NET.Host.Api",
                "Full.NET.Host.Migrator",
                "Full.NET.Host.Worker")
            .GetResult();

        Assert.IsTrue(
            result.IsSuccessful,
            $"Identity dependency violations: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [TestMethod]
    public void BusinessModules_DoNotDependOnSignalRHubContext()
    {
        var result = Types.InAssemblies(BusinessModuleAssemblies)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Microsoft.AspNetCore.SignalR",
                "Microsoft.AspNetCore.SignalR.Core")
            .GetResult();

        Assert.IsTrue(
            result.IsSuccessful,
            $"Business modules must use IRealtimePublisher instead of SignalR: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [TestMethod]
    public void BusinessModules_DoNotDependOnConfluentKafka()
    {
        var result = Types.InAssemblies(BusinessModuleAssemblies)
            .ShouldNot()
            .HaveDependencyOn("Confluent.Kafka")
            .GetResult();

        Assert.IsTrue(
            result.IsSuccessful,
            $"Business modules must not reference Confluent.Kafka: "
            + $"{string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    /// <summary>验证 Kafka Provider 只由批准项目引用，并通过 Host API 集中注册边界接线。</summary>
    [TestMethod]
    public void Kafka_provider_has_only_approved_dependencies_and_consumers()
    {
        var root = FindRepositoryRoot();
        var providerProjectPath = Path.Combine(
            root,
            "src",
            "BuildingBlocks",
            "Full.NET.Messaging.Kafka",
            "Full.NET.Messaging.Kafka.csproj");
        Assert.IsTrue(File.Exists(providerProjectPath), "Kafka Provider 项目必须存在。");

        var providerProject = XDocument.Load(providerProjectPath);
        var dependencies = providerProject
            .Descendants()
            .Where(element => element.Name.LocalName is "ProjectReference" or "PackageReference")
            .Select(element => element.Attribute("Include")?.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
        CollectionAssert.AreEqual(
            new[]
            {
                "..\\Full.NET.Messaging.Abstractions\\Full.NET.Messaging.Abstractions.csproj",
                "..\\Full.NET.Modularity\\Full.NET.Modularity.csproj",
                "Confluent.Kafka",
                "Microsoft.Extensions.Diagnostics.HealthChecks",
                "Microsoft.Extensions.Options.ConfigurationExtensions",
                "OpenTelemetry.Api",
            },
            dependencies);

        var moduleProjectOffenders = Directory
            .EnumerateFiles(
                Path.Combine(root, "src", "Modules"),
                "*.csproj",
                SearchOption.AllDirectories)
            .Where(path => XDocument.Load(path)
                .Descendants()
                .Where(element => element.Name.LocalName is "ProjectReference" or "PackageReference")
                .Select(element => element.Attribute("Include")?.Value)
                .Any(value => value?.Contains("Full.NET.Messaging.Kafka", StringComparison.Ordinal) == true
                    || string.Equals(value, "Confluent.Kafka", StringComparison.Ordinal)))
            .Select(path => Path.GetRelativePath(root, path))
            .ToArray();
        Assert.HasCount(0, moduleProjectOffenders, string.Join(Environment.NewLine, moduleProjectOffenders));

        var approvedConsumers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // API 只注册受权限与审计保护的一次性范围重放，不得启动常驻 Kafka Consumer。
            Path.Combine("src", "Hosts", "Full.NET.Host.Api", "Full.NET.Host.Api.csproj"),
            Path.Combine("src", "Hosts", "Full.NET.Host.Worker", "Full.NET.Host.Worker.csproj"),
            // 独立应用 API 模板沿用相同受控 Kafka 重放注册，生成物由模板验收验证。
            Path.Combine("templates", "fullnet-app", "src", "FullNetAppNameToken.Host.Api", "FullNetAppNameToken.Host.Api.csproj"),
            // 独立应用 Worker 复用官方后台管线，仅在 Worker Profile 启用 Kafka 消费。
            Path.Combine("templates", "fullnet-app", "src", "FullNetAppNameToken.Host.Worker", "FullNetAppNameToken.Host.Worker.csproj"),
            // Benchmarks 只承载显式执行的独立容量工具，不进入 API/Worker 生产依赖图。
            Path.Combine("benchmarks", "Full.NET.Benchmarks", "Full.NET.Benchmarks.csproj"),
            Path.Combine("tests", "Full.NET.UnitTests", "Full.NET.UnitTests.csproj"),
            Path.Combine("tests", "Full.NET.IntegrationTests", "Full.NET.IntegrationTests.csproj"),
            Path.Combine("tests", "Full.NET.ArchitectureTests", "Full.NET.ArchitectureTests.csproj"),
            // 样例独立 Worker 测试宿主链接官方 Worker 管线，Kafka 引用与 Host.Worker 同边界。
            Path.Combine("tests", "Tools", "Full.NET.EnterpriseRequest.WorkerFixture", "Full.NET.EnterpriseRequest.WorkerFixture.csproj"),
        };
        var consumers = EnumerateRepositoryFiles(root, "*.csproj")
            .Where(path => XDocument.Load(path)
                .Descendants()
                .Where(element => element.Name.LocalName == "ProjectReference")
                .Select(element => element.Attribute("Include")?.Value)
                .Any(value => value?.Contains("Full.NET.Messaging.Kafka", StringComparison.Ordinal) == true))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();
        var unapprovedConsumers = consumers
            .Where(path => !approvedConsumers.Contains(path))
            .ToArray();
        Assert.HasCount(0, unapprovedConsumers, string.Join(Environment.NewLine, unapprovedConsumers));
        CollectionAssert.Contains(
            consumers,
            Path.Combine("tests", "Full.NET.UnitTests", "Full.NET.UnitTests.csproj"));
        var apiProgram = File.ReadAllText(
            Path.Combine(root, "src", "Hosts", "Full.NET.Host.Api", "Program.cs"));
        StringAssert.Contains(apiProgram, "AddKafkaReplayOperations");
        var apiRegistration = File.ReadAllText(Path.Combine(
            root,
            "src",
            "Hosts",
            "Full.NET.Host.Api",
            "HostApiServiceRegistration.cs"));
        StringAssert.Contains(apiRegistration, "AddFullNetKafkaReplayOperations");
        Assert.IsFalse(apiProgram.Contains(
            "AddFullNetKafkaMessaging(",
            StringComparison.Ordinal));
    }

    [TestMethod]
    public void BusinessModules_DoNotDependOnDapperOrAdoNetProviders()
    {
        var result = Types.InAssemblies(BusinessModuleAssemblies)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Dapper",
                "System.Data",
                "Microsoft.Data.SqlClient",
                "Npgsql",
                "Oracle.ManagedDataAccess",
                "Full.NET.Data.Providers",
                "MySqlConnector")
            .GetResult();

        Assert.IsTrue(
            result.IsSuccessful,
            $"Business module data dependency violations: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [TestMethod]
    public void PostgreSql_and_Oracle_drivers_stay_in_infrastructure_and_diagnostics()
    {
        var root = FindRepositoryRoot();
        var forbidden = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.csproj", SearchOption.AllDirectories))
        {
            var project = Path.GetFileNameWithoutExtension(file);
            foreach (var reference in XDocument.Load(file).Descendants())
            {
                var target = reference.Attribute("Include")?.Value;
                // 诊断工具具有独立的元数据连接，不参与业务 Dapper 执行。
                if (reference.Name.LocalName == "PackageReference" && target is "Npgsql" or "Oracle.ManagedDataAccess.Core"
                    && project is not ("Full.NET.Data.Providers" or "Full.NET.DatabaseDiagnostics.Cli"))
                    forbidden.Add($"{project} -> {target}");
                if (reference.Name.LocalName == "ProjectReference" && target?.EndsWith("Full.NET.Data.Providers.csproj", StringComparison.OrdinalIgnoreCase) == true
                    && project is not ("Full.NET.Data.Dapper" or "Full.NET.Migrations.DbUp" or "Full.NET.Seeding.Dapper"))
                    forbidden.Add($"{project} -> {target}");
            }
        }
        Assert.IsEmpty(forbidden, string.Join(Environment.NewLine, forbidden));
    }

    [TestMethod]
    public void MySql_provider_has_only_approved_dependencies_and_consumers()
    {
        var root = FindRepositoryRoot();
        var providerProjectPath = Path.Combine(
            root,
            "src",
            "BuildingBlocks",
            "Full.NET.Data.MySql",
            "Full.NET.Data.MySql.csproj");
        Assert.IsTrue(File.Exists(providerProjectPath), "MySQL Provider 项目必须存在。");

        var providerProject = XDocument.Load(providerProjectPath);
        var dependencies = providerProject
            .Descendants()
            .Where(element => element.Name.LocalName is "ProjectReference" or "PackageReference")
            .Select(element => element.Attribute("Include")?.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
        CollectionAssert.AreEqual(
            new[]
            {
                "..\\Full.NET.Data.Abstractions\\Full.NET.Data.Abstractions.csproj",
                "MySqlConnector",
            },
            dependencies);

        var moduleProjectOffenders = Directory
            .EnumerateFiles(
                Path.Combine(root, "src", "Modules"),
                "*.csproj",
                SearchOption.AllDirectories)
            .Where(path => XDocument.Load(path)
                .Descendants()
                .Where(element => element.Name.LocalName is "ProjectReference" or "PackageReference")
                .Select(element => element.Attribute("Include")?.Value)
                .Any(value => value?.Contains("Full.NET.Data.MySql", StringComparison.Ordinal) == true
                    || string.Equals(value, "MySqlConnector", StringComparison.Ordinal)))
            .Select(path => Path.GetRelativePath(root, path))
            .ToArray();
        Assert.HasCount(0, moduleProjectOffenders, string.Join(Environment.NewLine, moduleProjectOffenders));

        var approvedConsumers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.Combine("benchmarks", "Full.NET.Benchmarks", "Full.NET.Benchmarks.csproj"),
            Path.Combine("src", "BuildingBlocks", "Full.NET.Data.Dapper", "Full.NET.Data.Dapper.csproj"),
            Path.Combine("src", "BuildingBlocks", "Full.NET.Migrations.DbUp", "Full.NET.Migrations.DbUp.csproj"),
            Path.Combine("src", "BuildingBlocks", "Full.NET.Seeding.Dapper", "Full.NET.Seeding.Dapper.csproj"),
            Path.Combine("src", "Hosts", "Full.NET.Host.Migrator", "Full.NET.Host.Migrator.csproj"),
            // CLI 仅在离线诊断中复用策略；下方锁定该入口不得创建或打开 MySQL 连接。
            Path.Combine("src", "Tools", "Full.NET.CodeGeneration.Cli", "Full.NET.CodeGeneration.Cli.csproj"),
            Path.Combine("tests", "Full.NET.UnitTests", "Full.NET.UnitTests.csproj"),
            Path.Combine("tests", "Full.NET.IntegrationTests", "Full.NET.IntegrationTests.csproj"),
            Path.Combine("tests", "Full.NET.ArchitectureTests", "Full.NET.ArchitectureTests.csproj"),
        };
        var consumers = EnumerateRepositoryFiles(root, "*.csproj")
            .Where(path => XDocument.Load(path)
                .Descendants()
                .Where(element => element.Name.LocalName == "ProjectReference")
                .Select(element => element.Attribute("Include")?.Value)
                .Any(value => value?.Contains("Full.NET.Data.MySql", StringComparison.Ordinal) == true))
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();
        var unapprovedConsumers = consumers
            .Where(path => !approvedConsumers.Contains(path))
            .ToArray();
        Assert.HasCount(0, unapprovedConsumers, string.Join(Environment.NewLine, unapprovedConsumers));
        CollectionAssert.Contains(
            consumers,
            Path.Combine("src", "BuildingBlocks", "Full.NET.Data.Dapper", "Full.NET.Data.Dapper.csproj"));
        CollectionAssert.Contains(
            consumers,
            Path.Combine("src", "BuildingBlocks", "Full.NET.Migrations.DbUp", "Full.NET.Migrations.DbUp.csproj"));
        CollectionAssert.Contains(
            consumers,
            Path.Combine("src", "BuildingBlocks", "Full.NET.Seeding.Dapper", "Full.NET.Seeding.Dapper.csproj"));

        AssertPolicyConsumer(
            root,
            Path.Combine("src", "BuildingBlocks", "Full.NET.Data.Dapper", "DbConnectionFactory.cs"),
            "allowUserVariables: false");
        AssertPolicyConsumer(
            root,
            Path.Combine("src", "BuildingBlocks", "Full.NET.Seeding.Dapper", "SeedDbConnectionFactory.cs"),
            "allowUserVariables: false");
        AssertPolicyConsumer(
            root,
            Path.Combine("src", "BuildingBlocks", "Full.NET.Migrations.DbUp", "DbUpMigrationRunner.cs"),
            "allowUserVariables: true");
        var diagnosisPath = Path.Combine("src", "Tools", "Full.NET.CodeGeneration.Cli", "DiagnoseCommand.ConnectionSyntax.cs");
        AssertPolicyConsumer(root, diagnosisPath, "allowUserVariables: false");
        var diagnosis = File.ReadAllText(Path.Combine(root, diagnosisPath));
        Assert.IsFalse(
            System.Text.RegularExpressions.Regex.IsMatch(
                diagnosis, @"new\s+MySqlConnection\s*\(|\.Open(?:Async)?\s*\("),
            "诊断策略消费方不能创建或打开 MySQL 连接。");
    }

    [TestMethod]
    public void Guid_storage_unsafe_conversions_exist_only_in_negative_fixtures()
    {
        var root = FindRepositoryRoot();
        var allowedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.Combine("tests", "Full.NET.UnitTests", "Data", "MySqlConnectionStringPolicyTests.cs"),
            // 该夹具以真实未打开工厂对照诊断拒绝冲突 GuidFormat；不豁免生产源码。
            Path.Combine("tests", "Full.NET.UnitTests", "CodeGeneration", "DiagnoseConnectionSyntaxTests.cs"),
            Path.Combine("tests", "Full.NET.IntegrationTests", "Data", "GuidBinaryRoundTripTests.cs"),
        };
        var sourceFiles = EnumerateRepositoryFiles(root, "*.*")
            .Where(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
            .Select(path => new GuidStorageSourceFile(
                Path.GetRelativePath(root, path),
                File.ReadAllText(path)))
            .ToArray();
        var sourceOffenders = GuidStorageArchitectureScanner
            .FindUnsafeSqlConversions(sourceFiles, allowedFiles);
        var compiledOffenders = GuidStorageArchitectureScanner
            .FindGuidToByteArrayCalls(ProductionAssemblies.All);
        var offenders = sourceOffenders
            .Concat(compiledOffenders)
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(0, offenders, string.Join(Environment.NewLine, offenders));
    }

    [TestMethod]
    public void Guid_storage_scanners_recognize_compiled_and_multiline_negative_fixtures()
    {
        var compiledOffenders = GuidStorageArchitectureScanner.FindGuidToByteArrayCalls(
            [typeof(GuidToByteArrayNegativeFixture).Assembly]);
        CollectionAssert.Contains(
            compiledOffenders,
            typeof(GuidToByteArrayNegativeFixture).FullName
                + ".Convert");

        var multilineSql = "SELECT "
            + "UUID_TO_BIN"
            + "(\n    @Id,\n    1\n)";
        var sourceOffenders = GuidStorageArchitectureScanner.FindUnsafeSqlConversions(
            [
                new GuidStorageSourceFile("negative-fixture.sql", multilineSql),
                new GuidStorageSourceFile(
                    "nested-negative-fixture.sql",
                    "SELECT " + "UUID_TO_BIN" + "(TRIM(Id), 1)"),
                new GuidStorageSourceFile(
                    "safe-fixture.sql",
                    "SELECT UUID_TO_BIN(Id, 0); INSERT INTO sample(Value) VALUES (1)"),
            ],
            []);

        CollectionAssert.Contains(sourceOffenders, "negative-fixture.sql");
        CollectionAssert.Contains(sourceOffenders, "nested-negative-fixture.sql");
        CollectionAssert.DoesNotContain(sourceOffenders, "safe-fixture.sql");
    }

    [TestMethod]
    public void Guid_round_trip_fixture_uses_uuid_storage_contract_as_single_source()
    {
        var root = FindRepositoryRoot();
        var contractPath = Path.Combine(
            root,
            "contracts",
            "database",
            "uuid-storage-v1.json");
        using var contract = JsonDocument.Parse(File.ReadAllText(contractPath));
        var vector = contract.RootElement
            .GetProperty("vectors")
            .EnumerateArray()
            .Single(item => string.Equals(
                item.GetProperty("name").GetString(),
                "readable-boundaries",
                StringComparison.Ordinal));
        var guid = vector.GetProperty("uuid").GetString()
            ?? throw new InvalidDataException("UUID 契约向量缺少 uuid。");
        var hex = vector.GetProperty("hex").GetString()
            ?? throw new InvalidDataException("UUID 契约向量缺少 hex。");
        var testSource = File.ReadAllText(Path.Combine(
            root,
            "tests",
            "Full.NET.IntegrationTests",
            "Data",
            "GuidBinaryRoundTripTests.cs"));

        Assert.Contains("uuid-storage-v1.json", testSource, StringComparison.Ordinal);
        Assert.DoesNotContain(guid, testSource, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(hex, testSource, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public void Business_modules_do_not_depend_on_seeding_dapper()
    {
        var result = Types.InAssemblies(BusinessModuleAssemblies)
            .ShouldNot()
            .HaveDependencyOn("Full.NET.Seeding.Dapper")
            .GetResult();

        Assert.IsTrue(
            result.IsSuccessful,
            $"业务模块 Seed 基础设施依赖违规: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [TestMethod]
    public void Only_migrator_host_depends_on_seeding_dapper()
    {
        var runtimeHostResult = Types.InAssemblies(
                [ProductionAssemblies.HostApi, ProductionAssemblies.HostWorker])
            .ShouldNot()
            .HaveDependencyOn("Full.NET.Seeding.Dapper")
            .GetResult();
        var migratorReferencesSeeding = ProductionAssemblies.MigratorHosting
            .GetReferencedAssemblies()
            .Any(reference => string.Equals(
                reference.Name,
                "Full.NET.Seeding.Dapper",
                StringComparison.Ordinal));

        Assert.IsTrue(
            runtimeHostResult.IsSuccessful,
            $"运行时 Host Seed 基础设施依赖违规: {string.Join(", ", runtimeHostResult.FailingTypeNames ?? [])}");
        Assert.IsTrue(migratorReferencesSeeding, "Migrator专用启动库必须显式引用Seed Dapper基础设施。");
        Assert.IsTrue(ProductionAssemblies.HostMigrator.GetReferencedAssemblies().Any(reference =>
            reference.Name == "Full.NET.Hosting.Migrator"), "框架Migrator必须消费共享生命周期。");
    }

    [TestMethod]
    public void Migration_execution_is_owned_by_migrator_and_excluded_from_api_host()
    {
        var root = FindRepositoryRoot();
        const string migratorProject =
            "src/BuildingBlocks/Full.NET.Hosting.Migrator/Full.NET.Hosting.Migrator.csproj";
        const string benchmarkProject =
            "benchmarks/Full.NET.Benchmarks/Full.NET.Benchmarks.csproj";
        var migrationConsumers = FindDirectMigrationConsumers(root);
        var unapprovedProductionConsumers = migrationConsumers
            .Where(path => !path.StartsWith("tests/", StringComparison.OrdinalIgnoreCase))
            .Where(path => !string.Equals(
                path,
                migratorProject,
                StringComparison.OrdinalIgnoreCase))
            // 基准工具在隔离容器中复用正式迁移，不能因此把迁移能力带入任何运行时 Host。
            .Where(path => !string.Equals(
                path,
                benchmarkProject,
                StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.HasCount(
            0,
            unapprovedProductionConsumers,
            string.Join(Environment.NewLine, unapprovedProductionConsumers));
        CollectionAssert.Contains(migrationConsumers, migratorProject);

        foreach (var runtimeProject in new[] { "src/Hosts/Full.NET.Host.Api/Full.NET.Host.Api.csproj",
            "src/Hosts/Full.NET.Host.Worker/Full.NET.Host.Worker.csproj" })
        {
            var migrationDependencies = GetProjectDependencyClosure(root, runtimeProject)
                .Where(path => new[] { "Full.NET.Migrations.DbUp", "Full.NET.Hosting.Migrator" }
                    .Contains(GetProjectNameFromReference(path), StringComparer.OrdinalIgnoreCase)).ToArray();
            Assert.HasCount(0, migrationDependencies, runtimeProject + ": "
                + string.Join(Environment.NewLine, migrationDependencies));
        }

        var apiSourceOffenders = Directory
            .EnumerateFiles(
                Path.Combine(root, "src", "Hosts", "Full.NET.Host.Api"),
                "*.cs",
                SearchOption.AllDirectories)
            .Where(path => !IsBuildOutputPath(path))
            .Where(path =>
            {
                var source = File.ReadAllText(path);
                return source.Contains("AddFullNetMigrations", StringComparison.Ordinal)
                    || source.Contains("IDatabaseMigrationRunner", StringComparison.Ordinal);
            })
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(0, apiSourceOffenders, string.Join(Environment.NewLine, apiSourceOffenders));
    }

    [TestMethod]
    public void Migration_project_reference_scanner_handles_both_separator_styles()
    {
        var fixtureRoot = Path.Combine(
            Path.GetTempPath(),
            $"fullnet-migration-separators-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(fixtureRoot, "Migration"));
        Directory.CreateDirectory(Path.Combine(fixtureRoot, "Consumers"));

        try
        {
            WriteProject(
                Path.Combine(fixtureRoot, "Migration", "Full.NET.Migrations.DbUp.csproj"));
            WriteProject(
                Path.Combine(fixtureRoot, "Consumers", "Backslash.Consumer.csproj"),
                @"..\Migration\Full.NET.Migrations.DbUp.csproj");
            WriteProject(
                Path.Combine(fixtureRoot, "Consumers", "ForwardSlash.Consumer.csproj"),
                "../Migration/Full.NET.Migrations.DbUp.csproj");

            CollectionAssert.AreEqual(
                new[]
                {
                    "Consumers/Backslash.Consumer.csproj",
                    "Consumers/ForwardSlash.Consumer.csproj",
                },
                FindDirectMigrationConsumers(fixtureRoot));
        }
        finally
        {
            Directory.Delete(fixtureRoot, recursive: true);
        }
    }

    [TestMethod]
    public void Api_project_dependency_closure_detects_transitive_migration_reference()
    {
        var fixtureRoot = Path.Combine(
            Path.GetTempPath(),
            $"fullnet-migration-closure-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(fixtureRoot, "Api"));
        Directory.CreateDirectory(Path.Combine(fixtureRoot, "Bridge"));
        Directory.CreateDirectory(Path.Combine(fixtureRoot, "Migration"));

        try
        {
            WriteProject(
                Path.Combine(fixtureRoot, "Api", "Full.NET.Host.Api.csproj"),
                "../Bridge/Full.NET.Migration.Bridge.csproj");
            WriteProject(
                Path.Combine(fixtureRoot, "Bridge", "Full.NET.Migration.Bridge.csproj"),
                @"..\Migration\Full.NET.Migrations.DbUp.csproj");
            WriteProject(
                Path.Combine(fixtureRoot, "Migration", "Full.NET.Migrations.DbUp.csproj"));

            CollectionAssert.Contains(
                GetProjectDependencyClosure(
                    fixtureRoot,
                    "Api/Full.NET.Host.Api.csproj"),
                "Migration/Full.NET.Migrations.DbUp.csproj");
        }
        finally
        {
            Directory.Delete(fixtureRoot, recursive: true);
        }
    }

    [TestMethod]
    public void Repository_file_scans_exclude_nested_worktrees_and_build_outputs()
    {
        var fixtureRoot = Path.Combine(
            Path.GetTempPath(),
            $"fullnet-repository-scan-{Guid.NewGuid():N}");
        var expectedProject = Path.Combine(
            fixtureRoot,
            "src",
            "Approved",
            "Approved.csproj");
        var excludedProjects = new[]
        {
            Path.Combine(
                fixtureRoot,
                ".worktrees",
                "feature",
                "src",
                "Duplicate.csproj"),
            Path.Combine(fixtureRoot, ".git", "internal", "Ignored.csproj"),
            Path.Combine(fixtureRoot, "src", "Approved", "bin", "Generated.csproj"),
            Path.Combine(fixtureRoot, "src", "Approved", "obj", "Generated.csproj"),
            Path.Combine(fixtureRoot, "artifacts", "templates", "Generated.csproj"),
            Path.Combine(fixtureRoot, ".tmp", "Generated.csproj"),
        };

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(expectedProject)!);
            File.WriteAllText(expectedProject, "<Project />");
            foreach (var excludedProject in excludedProjects)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(excludedProject)!);
                File.WriteAllText(excludedProject, "<Project />");
            }

            var projects = EnumerateRepositoryFiles(fixtureRoot, "*.csproj")
                .Select(path => Path.GetRelativePath(fixtureRoot, path).Replace('\\', '/'))
                .ToArray();

            CollectionAssert.AreEqual(
                new[] { "src/Approved/Approved.csproj" },
                projects);
        }
        finally
        {
            Directory.Delete(fixtureRoot, recursive: true);
        }
    }

    [TestMethod]
    public void RejectedDapperExtensions_AreNotReferencedByProjectsOrCentralVersions()
    {
        var rejectedPackages = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Dapper.Contrib",
            "Dapper.FastCrud",
            "Dapper.FluentMap",
            "Dapper.ProviderTools",
            "Dapper.Rainbow",
            "Dapper.SimpleCRUD",
            "Dapper.StrongName",
            "Dapper.Transaction",
            "Dommel",
            "MicroOrm.Dapper.Repositories",
            "Z.Dapper.Plus",
        };
        var root = FindRepositoryRoot();
        var offenders = EnumerateRepositoryFiles(root, "*.csproj")
            .Append(Path.Combine(root, "Directory.Packages.props"))
            .Where(File.Exists)
            .SelectMany(path => XDocument.Load(path)
                .Descendants()
                .Where(element => element.Name.LocalName is "PackageReference" or "PackageVersion")
                .Select(element => element.Attribute("Include")?.Value)
                .Where(package => package is not null && rejectedPackages.Contains(package))
                .Select(package => $"{Path.GetRelativePath(root, path)}: {package}"))
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(0, offenders, string.Join(Environment.NewLine, offenders));
    }

    [TestMethod]
    public void Tenancy_declares_identity_as_an_explicit_module_dependency()
    {
        var module = new TenancyModule();

        CollectionAssert.Contains(
            module.Dependencies.ToArray(),
            "Identity");
    }

    [TestMethod]
    public void Organization_declares_identity_and_tenancy_as_explicit_module_dependencies()
    {
        var module = new Full.NET.Modules.Organization.OrganizationModule();

        CollectionAssert.AreEquivalent(
            new[] { "Identity", "Tenancy" },
            module.Dependencies.ToArray());
        CollectionAssert.AreEquivalent(
            new[] { "ImportExport" },
            module.OptionalContractDependencies.ToArray());
    }

    [TestMethod]
    public void Identity_declares_files_as_optional_contract_dependency()
    {
        var module = new IdentityModule();

        CollectionAssert.AreEquivalent(
            Array.Empty<string>(),
            module.Dependencies.ToArray());
        CollectionAssert.AreEquivalent(
            new[] { "Files" },
            module.OptionalContractDependencies.ToArray());
    }

    [TestMethod]
    public void Tenancy_declares_files_and_printing_as_optional_contract_dependencies()
    {
        var module = new TenancyModule();

        CollectionAssert.AreEquivalent(
            new[] { "Identity" },
            module.Dependencies.ToArray());
        CollectionAssert.AreEquivalent(
            new[] { "Files", "Printing" },
            module.OptionalContractDependencies.ToArray());
    }

    [TestMethod]
    public void Settings_declares_identity_as_an_explicit_module_dependency()
    {
        var module = new SettingsModule();

        CollectionAssert.Contains(
            module.Dependencies.ToArray(),
            "Identity");
    }

    [TestMethod]
    public void SerialNumbers_declares_identity_as_an_explicit_module_dependency()
    {
        var module = new SerialNumbersModule();

        CollectionAssert.AreEquivalent(
            new[] { "Identity", "DataApproval" },
            module.Dependencies.ToArray());
    }

    [TestMethod]
    public void Workflow_declares_identity_as_an_explicit_module_dependency()
    {
        var module = new WorkflowModule();

        CollectionAssert.AreEquivalent(
            new[] { "Files", "Identity", "Notifications", "Organization", "Tenancy" },
            module.Dependencies.ToArray());
    }

    [TestMethod]
    public void Auditing_declares_identity_as_an_explicit_module_dependency()
    {
        var module = new AuditingModule();

        CollectionAssert.Contains(
            module.Dependencies.ToArray(),
            "Identity");
    }

    [TestMethod]
    public void Files_declares_identity_as_an_explicit_module_dependency()
    {
        var module = new FilesModule();

        CollectionAssert.Contains(
            module.Dependencies.ToArray(),
            "Identity");
    }

    [TestMethod]
    public void Document_declares_identity_and_files_as_explicit_module_dependencies()
    {
        var module = new DocumentModule();

        CollectionAssert.Contains(module.Dependencies.ToArray(), "Identity");
        CollectionAssert.Contains(module.Dependencies.ToArray(), "Files");
    }

    [TestMethod]
    public void ProductionTypes_DoNotExposeServiceLocatorMembers()
    {
        var allowedTypeNames = new HashSet<string>(StringComparer.Ordinal)
        {
            typeof(Full.NET.Modularity.Messaging.CommandDispatcher).FullName!,
            typeof(Full.NET.Modularity.Messaging.QueryDispatcher).FullName!,
            // IChatClient 契约要求 GetService；静态完成图只返回空，不解析容器或请求服务。
            "Full.NET.Modules.Ai.Runtime.AiStaticToolOnlyClient",
        };
        var forbiddenNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "GetService",
            "GetRequiredService",
            "RootServices",
        };
        var offenders = ProductionAssemblies.All
            .SelectMany(GetLoadableTypes)
            .Where(type => type.FullName is null || !allowedTypeNames.Contains(type.FullName))
            .SelectMany(type => type
                .GetMembers(BindingFlags.Public
                    | BindingFlags.NonPublic
                    | BindingFlags.Instance
                    | BindingFlags.Static
                    | BindingFlags.DeclaredOnly)
                .Where(member => member.MemberType is MemberTypes.Method or MemberTypes.Property)
                .Where(member => forbiddenNames.Contains(member.Name))
                .Select(member => $"{type.FullName}.{member.Name}"))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(0, offenders);
    }

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.OfType<Type>();
        }
    }

    private static IEnumerable<string> FindCrossModuleImplementationReferences(
        string projectPath)
    {
        var sourceProject = Path.GetFileNameWithoutExtension(projectPath);
        var sourceModule = GetLogicalModuleName(sourceProject);
        if (sourceModule is null)
        {
            yield break;
        }

        foreach (var reference in XDocument.Load(projectPath)
                     .Descendants()
                     .Where(element => element.Name.LocalName == "ProjectReference")
                     .Select(element => element.Attribute("Include")?.Value)
                     .Where(value => !string.IsNullOrWhiteSpace(value))
                     .Select(value => value!))
        {
            var targetProject = GetProjectNameFromReference(reference);
            var targetModule = GetLogicalModuleName(targetProject);
            if (targetModule is null
                || string.Equals(sourceModule, targetModule, StringComparison.Ordinal)
                || targetProject.EndsWith(".Contracts", StringComparison.Ordinal))
            {
                continue;
            }

            yield return $"{sourceProject} -> {targetProject}";
        }
    }

    private static bool HasReverseModuleDependency(
        string moduleName,
        string contractOwner,
        IReadOnlyDictionary<string, Full.NET.Modularity.Modules.IFullNetModule> moduleByName)
    {
        var reverseDependencyExists =
            moduleByName.TryGetValue(contractOwner, out var owner)
            && owner.Dependencies.Contains(moduleName, StringComparer.Ordinal);
        return reverseDependencyExists
            && AllowedReverseContractDependencies.Any(debt =>
                string.Equals(debt.ConsumerModule, moduleName, StringComparison.Ordinal)
                && string.Equals(debt.ContractOwnerModule, contractOwner, StringComparison.Ordinal));
    }

    private sealed record ReverseContractDependencyDebt(
        string ConsumerModule,
        string ContractOwnerModule,
        string Reason,
        string RemovalTask);

    private static string GetProjectNameFromReference(string reference)
    {
        var normalizedReference = reference.Trim().Replace('\\', '/');
        var fileName = normalizedReference[
            (normalizedReference.LastIndexOf('/') + 1)..];
        return Path.GetFileNameWithoutExtension(fileName);
    }

    private static string[] FindDirectMigrationConsumers(string root)
    {
        return EnumerateRepositoryFiles(root, "*.csproj")
            .Where(path => XDocument.Load(path)
                .Descendants()
                .Where(element => element.Name.LocalName == "ProjectReference")
                .Select(element => element.Attribute("Include")?.Value)
                .Any(reference => string.Equals(
                    reference is null ? null : GetProjectNameFromReference(reference),
                    "Full.NET.Migrations.DbUp",
                    StringComparison.OrdinalIgnoreCase)))
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();
    }

    private static string[] GetProjectDependencyClosure(
        string root,
        string entryProject)
    {
        var normalizedRoot = Path.GetFullPath(root);
        var entryPath = ResolveProjectReference(normalizedRoot, entryProject);
        var pending = new Stack<string>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        pending.Push(entryPath);

        while (pending.TryPop(out var projectPath))
        {
            if (!visited.Add(projectPath))
            {
                continue;
            }

            foreach (var reference in XDocument.Load(projectPath)
                         .Descendants()
                         .Where(element => element.Name.LocalName == "ProjectReference")
                         .Select(element => element.Attribute("Include")?.Value)
                         .Where(reference => !string.IsNullOrWhiteSpace(reference)))
            {
                pending.Push(ResolveProjectReference(
                    Path.GetDirectoryName(projectPath)!,
                    reference!));
            }
        }

        return visited
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();
    }

    private static string ResolveProjectReference(string baseDirectory, string reference)
    {
        var platformPath = reference
            .Trim()
            .Replace('\\', Path.DirectorySeparatorChar)
            .Replace('/', Path.DirectorySeparatorChar);
        return Path.GetFullPath(Path.Combine(baseDirectory, platformPath));
    }

    private static IEnumerable<string> EnumerateRepositoryFiles(
        string root,
        string searchPattern)
    {
        var pendingDirectories = new Stack<string>();
        pendingDirectories.Push(root);

        while (pendingDirectories.TryPop(out var directory))
        {
            foreach (var file in Directory
                         .EnumerateFiles(directory, searchPattern, SearchOption.TopDirectoryOnly)
                         .OrderBy(path => path, StringComparer.Ordinal))
            {
                yield return file;
            }

            foreach (var childDirectory in Directory
                         .EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly)
                         .Where(path => !IsExcludedRepositoryScanDirectory(path, root))
                         .OrderByDescending(path => path, StringComparer.Ordinal))
            {
                pendingDirectories.Push(childDirectory);
            }
        }
    }

    /// <summary>扫描自有仓库代码，跳过构建产物和包管理器维护的外部依赖树。</summary>
    /// <param name="path">待遍历目录。</param>
    /// <param name="root">自有仓库根目录；仅根级产物目录可排除。</param>
    private static bool IsExcludedRepositoryScanDirectory(string path, string root)
    {
        var name = Path.GetFileName(path);
        if (string.Equals(Path.GetDirectoryName(path), root, StringComparison.OrdinalIgnoreCase)
            && (name.Equals("artifacts", StringComparison.OrdinalIgnoreCase)
                || name.Equals(".tmp", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }
        return name.Equals(".git", StringComparison.OrdinalIgnoreCase)
            || name.Equals(".worktrees", StringComparison.OrdinalIgnoreCase)
            || name.Equals("node_modules", StringComparison.OrdinalIgnoreCase)
            || name.Equals("bin", StringComparison.OrdinalIgnoreCase)
            || name.Equals("obj", StringComparison.OrdinalIgnoreCase);
    }

    private static void WriteProject(string path, params string[] projectReferences)
    {
        var references = string.Join(
            Environment.NewLine,
            projectReferences.Select(reference =>
                $"    <ProjectReference Include=\"{reference}\" />"));
        File.WriteAllText(
            path,
            $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
            {references}
              </ItemGroup>
            </Project>
            """);
    }

    private static IEnumerable<string> FindCrossModuleFriendAssemblies(
        string sourcePath)
    {
        var sourceProject = FindContainingModuleProject(sourcePath);
        var sourceModule = GetLogicalModuleName(sourceProject);
        if (sourceProject is null || sourceModule is null)
        {
            yield break;
        }

        foreach (Match match in Regex.Matches(
                     File.ReadAllText(sourcePath),
                     "(?:global::)?(?:System\\.Runtime\\.CompilerServices\\.)?"
                     + "InternalsVisibleTo(?:Attribute)?\\s*\\(\\s*\\\""
                     + "(?<assembly>Full\\.NET\\.Modules\\.[^\\\",]+)",
                     RegexOptions.CultureInvariant))
        {
            var targetProject = match.Groups["assembly"].Value;
            var targetModule = GetLogicalModuleName(targetProject);
            if (targetModule is null
                || string.Equals(sourceModule, targetModule, StringComparison.Ordinal))
            {
                continue;
            }

            yield return $"{sourceProject} -> {targetProject} (InternalsVisibleTo)";
        }
    }

    private static string? FindContainingModuleProject(string sourcePath)
    {
        var directory = new FileInfo(sourcePath).Directory;
        while (directory is not null)
        {
            var projects = directory
                .EnumerateFiles("Full.NET.Modules.*.csproj", SearchOption.TopDirectoryOnly)
                .OrderBy(file => file.Name, StringComparer.Ordinal)
                .ToArray();
            if (projects.Length > 0)
            {
                return Path.GetFileNameWithoutExtension(projects[0].Name);
            }

            directory = directory.Parent;
        }

        return null;
    }

    private static bool IsBuildOutputPath(string path)
    {
        var buildOutputSegments = new[]
        {
            $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}",
            $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
        };
        return buildOutputSegments.Any(segment => path.Contains(
            segment,
            StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsApprovedCompatibilityPath(string path)
    {
        var normalized = path.Replace('\\', '/');
        return normalized.Contains("/src/Compatibility/", StringComparison.OrdinalIgnoreCase);
    }

    private static string? GetLogicalModuleName(string? projectName)
    {
        const string prefix = "Full.NET.Modules.";
        if (projectName is null
            || !projectName.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var suffix = projectName[prefix.Length..];
        var separatorIndex = suffix.IndexOf('.');
        return separatorIndex < 0 ? suffix : suffix[..separatorIndex];
    }

    private static void AssertPolicyConsumer(
        string root,
        string relativePath,
        string expectedUserVariableSetting)
    {
        var content = File.ReadAllText(Path.Combine(root, relativePath));
        Assert.Contains(
            "MySqlConnectionStringPolicy.Create",
            content,
            StringComparison.Ordinal);
        Assert.Contains(
            expectedUserVariableSetting,
            content,
            StringComparison.Ordinal);
    }

    private static string ResolveBusinessModuleProjectPath(string root, string moduleName)
    {
        var projectFileName = $"Full.NET.Modules.{moduleName}.csproj";
        var defaultPath = Path.Combine(
            root,
            "src",
            "Modules",
            $"Full.NET.Modules.{moduleName}",
            projectFileName);
        if (File.Exists(defaultPath))
        {
            return defaultPath;
        }

        var sampleMatches = Directory
            .EnumerateFiles(
                Path.Combine(root, "samples"),
                projectFileName,
                SearchOption.AllDirectories)
            .ToArray();
        return sampleMatches.Length switch
        {
            1 => sampleMatches[0],
            0 => throw new FileNotFoundException(
                $"Could not locate project for business module {moduleName}.",
                defaultPath),
            _ => throw new InvalidOperationException(
                $"Multiple projects found for business module {moduleName}: "
                    + string.Join(", ", sampleMatches)),
        };
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Full.NET.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(
            "Could not locate the Full.NET repository root.");
    }
}

internal static class ProductionAssemblies
{
    /// <summary>
    /// 获取全部官方业务模块实现程序集；架构门禁必须复用该集合，禁止各测试维护局部补丁清单。
    /// </summary>
    internal static readonly Assembly[] BusinessModules =
    [
        typeof(IdentityModule).Assembly,
        typeof(TenancyModule).Assembly,
        typeof(Full.NET.Modules.Organization.OrganizationModule).Assembly,
        typeof(SettingsModule).Assembly,
        typeof(AuditingModule).Assembly,
        typeof(FilesModule).Assembly,
        typeof(DocumentModule).Assembly,
        typeof(Full.NET.Modules.Notifications.NotificationsModule).Assembly,
        typeof(Full.NET.Modules.Calendar.CalendarModule).Assembly,
        typeof(Full.NET.Modules.Platform.PlatformModule).Assembly,
        typeof(Full.NET.Modules.Regions.RegionsModule).Assembly,
        typeof(Full.NET.Modules.Jobs.JobsModule).Assembly,
        typeof(Full.NET.Modules.Messaging.MessagingModule).Assembly,
        typeof(Full.NET.Modules.CodeGeneration.CodeGenerationModule).Assembly,
        typeof(SerialNumbersModule).Assembly,
        typeof(DataApprovalModule).Assembly,
        typeof(ObservabilityAdminModule).Assembly,
        typeof(WorkflowModule).Assembly,
        typeof(Full.NET.Modules.ImportExport.ImportExportModule).Assembly,
        typeof(Full.NET.Modules.Reporting.ReportingModule).Assembly,
        typeof(Full.NET.Modules.Printing.PrintingModule).Assembly,
        typeof(Full.NET.Modules.Ai.AiModule).Assembly,
        typeof(Full.NET.Modules.Payments.PaymentsModule).Assembly,
        typeof(Full.NET.Modules.GoView.GoViewModule).Assembly,
        typeof(Full.NET.Modules.K3Cloud.K3CloudModule).Assembly,
        typeof(Full.NET.Modules.Ocr.OcrModule).Assembly,
        typeof(Full.NET.Modules.Points.PointsModule).Assembly,
        typeof(Full.NET.Modules.Growth.GrowthModule).Assembly,
        typeof(Full.NET.Modules.Mall.MallModule).Assembly,
        typeof(Full.NET.Modules.Mqtt.MqttModule).Assembly,
        typeof(Full.NET.Modules.Cryptography.CryptographyModule).Assembly,
        typeof(Full.NET.Modules.Webhooks.WebhooksModule).Assembly,
    ];

    public static readonly Assembly DataDapper =
        typeof(Full.NET.Data.Dapper.ServiceCollectionExtensions).Assembly;

    public static readonly Assembly DataMySql =
        typeof(Full.NET.Data.MySql.MySqlConnectionStringPolicy).Assembly;

    public static readonly Assembly SeedingDapper =
        typeof(Full.NET.Seeding.Dapper.SeedCommandLine).Assembly;

    public static readonly Assembly HostApi = Assembly.Load("Full.NET.Host.Api");

    public static readonly Assembly HostMigrator = Assembly.Load("Full.NET.Host.Migrator");

    public static readonly Assembly MigratorHosting = typeof(Full.NET.Hosting.Migrator.FullNetMigratorHost).Assembly;

    public static readonly Assembly HostWorker = Assembly.Load("Full.NET.Host.Worker");

    public static readonly Assembly[] All =
    [
        typeof(Full.NET.Abstractions.Results.Result<>).Assembly,
        typeof(Full.NET.Caching.Fusion.CacheOptions).Assembly,
        typeof(Full.NET.Data.Abstractions.SqlStatement).Assembly,
        typeof(Full.NET.Data.CodeGeneration.Naming.NamingProfile).Assembly,
        DataDapper,
        DataMySql,
        typeof(Full.NET.Hosting.Api.IApiResultMapper).Assembly,
        typeof(Full.NET.Localization.ILocaleNormalizer).Assembly,
        typeof(Full.NET.Migrations.DbUp.IDatabaseMigrationRunner).Assembly,
        typeof(Full.NET.Modularity.Modules.IFullNetModule).Assembly,
        typeof(Full.NET.Realtime.IRealtimePublisher).Assembly,
        typeof(Full.NET.Realtime.SignalR.RealtimeOptions).Assembly,
        typeof(Full.NET.Serialization.MemoryPack.MemoryPackIntegrationEventSerializer).Assembly,
        typeof(Full.NET.Seeding.Abstractions.SeedProfile).Assembly,
        SeedingDapper,
        typeof(Full.NET.Validation.FluentValidation.ServiceCollectionExtensions).Assembly,
        typeof(Full.NET.Compatibility.AdminNet.AdminNetApiResultMapper).Assembly,
        typeof(Full.NET.Composition.FullNetHostProfile).Assembly,
        typeof(Full.NET.Modules.Identity.Contracts.VerifiedTenantContext).Assembly,
        typeof(Full.NET.Modules.Tenancy.Contracts.TenantSummary).Assembly,
        typeof(Full.NET.Modules.Organization.Contracts.OrganizationErrorCodes).Assembly,
        typeof(Full.NET.Modules.Settings.Contracts.SettingsErrorCodes).Assembly,
        typeof(Full.NET.Modules.Files.Contracts.FilesErrorCodes).Assembly,
        .. BusinessModules,
        HostApi,
        HostMigrator,
        MigratorHosting,
        HostWorker,
    ];
}
