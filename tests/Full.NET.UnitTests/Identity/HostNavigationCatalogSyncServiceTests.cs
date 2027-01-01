using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Auditing;
using Full.NET.Modules.Identity;
using Full.NET.Modules.Identity.Authorization;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.GetNavigation;
using Full.NET.Modules.Identity.Features.ManageHostMenus;
using Full.NET.Modules.Identity.Persistence;
using NSubstitute;

namespace Full.NET.UnitTests.Identity;

/// <summary>单元测试（Identity）：Host Navigation Catalog Sync Service。</summary>
[TestClass]
public sealed class HostNavigationCatalogSyncServiceTests
{
    [TestMethod]
    public void BuildActionRouteName_ReplacesDotsWithHyphens()
    {
        Assert.AreEqual(
            "identity-users-create",
            HostNavigationCatalogSyncService.BuildActionRouteName("identity.users.create"));
    }

    [TestMethod]
    public void BuildModuleDirectoryRouteName_PrefixesModuleKey()
    {
        Assert.AreEqual(
            "module-identity",
            HostNavigationCatalogSyncService.BuildModuleDirectoryRouteName("identity"));
    }

    [TestMethod]
    public void BuildModuleDirectoryPath_UsesModulesSegment()
    {
        Assert.AreEqual(
            "/modules/tenancy",
            HostNavigationCatalogSyncService.BuildModuleDirectoryPath("tenancy"));
    }

    [TestMethod]
    public void IsModuleDirectoryRouteName_DetectsModuleDirectories()
    {
        Assert.IsTrue(
            HostNavigationCatalogSyncService.IsModuleDirectoryRouteName("module-identity"));
        Assert.IsFalse(
            HostNavigationCatalogSyncService.IsModuleDirectoryRouteName("users"));
    }

    [TestMethod]
    public void BuildDomainDirectoryRouteName_PrefixesDomainKey()
    {
        Assert.AreEqual(
            "domain-overview-platform",
            HostNavigationCatalogSyncService.BuildDomainDirectoryRouteName("overview-platform"));
    }

    [TestMethod]
    public void BuildDomainDirectoryPath_UsesDomainsSegment()
    {
        Assert.AreEqual(
            "/domains/tenancy-commerce",
            HostNavigationCatalogSyncService.BuildDomainDirectoryPath("tenancy-commerce"));
    }

    [TestMethod]
    public void IsDomainDirectoryRouteName_DetectsDomainDirectories()
    {
        Assert.IsTrue(
            HostNavigationCatalogSyncService.IsDomainDirectoryRouteName("domain-other"));
        Assert.IsFalse(
            HostNavigationCatalogSyncService.IsDomainDirectoryRouteName("module-identity"));
    }

    [TestMethod]
    public void ResolveDomainKeyForModule_MapsKnownModulesAndFallsBackToOther()
    {
        Assert.AreEqual(
            "overview-platform",
            HostNavigationDomainLayout.ResolveDomainKeyForModule("identity"));
        Assert.AreEqual(
            "operations-security",
            HostNavigationDomainLayout.ResolveDomainKeyForModule("settings"));
        Assert.AreEqual(
            HostNavigationDomainLayout.OtherDomainKey,
            HostNavigationDomainLayout.ResolveDomainKeyForModule("unknown-module"));
    }

    [TestMethod]
    public async Task AuthenticationEventReaderCanOpenAuditDirectoryWithoutTimelinePermission()
    {
        var catalog = AuthorizationCatalog.Create([new IdentityAuthorizationContributor(), new AuditingAuthorizationContributor()]);
        var query = Substitute.For<IQueryExecutor>();
        var commands = Substitute.For<ICommandExecutor>();
        var idGenerator = Substitute.For<IIdGenerator>();
        idGenerator.NewId().Returns(_ => Guid.CreateVersion7());
        var inserted = new List<InsertIdentityNavigation>();
        commands.ExecuteAsync(Arg.Any<SqlStatement>(), Arg.Any<object?>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            if (call.ArgAt<object?>(1) is InsertIdentityNavigation menu)
            {
                inserted.Add(menu);
            }

            return 1;
        });

        var sync = new HostNavigationCatalogSyncService(query, commands, catalog, Substitute.For<IClock>(), idGenerator);
        await sync.SyncMissingCatalogEntriesAsync();

        var module = inserted.Single(item => item.RouteName == "module-auditing");
        Assert.AreEqual(IdentityAuthorizationContributor.NavigationRead, module.RequiredPermission);
        var definitions = inserted.Where(item => item.Id == module.Id || item.ParentId == module.Id)
            .Where(item => item.MenuType != IdentityHostMenuTypes.Button)
            .Select(item => new NavigationDefinition(item.RouteName, item.Id == module.Id ? null : module.RouteName,
                item.RouteName, item.Path, item.ComponentKey, item.Title, item.Caption, item.Icon,
                item.DisplayOrder, item.RequiredPermission, MenuType: item.MenuType))
            .ToArray();
        var projector = new NavigationProjector(catalog);
        var navigation = projector.Project([IdentityAuthorizationContributor.NavigationRead, AuthenticationEventPermissions.Read],
            isHostDataContext: true, additionalDefinitions: definitions);
        CollectionAssert.AreEqual(new[] { "authentication-events" },
            navigation.Single(item => item.Id == module.RouteName).Children.Select(item => item.Id).ToArray());
        var noAuditPermission = projector.Project([IdentityAuthorizationContributor.NavigationRead],
            isHostDataContext: true, additionalDefinitions: definitions);
        Assert.IsFalse(noAuditPermission.Any(item => item.Id == module.RouteName));
        await commands.Received(1).ExecuteAsync(HostNavigationCatalogSyncService.RepairAuditingDirectoryPermission,
            Arg.Is<IReadOnlyDictionary<string, object?>>(arguments =>
                arguments != null && Equals(arguments["RequiredPermission"], IdentityAuthorizationContributor.NavigationRead)),
            Arg.Any<CancellationToken>());
    }
}
