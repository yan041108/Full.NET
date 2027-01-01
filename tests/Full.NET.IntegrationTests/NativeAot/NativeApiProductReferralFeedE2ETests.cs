using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Identity;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;

namespace Full.NET.IntegrationTests.NativeAot;

/// <summary>通过 Linux 原生 API 验证产品签名、收件水位与事实冲突后的事务回滚。</summary>
[TestClass]
[DoNotParallelize]
public sealed class NativeApiProductReferralFeedE2ETests
{
    private const string Product = "native-referral";
    private const string Intake = "/api/v1/tenancy/products/" + Product + "/referral-fact-batches";
    private const string AppendPermission = "tenancy.product_referral_feeds.append";

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Native_signature_scopes_referral_batches_and_preserves_committed_watermarks(DatabaseProvider provider)
    {
        var artifact = NativeApiArtifactLocator.RequireArtifact();
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        await NativeApiDatabaseBootstrap.BootstrapAsync(provider, connection);
        var (tenant, user, key) = await ProvisionPublisherAsync(artifact, provider, connection);

        var settings = new Dictionary<string, string?>
        {
            ["FullNet:Tenancy:Products:0:TenantId"] = tenant.ToString("D"),
            ["FullNet:Tenancy:Products:0:Code"] = Product,
            ["FullNet:Tenancy:Products:0:Host"] = "localhost",
            ["FullNet:Tenancy:Products:0:ClientId"] = "fullnet-admin",
            ["FullNet:Tenancy:Products:0:Version"] = "1",
            ["FullNet:Tenancy:Products:0:Enabled"] = "true",
            ["FullNet:Tenancy:Products:0:Users:0"] = user.ToString("D"),
            ["FullNet:Tenancy:ReferralProducers:0:TenantId"] = tenant.ToString("D"),
            ["FullNet:Tenancy:ReferralProducers:0:ProductCode"] = Product,
            ["FullNet:Tenancy:ReferralProducers:0:AdmissionVersion"] = "1",
            ["FullNet:Tenancy:ReferralProducers:0:ApiKeyId"] = key.Key.Id.ToString("D"),
        };
        await using var host = await NativeApiProcessHost.StartAsync(artifact, provider, connection,
            settings, NativeAotTestTimeouts.ProcessStartup);
        using var client = host.CreateClient();

        var participant = Guid.CreateVersion7();
        var source = Guid.CreateVersion7();
        var occurrence = DateTimeOffset.UtcNow.AddMinutes(-1);
        var milestone = new Fact(source, user, participant, "CoreTask", occurrence);
        var risk = new Fact(Guid.CreateVersion7(), user, participant, "IdentityConflict", occurrence);
        var batch = new Batch(1, 1, [milestone, risk]);

        using var bearer = new HttpRequestMessage(HttpMethod.Post, Intake) { Content = JsonContent.Create(batch) };
        bearer.Headers.Authorization = new AuthenticationHeaderValue("Bearer",
            await NativeApiE2EAssertions.LoginAsync(client, host.LogFilePath));
        using var rejectedBearer = await client.SendAsync(bearer);
        await NativeApiE2EAssertions.AssertStatusAsync(rejectedBearer, HttpStatusCode.Unauthorized,
            "原生收件拒绝 Bearer 凭据", nativeLogFilePath: host.LogFilePath);

        await PostSignedAsync(HttpStatusCode.Forbidden, "签名凭据只能发送到登记产品", batch,
            Intake.Replace(Product, "other-product", StringComparison.Ordinal));
        await PostSignedAsync(HttpStatusCode.Forbidden, "拒绝签名凭据提交其他准入版本", batch with { AdmissionVersion = 2 });
        await PostSignedAsync(HttpStatusCode.Conflict, "拒绝跳过首批序号", batch with { SequenceNo = 2 });

        var accepted = await PostSignedAsync(HttpStatusCode.OK, "原生宿主接收里程碑与风控事实", batch);
        Assert.AreEqual(1L, accepted.GetProperty("sequenceNo").GetInt64());
        var through = accepted.GetProperty("completeThroughUtc").GetDateTimeOffset();
        var replayed = await PostSignedAsync(HttpStatusCode.OK, "同一事实批次重放返回原始水位",
            batch with { Events = [risk, milestone] });
        Assert.AreEqual(through, replayed.GetProperty("completeThroughUtc").GetDateTimeOffset());
        await PostSignedAsync(HttpStatusCode.Conflict, "同一序号拒绝不同的批次正文", batch with { Events = [milestone] });

        // 后续批次中的矛盾原件使本批水位更新回滚。同序号的空批次仍能继续收件。
        await PostSignedAsync(HttpStatusCode.Conflict, "拒绝复用已登记的事实编号",
            new(1, 2, [milestone with { Kind = "AdvancedTask" }]));
        var next = await PostSignedAsync(HttpStatusCode.OK, "矛盾原件回滚后按原序号接受空批次", new(1, 2, []));
        Assert.AreEqual(2L, next.GetProperty("sequenceNo").GetInt64());
        Assert.IsGreaterThan(through, next.GetProperty("completeThroughUtc").GetDateTimeOffset());

        await host.StopGracefullyAsync();
        host.AssertNoFatalMarkersInLogs();

        async Task<JsonElement> PostSignedAsync(HttpStatusCode expected, string assertion, Batch input, string? path = null)
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(input, JsonSerializerOptions.Web);
            using var response = await IdentitySignatureAuthenticationAssertions.SendSignedAsync(client, HttpMethod.Post,
                path ?? Intake, key.Secret, key.Key.KeyPrefix, body);
            await NativeApiE2EAssertions.AssertStatusAsync(response, expected, assertion, nativeLogFilePath: host.LogFilePath);
            return expected == HttpStatusCode.OK ? await response.Content.ReadFromJsonAsync<JsonElement>() : default;
        }
    }

    private static async Task<(Guid Tenant, Guid User, CreateHostApiKeyResponse Key)> ProvisionPublisherAsync(
        NativeApiArtifact artifact, DatabaseProvider provider, string connection)
    {
        // 由原生管理 API 签发凭据。后续启动从部署配置读取绑定，仅配置凭据 ID。
        await using var host = await NativeApiProcessHost.StartAsync(artifact, provider, connection,
            new Dictionary<string, string?>(), NativeAotTestTimeouts.ProcessStartup);
        using var admin = host.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await NativeApiE2EAssertions.LoginAsync(admin, host.LogFilePath));
        var actor = await admin.GetFromJsonAsync<CurrentUserResponse>("/api/v1/me");
        Assert.IsNotNull(actor);
        var tenants = await admin.GetFromJsonAsync<TenantContextSummary[]>("/api/v1/tenancy/available");
        Assert.IsNotNull(tenants);
        var tenant = tenants.Single(item => item.Identifier == "local");
        using var response = await admin.PostAsJsonAsync("/api/v1/identity/api-keys",
            new CreateHostApiKeyRequest(actor.Id, "原生推广收件测试", [AppendPermission], null));
        await NativeApiE2EAssertions.AssertStatusAsync(response, HttpStatusCode.Created,
            "签发精确推广收件权限凭据", nativeLogFilePath: host.LogFilePath);
        var key = await response.Content.ReadFromJsonAsync<CreateHostApiKeyResponse>();
        Assert.IsNotNull(key);
        await host.StopGracefullyAsync();
        host.AssertNoFatalMarkersInLogs();
        return (tenant.Id, actor.Id, key);
    }

    private sealed record Batch(int AdmissionVersion, long SequenceNo, Fact[] Events);
    private sealed record Fact(Guid SourceId, Guid UserId, Guid ParticipantId, string Kind, DateTimeOffset OccurredAtUtc);
}
