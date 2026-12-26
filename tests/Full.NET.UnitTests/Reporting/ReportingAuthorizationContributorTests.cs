using Full.NET.Modules.Identity.Authorization;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Reporting;
using Full.NET.Modules.Reporting.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.UnitTests.Reporting;

/// <summary>单元测试（报表）：Reporting Authorization Contributor。</summary>
[TestClass]
public sealed class ReportingAuthorizationContributorTests
{
    [TestMethod]
    public void Worker_registers_tenant_export_permissions_without_granting_host_management()
    {
        var services = new ServiceCollection();
        new ReportingModule().AddBackgroundServices(services, new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();
        var catalog = AuthorizationCatalog.Create(provider.GetServices<IAuthorizationCatalogContributor>());
        Assert.AreEqual(AuthorizationScope.Tenant, catalog.Permissions.Single(item => item.Code == ReportingExportTaskPermissions.Create).Scope);
        Assert.AreEqual(AuthorizationScope.Tenant, catalog.Permissions.Single(item => item.Code == ReportingExportTaskPermissions.Cancel).Scope);
        Assert.AreEqual(AuthorizationScope.Tenant, catalog.Permissions.Single(item => item.Code == ReportingDefinitionGrantPermissions.PublishedRead).Scope);
        Assert.AreEqual(AuthorizationScope.Host, catalog.Permissions.Single(item => item.Code == ReportingDefinitionGrantPermissions.Update).Scope);
        Assert.IsTrue(catalog.Permissions.Single(item => item.Code == ReportingExecutionPermissions.ColumnSchemaName).Scope.HasFlag(AuthorizationScope.Tenant));
    }
    [TestMethod]
    public void Export_actions_belong_to_the_read_page_and_keep_distinct_permissions()
    {
        var catalog = AuthorizationCatalog.Create([new ReportingAuthorizationContributor()]);
        CollectionAssert.AreEquivalent(new[] { ReportingExportTaskPermissions.Create, ReportingExportTaskPermissions.Download, ReportingExportTaskPermissions.Cancel },
            catalog.Actions.Where(action => action.NavigationId == "reporting-export-tasks").Select(action => action.PermissionCode).ToArray());
    }

    [TestMethod]
    [DataRow("reporting.executions.run", AuthorizationScope.Host | AuthorizationScope.Tenant)]
    [DataRow("reporting.executions.columns.schema_name", AuthorizationScope.Host | AuthorizationScope.Tenant)]
    [DataRow("reporting.export_tasks.create", AuthorizationScope.Tenant)]
    [DataRow("reporting.export_tasks.read", AuthorizationScope.Tenant)]
    [DataRow("reporting.export_tasks.download", AuthorizationScope.Tenant)]
    [DataRow("reporting.export_tasks.cancel", AuthorizationScope.Tenant)]
    public void Execution_and_outputs_have_explicit_tenant_scope(string code, AuthorizationScope expected)
    {
        var catalog = AuthorizationCatalog.Create([new ReportingAuthorizationContributor()]);
        Assert.AreEqual(expected, catalog.Permissions.Single(permission => permission.Code == code).Scope);
        Assert.AreEqual(AuthorizationScope.Host,
            catalog.Permissions.Single(permission => permission.Code == ReportingDataSourcePermissions.Read).Scope);
    }

    [TestMethod]
    public void Contributor_publishes_reporting_permissions_and_navigation()
    {
        var catalog = AuthorizationCatalog.Create([new ReportingAuthorizationContributor()]);

        CollectionAssert.AreEquivalent(
            new[]
            {
                ReportingDataSourcePermissions.Read,
                ReportingDataSourcePermissions.Create,
                ReportingDataSourcePermissions.Update,
                ReportingDataSourcePermissions.Delete,
                ReportingDataSourcePermissions.Test,
                ReportingGroupPermissions.Read,
                ReportingGroupPermissions.Create,
                ReportingGroupPermissions.Update,
                ReportingGroupPermissions.Delete,
                ReportingDefinitionPermissions.Read,
                ReportingDefinitionGrantPermissions.Read,
                ReportingDefinitionGrantPermissions.Update,
                ReportingDefinitionGrantPermissions.PublishedRead,
                ReportingDefinitionPermissions.Create,
                ReportingDefinitionPermissions.Update,
                ReportingDefinitionPermissions.Delete,
                ReportingDefinitionPermissions.Publish,
                ReportingDefinitionPermissions.GrantTenants,
                ReportingQueryPortPermissions.Read,
                ReportingExecutionPermissions.Run,
                ReportingExecutionPermissions.ColumnSchemaName,
                ReportingExportTaskPermissions.Create,
                ReportingExportTaskPermissions.Read,
                ReportingExportTaskPermissions.Download,
                ReportingExportTaskPermissions.Cancel,
            },
            catalog.Permissions.Select(permission => permission.Code).ToArray());

        var dataSources = catalog.Navigation.Single(item => item.Id == "reporting-data-sources");
        Assert.AreEqual(ReportingDataSourcePermissions.Read, dataSources.RequiredPermission);
        Assert.AreEqual("/reporting/data-sources", dataSources.Path);

        var definitions = catalog.Navigation.Single(item => item.Id == "reporting-definitions");
        Assert.AreEqual(ReportingDefinitionPermissions.Read, definitions.RequiredPermission);
        Assert.AreEqual("/reporting/definitions", definitions.Path);

        var execute = catalog.Navigation.Single(item => item.Id == "reporting-execute");
        Assert.AreEqual(ReportingExecutionPermissions.Run, execute.RequiredPermission);
        Assert.AreEqual("/reporting/execute", execute.Path);

        var exportTasks = catalog.Navigation.Single(item => item.Id == "reporting-export-tasks");
        Assert.AreEqual(ReportingExportTaskPermissions.Read, exportTasks.RequiredPermission);
        Assert.AreEqual("/reporting/export-tasks", exportTasks.Path);
        Assert.AreEqual(ReportingExportTaskPermissions.Cancel, catalog.Actions.Single(item => item.NavigationId == "reporting-export-tasks" && item.ClientActionKey == "cancel").PermissionCode);

        CollectionAssert.AreEquivalent(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["create"] = ReportingDataSourcePermissions.Create,
                ["update"] = ReportingDataSourcePermissions.Update,
                ["delete"] = ReportingDataSourcePermissions.Delete,
                ["test"] = ReportingDataSourcePermissions.Test,
            },
            catalog.Actions
                .Where(action => action.NavigationId == "reporting-data-sources")
                .ToDictionary(
                    action => action.ClientActionKey,
                    action => action.PermissionCode,
                    StringComparer.Ordinal));

        CollectionAssert.AreEquivalent(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["create-group"] = ReportingGroupPermissions.Create,
                ["update-group"] = ReportingGroupPermissions.Update,
                ["delete-group"] = ReportingGroupPermissions.Delete,
                ["create-definition"] = ReportingDefinitionPermissions.Create,
                ["update-definition"] = ReportingDefinitionPermissions.Update,
                ["delete-definition"] = ReportingDefinitionPermissions.Delete,
                ["publish"] = ReportingDefinitionPermissions.Publish,
                ["grant-update"] = ReportingDefinitionGrantPermissions.Update,
            },
            catalog.Actions
                .Where(action => action.NavigationId == "reporting-definitions")
                .ToDictionary(
                    action => action.ClientActionKey,
                    action => action.PermissionCode,
                    StringComparer.Ordinal));
    }
}
