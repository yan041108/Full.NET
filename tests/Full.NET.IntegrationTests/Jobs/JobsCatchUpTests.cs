using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Persistence;
using Full.NET.Modules.Jobs.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Jobs;

/// <summary>验证补跑配置往返、派发计数及游标推进在四种数据库上保持一致。</summary>
[TestClass]
[DoNotParallelize]
public sealed class JobsCatchUpTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Calendar_ExcludesUtcDatesInPreviewAndDispatch(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = deadline.Token;
        var database = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        await using var factory = new FullNetApiFactory(provider, database);
        await factory.InitializeAsync(token);
        using var client = factory.CreateClientForHost("localhost");
        var user = await factory.CreateHostIdentityAsync("jobs-calendar-" + Guid.NewGuid().ToString("N"),
            [HostJobPermissions.DefinitionsCreate, HostJobPermissions.SchedulesRead,
             HostJobPermissions.SchedulesCreate, HostJobPermissions.ExecutionsRead], token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        using var definition = await client.PostAsJsonAsync("/api/v1/jobs/host-definitions",
            new CreateHostJobDefinitionRequest("calendar.test", JobHandlerKinds.Ping, null, "calendar", null, null), token);
        Assert.AreEqual(HttpStatusCode.Created, definition.StatusCode);
        var job = await definition.Content.ReadFromJsonAsync<HostJobDefinitionResponse>(token);
        Assert.IsNotNull(job);
        const string path = "/api/v1/jobs/host-schedules";
        var midnight = new DateTimeOffset(DateTimeOffset.UtcNow.UtcDateTime.Date, TimeSpan.Zero);
        var excludedDate = midnight.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var followingDate = midnight.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var previewPath = $"{path}/cron-preview?cronExpression=0%20*%20*%20*%20*&timeZoneId=UTC&excludedDates={excludedDate},{followingDate}";
        var preview = await client.GetFromJsonAsync<HostJobScheduleCronPreviewResponse>(previewPath, token);
        Assert.IsNotNull(preview);
        Assert.AreEqual(midnight.AddDays(2), preview.NextExecutionAtUtc);
        using var invalidPreview = await client.GetAsync(previewPath + ",2026-02-30", token);
        Assert.AreEqual(HttpStatusCode.BadRequest, invalidPreview.StatusCode);
        var request = new CreateHostJobScheduleRequest(job.Id, JobTriggerKinds.Cron, "0 * * * *", "UTC", null,
            JobMisfirePolicies.FireOnce, null, null, null,
            Policy: new JobSchedulePolicy(MaxCatchUpRuns: 3, ExcludedDates: [excludedDate, followingDate]));
        using var rejected = await client.PostAsJsonAsync(path, request with
        {
            Policy = new JobSchedulePolicy(ExcludedDates: [excludedDate, excludedDate])
        }, token);
        Assert.AreEqual(HttpStatusCode.BadRequest, rejected.StatusCode);

        using var create = await client.PostAsJsonAsync(path, request, token);
        Assert.AreEqual(HttpStatusCode.Created, create.StatusCode);
        var schedule = await create.Content.ReadFromJsonAsync<HostJobScheduleResponse>(token);
        Assert.IsNotNull(schedule);
        Assert.AreEqual(preview.NextExecutionAtUtc, schedule.NextExecutionAtUtc);
        var savedDates = schedule.Policy?.ExcludedDates;
        Assert.IsNotNull(savedDates);
        CollectionAssert.AreEqual(new[] { excludedDate, followingDate }, savedDates);

        // 将游标拨到第一个排除日的前一小时。仅这一轮可补跑，随后跨过两个排除日。
        var due = midnight.AddHours(-1);
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
        var command = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();
        Assert.AreEqual(1, await command.ExecuteAsync(
            new SqlStatement("test.make_job_schedule_due",
                "UPDATE fn_jobs_schedule SET NextExecutionAtUtc = @Due WHERE Id = @Id AND TenantId IS NULL",
                SqlDataScope.HostOnly), JobsSqlParameters.Create(("Id", schedule.Id), ("Due", due)), token));
        Assert.AreEqual(1, await scope.ServiceProvider.GetRequiredService<JobScheduleDispatcher>().ProcessDueAsync(10, token));
        var after = await client.GetFromJsonAsync<HostJobScheduleResponse>($"{path}/{schedule.Id:D}", token);
        Assert.IsNotNull(after);
        Assert.AreEqual(1L, after.NumberOfRuns);
        Assert.AreEqual(preview.NextExecutionAtUtc, after.NextExecutionAtUtc);
        var runs = await client.GetFromJsonAsync<PagedResult<HostJobExecutionResponse>>(
            $"/api/v1/jobs/host-executions?jobScheduleId={schedule.Id:D}", token);
        Assert.IsNotNull(runs);
        Assert.AreEqual(due, runs.Items.Single().ScheduledForUtc);
    }

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task CatchUp_RespectsRemainingRunsAndCommitsOnlyOnce(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = deadline.Token;
        await using var additional = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var database = additional?.ConnectionString ?? (provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync());
        await using var factory = new FullNetApiFactory(provider, database);
        await factory.InitializeAsync(token, useSchemaTemplate: additional is null);
        using var client = factory.CreateClientForHost("localhost");
        var user = await factory.CreateHostIdentityAsync("jobs-" + Guid.NewGuid().ToString("N"),
            [HostJobPermissions.DefinitionsRead, HostJobPermissions.DefinitionsCreate,
             HostJobPermissions.SchedulesRead, HostJobPermissions.SchedulesCreate, HostJobPermissions.ExecutionsRead]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        using var definition = await client.PostAsJsonAsync("/api/v1/jobs/host-definitions",
            new CreateHostJobDefinitionRequest("catchup.test", JobHandlerKinds.Ping, null, "catchup", null, null), token);
        Assert.AreEqual(HttpStatusCode.Created, definition.StatusCode);
        var job = await definition.Content.ReadFromJsonAsync<HostJobDefinitionResponse>(token);
        Assert.IsNotNull(job);
        const string path = "/api/v1/jobs/host-schedules";
        var request = new CreateHostJobScheduleRequest(job.Id, JobTriggerKinds.Cron, "@every 3600s", "UTC", null,
            JobMisfirePolicies.FireOnce, null, null, null, Policy: new JobSchedulePolicy(MaxRuns: 2, MaxCatchUpRuns: 3));
        foreach (var invalid in new[]
        {
            request with { Policy = new JobSchedulePolicy(MaxCatchUpRuns: 1) },
            request with { Policy = new JobSchedulePolicy(MaxCatchUpRuns: 11) },
            request with { MisfirePolicy = JobMisfirePolicies.Skip },
            request with { TriggerKind = JobTriggerKinds.OneTime, CronExpression = null, OneTimeAtUtc = DateTimeOffset.UtcNow.AddDays(1) },
        })
        {
            using var rejected = await client.PostAsJsonAsync(path, invalid, token);
            Assert.AreEqual(HttpStatusCode.BadRequest, rejected.StatusCode);
        }

        using var create = await client.PostAsJsonAsync(path, request, token);
        Assert.AreEqual(HttpStatusCode.Created, create.StatusCode);
        var schedule = await create.Content.ReadFromJsonAsync<HostJobScheduleResponse>(token);
        Assert.IsNotNull(schedule);
        Assert.AreEqual(request.Policy, schedule.Policy);

        // 把游标拨到四个半小时前，确保五个到期点中最近两个仍在同一稳定时间窗内。
        var due = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).AddMinutes(-270);
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
        var command = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();
        Assert.AreEqual(1, await command.ExecuteAsync(
            new SqlStatement("test.make_job_schedule_due",
                "UPDATE fn_jobs_schedule SET NextExecutionAtUtc = @Due WHERE Id = @Id AND TenantId IS NULL",
                SqlDataScope.HostOnly), JobsSqlParameters.Create(("Id", schedule.Id), ("Due", due)), token));
        var dispatcher = scope.ServiceProvider.GetRequiredService<JobScheduleDispatcher>();
        Assert.AreEqual(2, await dispatcher.ProcessDueAsync(10, token));
        Assert.AreEqual(0, await dispatcher.ProcessDueAsync(10, token));
        var after = await client.GetFromJsonAsync<HostJobScheduleResponse>($"{path}/{schedule.Id:D}", token);
        Assert.IsNotNull(after);
        Assert.AreEqual(2L, after.NumberOfRuns);
        Assert.IsNotNull(after.CompletedAtUtc);
        Assert.IsNull(after.NextExecutionAtUtc);
        Assert.AreEqual(schedule.Version + 1, after.Version);
        var runs = await client.GetFromJsonAsync<PagedResult<HostJobExecutionResponse>>(
            $"/api/v1/jobs/host-executions?jobScheduleId={schedule.Id:D}", token);
        Assert.IsNotNull(runs);
        Assert.HasCount(2, runs.Items);
        Assert.AreNotEqual(runs.Items[0].Id, runs.Items[1].Id);
        CollectionAssert.AreEqual(new DateTimeOffset?[] { due.AddHours(3), due.AddHours(4) },
            runs.Items.Select(run => run.ScheduledForUtc).Order().ToArray());
    }
}
