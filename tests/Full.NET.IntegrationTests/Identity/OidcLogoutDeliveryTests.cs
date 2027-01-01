using System.Net;
using System.Security.Cryptography;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Identity.Configuration;
using Full.NET.Modules.Identity.Oidc;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Identity.Retention;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Full.NET.IntegrationTests.Identity;

[TestClass]
[DoNotParallelize]
public sealed class OidcLogoutDeliveryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Logout_intents_survive_replay_and_fence_expired_workers(DatabaseProvider provider)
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
        await new OidcLogoutDeliveryScenario(scope.ServiceProvider).VerifyAsync(token);
    }
}

/// <summary>在事务中形成可靠通知，模拟两个独立 Worker 的接管，所有 HTTP 请求只进入进程内接收器。</summary>
internal sealed class OidcLogoutDeliveryScenario(IServiceProvider services) : IClock
{
    public DateTimeOffset UtcNow { get; private set; } = new(2032, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private const string Destination = "https://rp.example/backchannel";
    private readonly Guid _user = Guid.CreateVersion7();
    private readonly Guid _center = Guid.CreateVersion7();
    private readonly IQueryExecutor _queries = services.GetRequiredService<IQueryExecutor>();
    private readonly ICommandExecutor _commands = services.GetRequiredService<ICommandExecutor>();
    private readonly IOptions<DatabaseOptions> _database = services.GetRequiredService<IOptions<DatabaseOptions>>();

    internal async Task VerifyAsync(CancellationToken token)
    {
        var tenant = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        tenant.SetHost();
        var transaction = services.GetRequiredService<ICommandTransaction>();
        var serializer = services.GetRequiredService<IIntegrationEventSerializer>();
        var handler = new IdentityOidcLogoutRequestedHandler(serializer, _commands, this, _database);
        var payload = await PublishAsync(transaction, token);
        var intent = serializer.Deserialize<IdentityOidcLogoutRequested>(payload);
        Assert.AreEqual(_center, intent.CenterSessionId);
        Assert.AreEqual(Destination, intent.TargetUri);
        await handler.HandleAsync(payload, token);
        await handler.HandleAsync(payload, token);
        // 相同会话和客户端的新消息也不能改写首次冻结的目的地或投递标识。
        await handler.HandleAsync(serializer.Serialize(intent with { Id = Guid.CreateVersion7(), TargetUri = "https://other.invalid/" }), token);
        var initial = (await RowsAsync(token)).Single();
        Assert.AreEqual(intent.Id, initial.Id);
        Assert.AreEqual(Destination, initial.TargetUri);

        using var rsa = RSA.Create(2048);
        var options = Options.Create(new IdentityOidcOptions
        {
            Enable = true, Issuer = "https://issuer.invalid", ActiveSigningKeyId = "fixture",
            BackchannelAllowedOrigins = ["https://rp.example"], SigningPrepublicationSeconds = 0,
            SigningKeys = new() { ["fixture"] = new() { PrivateKeyPem = rsa.ExportPkcs8PrivateKeyPem() } },
            EncryptionKeyBase64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        });
        using var keys = new IdentityOidcSigningKeyRing(options, NullLogger<IdentityOidcSigningKeyRing>.Instance);
        var governance = new IdentityOidcKeyGovernance(_queries, _commands, transaction, this, keys,
            new IdentityOidcSigningNodeIdentity("api"), options, Options.Create(new IdentityOptions()), _database, tenant);
        Assert.IsTrue(await governance.PublishAsync("fixture", token));
        await _commands.ExecuteAsync(IdentityOidcSigningPolicySql.Insert,
            new { Id = Guid.CreateVersion7(), ActiveKeyId = "fixture", Now = UtcNow }, token);
        await governance.ReportNodeAsync(token);
        Assert.IsTrue((await governance.ActivationReadinessAsync(token)).Keys["fixture"]);

        await VerifyTakeoverAsync(options, keys, governance, initial, token);
        await VerifyExhaustionAsync(handler, serializer, intent, options, keys, token);
        await VerifyRetentionAsync(options, handler, serializer, intent, token);
        tenant.SetTenant(new TenantContext(Guid.CreateVersion7(), "logout-tenant", "隔离租户"));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => handler.HandleAsync(payload, token));
    }

