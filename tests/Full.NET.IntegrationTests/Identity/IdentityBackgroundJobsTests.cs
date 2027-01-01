using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.OrganizationUnitProjection;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Identity.Retention;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Identity;

[TestClass]
[DoNotParallelize]
public sealed class IdentityBackgroundJobsTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Identity_jobs_reconcile_apply_and_clean_up(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = timeout.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token)
            : null;
        var connection = provider switch
        {
            DatabaseProvider.SqlServer => await SharedDatabaseFixture.CreateSqlServerDatabaseAsync(),
            DatabaseProvider.MySql => await SharedDatabaseFixture.CreateMySqlDatabaseAsync(),
            _ => extra!.ConnectionString,
        };
        await using var factory = new FullNetApiFactory(provider, connection);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        await using var scope = factory.Services.CreateAsyncScope();
        await new IdentityBackgroundJobsScenario(scope.ServiceProvider).VerifyAsync(token);
    }
}

/// <summary>用相同数据验证账号挑战对账、用户单元投影与临时状态清理。</summary>
internal sealed class IdentityBackgroundJobsScenario(IServiceProvider services) : IClock
{
    public DateTimeOffset UtcNow { get; private set; } = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    internal async Task VerifyAsync(CancellationToken token)
    {
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        context.SetHost();
        var database = services.GetRequiredService<IOptions<DatabaseOptions>>();
        await AccountChallengeReconciliationTests.VerifyDatabaseAsync(services, database.Value.Provider, token);
        await VerifyProjectionAsync(database, context, token);
        await VerifyCleanupAsync(database, token);
    }

