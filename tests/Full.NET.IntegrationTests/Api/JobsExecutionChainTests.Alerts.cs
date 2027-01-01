using System.Net;
using System.Net.Http.Json;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Notifications;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Features;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Api;

public sealed partial class JobsExecutionChainTests
{
    /// <summary>真实失败写入事务消息，再以测试 Host 用户验证模板投影、重复消费与租户拒绝，不投递到外部。</summary>
    private static async Task VerifyAlertsAsync(FullNetApiFactory factory, HttpClient client, string admin, Guid id, CancellationToken token)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var tenant = services.GetRequiredService<CurrentTenantAccessor>();
        tenant.SetHost();
        try
        {
            var count = await services.GetRequiredService<IQueryExecutor>().QuerySingleOrDefaultAsync<long>(
                new SqlStatement("test.jobs.outbox_count",
                    "SELECT COUNT(*) FROM fn_outbox_message WHERE TenantId IS NULL AND MessageType = @MessageType", SqlDataScope.HostOnly),
                new { MessageType = JobFailurePublisher.EventType }, token);
            Assert.IsTrue(count >= 2, $"Expected both dispatch and handler failure events, got {count}.");
        }
        finally { tenant.Clear(); }

        var user = (await client.GetFromJsonAsync<CurrentUserResponse>("/api/v1/me", token))!;
        await NotificationProfileBindingAssertions.CreateProducerSceneAsync(client, admin, "jobs", "jobs.execution_failed", "inbox", token);
        const string templates = "/api/v1/notifications/templates";
        using var created = await client.PostAsJsonAsync(templates, new
        {
            templateKey = "jobs.execution_failed.inbox", channelKey = "inbox", contentCategoryKey = "transactional",
            draftSubject = "任务失败 {executionId}", draftBody = new { text = "请核查执行 {executionId}" },
            parameterSchema = new { schemaVersion = 1, parameters = new[] { new { name = "executionId", typeKey = "string", required = true, maxLength = 36 } } }
        }, token);
        Assert.AreEqual(HttpStatusCode.Created, created.StatusCode, await created.Content.ReadAsStringAsync(token));
        var template = (await created.Content.ReadFromJsonAsync<NotificationTemplateResponse>(token))!;
        using var published = await client.PostAsJsonAsync($"{templates}/{template.Id:D}/publish",
            new PublishNotificationTemplateRequest(template.Version, "c0"), token);
        Assert.AreEqual(HttpStatusCode.OK, published.StatusCode, await published.Content.ReadAsStringAsync(token));
        var handler = services.GetServices<IIntegrationEventHandler>().Single(x => x.EventType == JobFailurePublisher.EventType);
        using var forged = await client.PostAsJsonAsync("/api/v1/notifications/intents", new
        {
            producerKey = "jobs", sceneKey = "jobs.execution_failed", templateKey = "jobs.execution_failed.inbox",
            recipients = new[] { new { recipientTypeKey = "user", recipientKey = user.Id.ToString("N") } },
            parameters = new { executionId = id.ToString("D") }, idempotencyKey = $"jobs-{Guid.CreateVersion7():N}",
            deepLink = new { resourceTypeKey = "job_execution", resourceId = id }
        }, token);
        Assert.AreEqual(HttpStatusCode.BadRequest, forged.StatusCode);
        var bytes = services.GetRequiredService<IIntegrationEventSerializer>().Serialize(new JobFailureRequested(id, user.Id, "inbox"));
        var context = new IntegrationEventContext(Guid.CreateVersion7(), handler.EventType, 1, null, null, DateTimeOffset.UtcNow);
        // 未绑定或企业上下文不能消费 Host 信封，合法投递由 Worker 预先建立 Host 作用域。
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => handler.HandleAsync(context, bytes, token));
        var foreign = Guid.CreateVersion7();
        tenant.SetTenant(new TenantContext(foreign, "foreign", "foreign"));
        try
        {
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => handler.HandleAsync(context, bytes, token));
            Assert.AreEqual(foreign, tenant.Id);
            tenant.SetHost();
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => handler.HandleAsync(context with { TenantId = foreign }, bytes, token));
            await handler.HandleAsync(context, bytes, token);
            await handler.HandleAsync(context, bytes, token);
        }
        finally { tenant.Clear(); }
        var inbox = (await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/v1/notifications/my-inbox-messages?page=1&pageSize=100", token))!;
        var item = inbox.GetProperty("items").EnumerateArray().Single(row =>
            row.GetProperty("title").GetString()!.Contains(id.ToString("D"), StringComparison.Ordinal));
        Assert.AreEqual("jobs", item.GetProperty("producerKey").GetString());
        Assert.AreEqual("jobs.execution_failed", item.GetProperty("sceneKey").GetString());
        var link = item.GetProperty("deepLink");
        Assert.AreEqual("job_execution", link.GetProperty("resourceTypeKey").GetString());
        Assert.AreEqual(id, link.GetProperty("resourceId").GetGuid());
    }
}