    private async Task<byte[]> PublishAsync(ICommandTransaction transaction, CancellationToken token)
    {
        var client = Guid.CreateVersion7();
        await _commands.ExecuteAsync(IdentityOidcSql.InsertApplication, new IdentityOidcApplication
        {
            Id = client, ClientId = "test-rp", ClientType = "public", Version = 1, CreatedAtUtc = UtcNow, UpdatedAtUtc = UtcNow,
            PropertiesJson = """{"backchannel_logout_uri":"https://rp.example/backchannel"}""",
        }, token);
        await _commands.ExecuteAsync(IdentityOidcSessionSql.InsertCenterSession, new
        {
            Id = _center, UserId = _user, SecurityStamp = "sample", CreatedAtUtc = UtcNow, ExpiresAtUtc = UtcNow.AddHours(1),
            RevokedAtUtc = (DateTimeOffset?)null, Version = 1, UpdatedAtUtc = UtcNow,
        }, token);
        for (var i = 0; i < 2; i++)
            await _commands.ExecuteAsync(IdentityOidcSessionSql.InsertApplicationSession, new
            {
                Id = Guid.CreateVersion7(), CenterSessionId = _center, OidcApplicationId = client, ClientId = "test-rp",
                UserId = _user, ActorScope = "host", EffectiveScope = "host", ActiveTenantId = (Guid?)null,
                CreatedAtUtc = UtcNow, ExpiresAtUtc = UtcNow.AddHours(1), RevokedAtUtc = (DateTimeOffset?)null,
                Version = 1, UpdatedAtUtc = UtcNow,
            }, token);

        var publisher = new IdentityOidcLogoutPublisher(_queries, services.GetRequiredService<IOutboxWriter>());
        Task<IReadOnlyList<byte[]>> ReadAsync() => _queries.QueryAsync<byte[]>(new SqlStatement(
            "test.logout_intents", "SELECT Payload FROM fn_outbox_message WHERE MessageType = @MessageType",
            SqlDataScope.HostOnly), new { MessageType = IdentityOidcLogoutRequested.EventType }, token);
        Task<int> RevokeAsync(bool rollback) => transaction.ExecuteAsync<int>(async ct =>
        {
            var affected = await _commands.ExecuteAsync(IdentityOidcSessionSql.RevokeCenterSession,
                new { Id = _center, RevokedAtUtc = UtcNow, UpdatedAtUtc = UtcNow }, ct);
            if (rollback)
            {
                await publisher.PublishAsync(IdentityOidcLogoutSql.TargetsByCenter,
                    IdentitySqlParameters.Create(("CenterSessionId", _center)), ct);
                Assert.HasCount(1, await ReadAsync());
                throw new RollbackProbeException();
            }

            await publisher.PublishAsync(IdentityOidcLogoutSql.TargetsByRevokedUser,
                IdentitySqlParameters.Create(("UserId", _user), ("Now", UtcNow)), ct);
            return affected;
        }, token);
        await Assert.ThrowsExactlyAsync<RollbackProbeException>(() => RevokeAsync(true));
        Assert.IsEmpty(await ReadAsync());
        Assert.AreEqual(1, await RevokeAsync(false));
        return (await ReadAsync()).Single();
    }

    private async Task VerifyTakeoverAsync(IOptions<IdentityOidcOptions> options, IdentityOidcSigningKeyRing keys,
        IdentityOidcKeyGovernance governance, IdentityOidcLogoutDeliveryRow initial, CancellationToken token)
    {
        await using var peer = services.CreateAsyncScope();
        var other = peer.ServiceProvider;
        ((ICurrentTenantContextWriter)other.GetRequiredService<ICurrentTenant>()).SetHost();
        using var slow = new Receiver { Hold = true };
        using var fast = new Receiver { Status = HttpStatusCode.ServiceUnavailable };
        var first = new IdentityOidcLogoutDelivery(_queries, _commands, this, slow, keys, options, _database, governance);
        var second = new IdentityOidcLogoutDelivery(other.GetRequiredService<IQueryExecutor>(),
            other.GetRequiredService<ICommandExecutor>(), this, fast, keys, options, _database);
        var sending = first.RunOnceAsync(token);
        try
        {
            if (await Task.WhenAny(slow.Started.Task, sending).WaitAsync(TimeSpan.FromSeconds(30), token) == sending)
            {
                await sending;
                Assert.Fail("首个 Worker 未发起投递。");
            }
            Assert.AreEqual(0, await second.RunOnceAsync(token));
            Assert.IsEmpty(fast.Ids);
            var leased = (await RowsAsync(token)).Single();
            UtcNow = leased.LeaseUntilUtc!.Value;
            Assert.AreEqual(0, await _commands.ExecuteAsync(IdentityOidcLogoutSql.Complete,
                new { leased.Id, leased.LeaseId, Now = UtcNow }, token));
            Assert.AreEqual(0, await _commands.ExecuteAsync(IdentityOidcLogoutSql.Fail,
                new { leased.Id, leased.LeaseId, Now = UtcNow, NextAttempt = UtcNow, StatusKey = "failed", ErrorCode = "late" }, token));
            Assert.AreEqual(0, await second.RunOnceAsync(token));
        }
        finally
        {
            slow.Release.TrySetResult();
        }
        Assert.AreEqual(0, await sending);
        var failed = (await RowsAsync(token)).Single();
        Assert.AreEqual("http_503", failed.LastErrorCode);
        Assert.AreEqual(2, failed.AttemptCount);
        Assert.AreEqual(UtcNow.AddSeconds(4), failed.NextAttemptAtUtc);
        Assert.AreEqual(0, await second.RunOnceAsync(token));
        fast.Status = HttpStatusCode.NoContent;
        UtcNow = failed.NextAttemptAtUtc;
        Assert.AreEqual(1, await second.RunOnceAsync(token));
        Assert.AreEqual("delivered", (await RowsAsync(token)).Single().StatusKey);
        Assert.HasCount(2, fast.Ids);
        Assert.AreEqual(initial.Id.ToString("D"), slow.Ids.Single());
        Assert.IsTrue(fast.Ids.All(id => id == slow.Ids.Single()));
    }