    private async Task VerifyProjectionAsync(IOptions<DatabaseOptions> database,
        ICurrentTenantContextWriter context, CancellationToken token)
    {
        var queries = services.GetRequiredService<IQueryExecutor>();
        var commands = services.GetRequiredService<ICommandExecutor>();
        var serializer = services.GetRequiredService<IIntegrationEventSerializer>();
        IIntegrationEventHandler handler = new OrganizationUserUnitChangedIntegrationEventHandler(serializer, commands, database);
        var first = new TenantContext(Guid.CreateVersion7(), "projection-first", "投影甲");
        var second = new TenantContext(Guid.CreateVersion7(), "projection-second", "投影乙");
        var id = Guid.CreateVersion7();
        var user = Guid.CreateVersion7();
        var removed = new IdentityOrganizationUserUnitChangedIntegrationEvent(first.Id, id, user, Guid.CreateVersion7(), false, 2, UtcNow);
        var active = removed with { TenantId = second.Id, UnitId = Guid.CreateVersion7(), IsActive = true, Version = 1 };
        var envelope = new IntegrationEventContext(Guid.CreateVersion7(), handler.EventType, handler.SchemaVersion, first.Id, null, UtcNow);

        context.SetTenant(first);
        await handler.HandleAsync(envelope, serializer.Serialize(removed), token);
        await handler.HandleAsync(envelope, serializer.Serialize(removed with { IsActive = true }), token);
        await handler.HandleAsync(envelope, serializer.Serialize(removed with { IsActive = true, Version = 1 }), token);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            handler.HandleAsync(envelope, serializer.Serialize(active with { Version = 3 }), token));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            handler.HandleAsync(envelope with { TenantId = null }, serializer.Serialize(active), token));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => handler.HandleAsync(serializer.Serialize(active), token));

        // 投影写入与消费事务一起回滚，重新消费后仍可推进版本。
        var restored = removed with { IsActive = true, Version = 3 };
        var transaction = services.GetRequiredService<ICommandTransaction>();
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => transaction.ExecuteAsync<int>(async ct =>
        {
            await handler.HandleAsync(envelope, serializer.Serialize(restored), ct);
            throw new InvalidOperationException("模拟消费失败");
        }, token));

        context.SetTenant(second);
        await handler.HandleAsync(envelope with { TenantId = second.Id }, serializer.Serialize(active), token);
        context.SetHost();
        Assert.AreEqual(1L, await CountProjectionAsync(removed));
        Assert.AreEqual(1L, await CountProjectionAsync(active));
        context.SetTenant(first);
        await handler.HandleAsync(envelope, serializer.Serialize(restored), token);
        context.SetHost();
        Assert.AreEqual(1L, await CountProjectionAsync(restored));
        Assert.AreEqual(1L, await CountProjectionAsync(active));

        Task<long> CountProjectionAsync(IdentityOrganizationUserUnitChangedIntegrationEvent state) =>
            queries.QuerySingleOrDefaultAsync<long>(new SqlStatement("test.identity_user_unit_projection",
                """
                SELECT COUNT(*) FROM fn_identity_organization_user_unit_projection
                WHERE TenantId = @TenantId AND AssignmentId = @AssignmentId AND UserId = @UserId AND UnitId = @UnitId
                  AND SourceVersion = @Version AND IsActive = @IsActive
                """, SqlDataScope.HostOnly),
                new { state.TenantId, state.AssignmentId, state.UserId, state.UnitId, state.Version, state.IsActive }, token);
    }

    private async Task VerifyCleanupAsync(IOptions<DatabaseOptions> database, CancellationToken token)
    {
        var commands = services.GetRequiredService<ICommandExecutor>();
        var queries = services.GetRequiredService<IQueryExecutor>();
        await services.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
        {
            var created = UtcNow.AddMinutes(-5);
            // 首轮需要跨过 500 行边界，同时保留下一秒才过期的行。
            for (var index = 0; index < 502; index++)
            {
                var id = Guid.CreateVersion7();
                await commands.ExecuteAsync(SignatureNonceSql.TryInsert, new
                {
                    Id = id, AccessKeyId = "fixture-access", NonceDigest = id.ToString("N").PadLeft(64, '0'),
                    CreatedAtUtc = created, ExpiresAtUtc = index == 501 ? UtcNow.AddSeconds(1) : UtcNow,
                }, ct);
            }

            foreach (var expiry in new[] { UtcNow.AddSeconds(-1), UtcNow, UtcNow.AddSeconds(1) })
                await commands.ExecuteAsync(OAuthAuthorizationStateSql.Insert, new
                {
                    Id = Guid.CreateVersion7(), ProviderKey = "fixture", CodeVerifier = "synthetic-verifier",
                    Nonce = "synthetic-nonce", Mode = "login", UserId = (Guid?)null, ReturnUrl = "/",
                    CreatedAtUtc = created, ExpiresAtUtc = expiry,
                }, ct);
            return true;
        }, token);

        using var worker = new IdentityEphemeralStateRetentionHostedService(services.GetRequiredService<IServiceScopeFactory>(),
            this, database, services.GetRequiredService<ILogger<IdentityEphemeralStateRetentionHostedService>>());
        await worker.RunCycleAsync(token);
        await AssertRemainingAsync(1L);
        await worker.RunCycleAsync(token);
        await AssertRemainingAsync(1L);
        UtcNow = UtcNow.AddSeconds(1);
        await worker.RunCycleAsync(token);
        await AssertRemainingAsync(0L);

        async Task AssertRemainingAsync(long expected)
        {
            Assert.AreEqual(expected, await queries.QuerySingleOrDefaultAsync<long>(new SqlStatement(
                "test.identity_nonce_rows", "SELECT COUNT(*) FROM fn_identity_signature_nonce", SqlDataScope.HostOnly),
                cancellationToken: token));
            Assert.AreEqual(expected, await queries.QuerySingleOrDefaultAsync<long>(new SqlStatement(
                "test.identity_oauth_state_rows", "SELECT COUNT(*) FROM fn_identity_oauth_authorization_state", SqlDataScope.HostOnly),
                cancellationToken: token));
        }
    }
}
