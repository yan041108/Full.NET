using Dapper;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Features.ManageBindings;
using Full.NET.Modules.Notifications.Features.ManageProducerScenes;
using Full.NET.Modules.Notifications.Features.ManageProviderProfiles;
using Full.NET.Modules.Notifications.Features.ManageQuotas;
using Full.NET.Modules.Notifications.Features.ManageTemplates;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    // Worker 不承载管理页面。仅在隔离的对账测试宿主中补齐 API 的查询服务。
    private static void AddNotificationManagementQueries(IServiceCollection services)
    {
        services.AddScoped<NotificationProviderProfileService>();
        services.AddScoped<NotificationBindingService>();
        services.AddScoped<NotificationTemplateService>();
        services.AddScoped<NotificationProducerSceneService>();
        services.AddScoped<NotificationQuotaService>();
    }

    private static async Task VerifyNotificationManagementAsync(
        MySqlConnection admin, IServiceProvider services, CancellationToken token)
    {
        // 两条绑定使用同一创建时间，渠道和模板只为 SMTP 指向已发布版本。
        var ids = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() }.Order().ToArray();
        await admin.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_notifications_binding
                (Id,ScopeKey,TenantScopeKey,BindingKey,DraftDispatchModeKey,DraftJson,DraftRevision,CreatedById,CreatedAtUtc)
                VALUES (@Second,'host','host','a','single','{}',1,@Actor,@Created),
                       (@First,'host','host','b','single','{}',1,@Actor,@Created);
            UPDATE fn_notifications_provider_profile SET LatestPublishedVersionId=(
                SELECT Id FROM fn_notifications_provider_profile_version WHERE ProviderTypeKey='email.smtp')
                WHERE TenantScopeKey='host' AND ProviderTypeKey='email.smtp';
            UPDATE fn_notifications_template SET LatestPublishedVersionId=(
                SELECT TemplateVersionId FROM fn_notifications_intent WHERE ProducerKey='tests.distributed.email.smtp')
                WHERE TenantScopeKey='host' AND TemplateKey='delivery-email.smtp';
            """, new { First = ids[0], Second = ids[1], Actor = Guid.CreateVersion7(), Created = DateTime.UtcNow },
            cancellationToken: token));

        var profiles = services.GetRequiredService<NotificationProviderProfileService>();
        var bindings = services.GetRequiredService<NotificationBindingService>();
        var templates = services.GetRequiredService<NotificationTemplateService>();
        var scenes = services.GetRequiredService<NotificationProducerSceneService>();
        var quotas = services.GetRequiredService<NotificationQuotaService>();
        var context = services.GetRequiredService<ICurrentTenantContextWriter>();
        context.SetTenant(new TenantContext(Guid.CreateVersion7(), "empty", "无通知配置的租户"));
        Assert.HasCount(0, (await quotas.GetOutstandingAsync(token)).Value!);
        Assert.AreEqual(0L, (await profiles.ListRegistrationAsync(1, 1, token)).Value!.Total);
        await CheckListsAsync(isHost: false);
        context.SetHost();
        await CheckListsAsync(isHost: true);
        var registration = (await profiles.ListRegistrationAsync(1, 1, token)).Value!;
        Assert.AreEqual(1L, registration.Total);
        var smtp = registration.Items.Single();
        Assert.AreEqual("email.smtp", smtp.ProviderTypeKey);
        var published = (await templates.ListAsync(1, 10, token)).Value!.Items
            .Single(item => item.TemplateKey == "delivery-email.smtp");
        Assert.AreEqual(1, published.LatestPublishedVersionNumber);
        Assert.AreEqual(published.LocaleTag, published.PublishedLocaleTags.Single());

        async Task CheckListsAsync(bool isHost)
        {
            await CheckPagesAsync<NotificationProviderProfileResponse>(
                (page, size, ct) => profiles.ListAsync(page, size, ct), row => row.Id, isHost ? 2 : 0);
            await CheckPagesAsync<NotificationTemplateResponse>(templates.ListAsync, row => row.Id, isHost ? 2 : 0);
            await CheckPagesAsync<NotificationProducerSceneResponse>(scenes.ListAsync, row => row.Id, isHost ? 2 : 0);
            await CheckPagesAsync<NotificationQuotaPolicyResponse>(quotas.ListAsync, row => row.Id, isHost ? 7 : 0);
            await CheckPagesAsync<NotificationBindingResponse>(bindings.ListAsync, row => row.Id, isHost ? 2 : 0, ids);
        }

        async Task CheckPagesAsync<T>(Func<int, int, CancellationToken, Task<Result<PagedResult<T>>>> list,
            Func<T, Guid> key, long expected, Guid[]? expectedOrder = null)
        {
            var first = (await list(1, 1, token)).Value!;
            Assert.AreEqual(expected, first.Total, typeof(T).Name);
            if (expected == 0)
            {
                Assert.HasCount(0, first.Items);
                return;
            }

            var second = (await list(2, 1, token)).Value!;
            Assert.AreEqual(expected, second.Total);
            var firstId = key(first.Items.Single());
            var secondId = key(second.Items.Single());
            Assert.AreNotEqual(firstId, secondId);
            if (expectedOrder is not null)
            {
                Assert.AreEqual(expectedOrder[0], firstId);
                Assert.AreEqual(expectedOrder[1], secondId);
            }
            var beyondEnd = (await list(int.MaxValue, 100, token)).Value!;
            Assert.AreEqual(int.MaxValue, beyondEnd.Page);
            Assert.AreEqual(expected, beyondEnd.Total);
            Assert.HasCount(0, beyondEnd.Items);
        }
    }

    // 传输替身和 SMTP 共五条投递。人工确认只移动 SMTP 的四个维度，另一条未知投递仍须待对账。
    private static async Task VerifyQuotaLedgerAsync(IServiceProvider services, long consumed, long pending, CancellationToken token)
    {
        var quotas = services.GetRequiredService<NotificationQuotaService>();
        var rows = (await quotas.GetOutstandingAsync(token)).Value!;
        Assert.HasCount(8, rows);
        foreach (var dimension in NotificationQuotaDimensions.All)
        {
            Assert.AreEqual(consumed, rows.Single(row => row.DimensionKey == dimension && row.StateKey == "consumed").Count);
            Assert.AreEqual(pending, rows.Single(row => row.DimensionKey == dimension && row.StateKey == "pending_reconciliation").Count);
        }
    }
}