    private async Task VerifyExhaustionAsync(IdentityOidcLogoutRequestedHandler handler, IIntegrationEventSerializer serializer,
        IdentityOidcLogoutRequested intent, IOptions<IdentityOidcOptions> options, IdentityOidcSigningKeyRing keys, CancellationToken token)
    {
        var lost = intent with { Id = Guid.CreateVersion7(), CenterSessionId = Guid.CreateVersion7() };
        await handler.HandleAsync(serializer.Serialize(lost), token);
        using var receiver = new Receiver();
        var worker = new IdentityOidcLogoutDelivery(_queries, _commands, this, receiver, keys, options, _database);
        // 模拟第八次领取后进程中断，未到期租约不能被终结或被清理。
        var until = UtcNow.AddSeconds(30);
        await _commands.ExecuteAsync(new SqlStatement("test.hold_last_logout_attempt", """
            UPDATE fn_identity_oidc_logout_delivery SET AttemptCount = 8, LeaseId = @Lease, LeaseUntilUtc = @Until
            WHERE Id = @Id
            """, SqlDataScope.HostOnly), new { lost.Id, Lease = Guid.CreateVersion7(), Until = until }, token);
        Assert.AreEqual(0, await worker.RunOnceAsync(token));
        Assert.AreEqual("pending", (await RowsAsync(token)).Single(row => row.Id == lost.Id).StatusKey);
        UtcNow = until;
        Assert.AreEqual(0, await worker.RunOnceAsync(token));
        Assert.IsEmpty(receiver.Ids);
        var exhausted = (await RowsAsync(token)).Single(row => row.Id == lost.Id);
        Assert.AreEqual("failed", exhausted.StatusKey);
        Assert.AreEqual("attempts_exhausted", exhausted.LastErrorCode);
        Assert.IsNull(exhausted.LeaseId);
        var retry = new { lost.Id, Now = UtcNow };
        Assert.AreEqual(1, await _commands.ExecuteAsync(IdentityOidcLogoutSql.Retry, retry, token));
        Assert.AreEqual(0, await _commands.ExecuteAsync(IdentityOidcLogoutSql.Retry, retry, token));
        Assert.AreEqual(1, await worker.RunOnceAsync(token));
    }

    private async Task VerifyRetentionAsync(IOptions<IdentityOidcOptions> options, IdentityOidcLogoutRequestedHandler handler,
        IIntegrationEventSerializer serializer, IdentityOidcLogoutRequested intent, CancellationToken token)
    {
        var pending = intent with { Id = Guid.CreateVersion7(), CenterSessionId = Guid.CreateVersion7() };
        await handler.HandleAsync(serializer.Serialize(pending), token);
        var runner = new IdentityOidcRetentionRunner(_commands, this, options, _database);
        var retention = new IdentityOidcRetentionOptions { Enabled = true, RetentionDays = 30 };
        Assert.AreEqual(0, (await runner.RunOnceAsync(retention, token)).LogoutDeliveriesDeleted);
        UtcNow = UtcNow.AddDays(31);
        Assert.AreEqual(2, (await runner.RunOnceAsync(retention, token)).LogoutDeliveriesDeleted);
        Assert.AreEqual(pending.Id, (await RowsAsync(token)).Single().Id);
        Assert.AreEqual(0, (await runner.RunOnceAsync(retention, token)).LogoutDeliveriesDeleted);
    }

    private Task<IReadOnlyList<IdentityOidcLogoutDeliveryRow>> RowsAsync(CancellationToken token) =>
        _queries.QueryAsync<IdentityOidcLogoutDeliveryRow>(SqlStatementSelector.SelectReference(_database.Value.Provider,
            IdentityOidcLogoutSql.ListSqlServer, IdentityOidcLogoutSql.ListMySql, IdentityOidcLogoutSql.ListMySql),
            cancellationToken: token);

    private sealed class RollbackProbeException : Exception { }

    private sealed class Receiver : HttpMessageHandler, IHttpClientFactory
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Hold { get; init; }
        public HttpStatusCode Status { get; set; } = HttpStatusCode.NoContent;
        public List<string> Ids { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var form = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(token));
            Ids.Add(new JsonWebToken(form["logout_token"].ToString()).Id);
            Started.TrySetResult();
            if (Hold) await Release.Task.WaitAsync(token);
            return new HttpResponseMessage(Status);
        }
    }
}
