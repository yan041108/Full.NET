using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Jobs;

namespace Full.NET.IntegrationTests.Api;

/// <summary>集成测试：JobsApiMySql。</summary>
[TestClass]
public sealed class JobsApiMySqlTests
{
    [TestMethod]
    public async Task Host_schedule_conflict_and_cleanup_follow_contract_with_mysql()
    {
        using var factory = new FullNetApiFactory(
            DatabaseProvider.MySql,
            await SharedDatabaseFixture.CreateMySqlDatabaseAsync());

        await JobsScheduleAssertions.VerifyManagementAsync(factory);
    }

    [TestMethod]
    public async Task Host_job_definition_and_trigger_follow_contract_with_mysql()
    {
        var concurrencyProbe = new JobsBoundedConcurrencyProbe();
        using var factory = new FullNetApiFactory(
            DatabaseProvider.MySql,
            await SharedDatabaseFixture.CreateMySqlDatabaseAsync(),
            new Dictionary<string, string?> { ["Jobs:Http:AllowPrivateNetwork"] = "true" },
            configureTestServices: services =>
            {
                JobsBoundedConcurrencyAssertions.ConfigureServices(
                    services,
                    concurrencyProbe);
                JobsRetrySchedulingAssertions.ConfigureServices(services);
            });

        await JobsHostDefinitionAssertions.VerifyAsync(
            factory,
            concurrencyProbe);
    }
}
