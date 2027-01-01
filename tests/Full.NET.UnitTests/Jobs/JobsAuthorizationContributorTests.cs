using Full.NET.Modules.Identity.Authorization;
using Full.NET.Modules.Jobs;
using Full.NET.Modules.Jobs.Contracts;

namespace Full.NET.UnitTests.Jobs;

/// <summary>任务定义、执行与计划的精确权限目录回归。</summary>
[TestClass]
public sealed class JobsAuthorizationContributorTests
{
    /// <summary>验证全部稳定权限及每个页面操作的授权映射。</summary>
    [TestMethod]
    public void Contributor_publishes_exact_host_job_permissions_actions_and_navigation()
    {
        var catalog = AuthorizationCatalog.Create([new JobsAuthorizationContributor()]);

        CollectionAssert.AreEqual(
            new[]
            {
                HostJobPermissions.DefinitionsCreate,
                HostJobPermissions.DefinitionsDelete,
                HostJobPermissions.DefinitionsDisable,
                HostJobPermissions.DefinitionsEnable,
                HostJobPermissions.DefinitionsRead,
                HostJobPermissions.DefinitionsTrigger,
                HostJobPermissions.DefinitionsUpdate,
                HostJobPermissions.ExecutionsCancel,
                HostJobPermissions.ExecutionsClear,
                HostJobPermissions.ExecutionsRead,
                HostJobPermissions.HealthControl,
                HostJobPermissions.HealthRead,
                HostJobPermissions.SchedulesCreate,
                HostJobPermissions.SchedulesDelete,
                HostJobPermissions.SchedulesPause,
                HostJobPermissions.SchedulesRead,
                HostJobPermissions.SchedulesReset,
                HostJobPermissions.SchedulesResume,
                HostJobPermissions.SchedulesUpdate,
            },
            catalog.Permissions.Select(permission => permission.Code).ToArray());

        var cancelAction = catalog.Actions.Single(action => action.PermissionCode == HostJobPermissions.ExecutionsCancel);
        Assert.AreEqual("host-job-executions", cancelAction.NavigationId);

        var hostJobs = catalog.Navigation.Single(item => item.Id == "host-jobs");
        Assert.AreEqual(HostJobPermissions.DefinitionsRead, hostJobs.RequiredPermission);
        var hostSchedules = catalog.Navigation.Single(item => item.Id == "host-job-schedules");
        Assert.AreEqual(HostJobPermissions.SchedulesRead, hostSchedules.RequiredPermission);

        CollectionAssert.AreEqual(
            new[]
            {
                HostJobPermissions.DefinitionsCreate,
                HostJobPermissions.DefinitionsUpdate,
                HostJobPermissions.DefinitionsDisable,
                HostJobPermissions.DefinitionsEnable,
                HostJobPermissions.DefinitionsDelete,
                HostJobPermissions.DefinitionsTrigger,
                HostJobPermissions.ExecutionsClear,
            },
            catalog.Actions
                .Where(action => action.NavigationId == "host-jobs")
                .OrderBy(action => action.Order)
                .Select(action => action.PermissionCode)
                .ToArray());

        CollectionAssert.AreEqual(
            new[]
            {
                HostJobPermissions.SchedulesCreate,
                HostJobPermissions.SchedulesUpdate,
                HostJobPermissions.SchedulesDelete,
                HostJobPermissions.SchedulesPause,
                HostJobPermissions.SchedulesResume,
                HostJobPermissions.SchedulesReset,
            },
            catalog.Actions
                .Where(action => action.NavigationId == "host-job-schedules")
                .OrderBy(action => action.Order)
                .Select(action => action.PermissionCode)
                .ToArray());
    }
}
