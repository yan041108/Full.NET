using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Oidc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Full.NET.IntegrationTests.Identity;

/// <summary>恢复签名材料及数据库后，核对权威签名策略并重放恢复点后的已确认撤权。</summary>
[TestClass]
[DoNotParallelize]
public sealed class IdentityOidcBackupRecoveryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Replaying_post_backup_revocation_preserves_the_other_client_session(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var ct = deadline.Token;
        await using var source = provider == DatabaseProvider.PostgreSql
            ? await AdditionalDatabaseFixture.StartPostgreSqlAsync(ct)
            : await AdditionalDatabaseFixture.StartAsync(provider, ct);
        using var material = new SigningMaterialBackup();
        using var original = new FullNetApiFactory(provider, source.ConnectionString, material.CreateSourceSettings());
        await original.InitializeAsync(ct, useSchemaTemplate: false);
        await using (var scope = original.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
            var policy = scope.ServiceProvider.GetRequiredService<IdentityOidcSigningPolicy>();
            Assert.IsTrue(await policy.ActivateAsync("rotation", ct));
            await policy.SynchronizeAsync(ct);
        }

        using var sourceAdmin = CreateHttpsClient(original);
        using var sourcePublicBrowser = CreateHttpsClient(original);
        using var sourceConfidentialBrowser = CreateHttpsClient(original);
        await AuthenticateOperatorAsync(sourceAdmin, ct);
        var publicFlow = await IdentityOidcRelyingPartyFixture.RunAuthorizationCodeFlowAsync(sourcePublicBrowser,
            IdentityOidcRelyingPartyFixture.PublicClientId, IdentityOidcRelyingPartyFixture.PublicRedirectUri, null,
            "admin", FullNetApiFactory.TestPassword, requestOfflineAccess: true, cancellationToken: ct);
        var confidentialFlow = await IdentityOidcRelyingPartyFixture.RunAuthorizationCodeFlowAsync(sourceConfidentialBrowser,
            IdentityOidcRelyingPartyFixture.ConfidentialClientId, IdentityOidcRelyingPartyFixture.ConfidentialRedirectUri,
            IdentityOidcRelyingPartyFixture.ConfidentialClientSecret, "admin", FullNetApiFactory.TestPassword,
            requestOfflineAccess: true, cancellationToken: ct);
        Assert.IsFalse(string.IsNullOrWhiteSpace(publicFlow.RefreshToken));
        Assert.IsFalse(string.IsNullOrWhiteSpace(confidentialFlow.RefreshToken));
        Assert.IsNotNull(publicFlow.IdToken);
        var originalIdToken = new JsonWebToken(publicFlow.IdToken);
        Assert.AreEqual("rotation", originalIdToken.Kid);
        var userId = Guid.Parse(originalIdToken.Subject);
        var publicSession = await FindApplicationSessionAsync(sourceAdmin, userId, IdentityOidcRelyingPartyFixture.PublicClientId, ct);

        // 受信输入只记录确认撤销的会话身份，避免在恢复材料中保留访问令牌或刷新令牌。
        Guid? confirmedRevocation = null;
        var restoredConnection = await DatabaseRecoveryBackup.RestoreAsync(provider, source, async () =>
        {
            await RevokeAsync(sourceAdmin, publicSession, ct);
            await VerifyAccessAsync(sourcePublicBrowser, publicFlow.AccessToken, HttpStatusCode.Unauthorized, ct);
            await VerifyAccessAsync(sourceConfidentialBrowser, confidentialFlow.AccessToken, HttpStatusCode.OK, ct);
            confirmedRevocation = publicSession;
        }, ct);
        Assert.IsTrue(confirmedRevocation.HasValue);

        var recoveredSettings = material.RestoreSettings();
        var incompleteSettings = new Dictionary<string, string?>(recoveredSettings);
        incompleteSettings.Remove("Identity:Oidc:SigningKeys:rotation:PublicKeyPem");
        incompleteSettings.Remove("Identity:Oidc:SigningKeys:rotation:PrivateKeyPem");
        using (var incomplete = new FullNetApiFactory(provider, restoredConnection, incompleteSettings))
        {
            var failure = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => SynchronizeSigningPolicyAsync(incomplete, ct));
            StringAssert.Contains(failure.Message, "Active signing governance material is unavailable.");
        }
        using var recovered = new FullNetApiFactory(provider, restoredConnection, recoveredSettings);
        Assert.AreEqual("rotation", await SynchronizeSigningPolicyAsync(recovered, ct));
        using var recoveredAdmin = CreateHttpsClient(recovered);
        using var recoveredBrowser = CreateHttpsClient(recovered);
        using (var response = await recoveredBrowser.GetAsync("/.well-known/jwks", ct))
        {
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            var keys = new JsonWebKeySet(await response.Content.ReadAsStringAsync(ct)).GetSigningKeys();
            Assert.IsTrue(keys.Any(key => key.KeyId == "rotation"));
            var verified = await new JsonWebTokenHandler().ValidateTokenAsync(publicFlow.IdToken, new TokenValidationParameters
            {
                ValidIssuer = IdentityOidcProtocolAssertions.Settings["Identity:Oidc:Issuer"],
                ValidAudience = IdentityOidcRelyingPartyFixture.PublicClientId,
                IssuerSigningKeys = keys,
                ValidateIssuerSigningKey = true,
                ValidateLifetime = true
            });
            Assert.IsTrue(verified.IsValid, verified.Exception?.Message);
        }

        // TestServer 始终隔离。先确认恢复点确实早于撤权，再走正式入口重放已确认的操作。
        await VerifyAccessAsync(recoveredBrowser, publicFlow.AccessToken, HttpStatusCode.OK, ct);
        await AuthenticateOperatorAsync(recoveredAdmin, ct);
        Assert.AreEqual(confirmedRevocation.Value,
            await FindApplicationSessionAsync(recoveredAdmin, userId, IdentityOidcRelyingPartyFixture.PublicClientId, ct));
        await RevokeAsync(recoveredAdmin, confirmedRevocation.Value, ct);
        await VerifyAccessAsync(recoveredBrowser, publicFlow.AccessToken, HttpStatusCode.Unauthorized, ct);
        var revokedRefresh = await IdentityOidcRelyingPartyFixture.ExchangeRefreshTokenAsync(recoveredBrowser, publicFlow.RefreshToken!,
            IdentityOidcRelyingPartyFixture.PublicClientId, null, ct);
        Assert.IsFalse(revokedRefresh.IsSuccessStatusCode);
        using var rejected = JsonDocument.Parse(revokedRefresh.RawBody);
        Assert.AreEqual("invalid_grant", rejected.RootElement.GetProperty("error").GetString());

        await VerifyAccessAsync(recoveredBrowser, confidentialFlow.AccessToken, HttpStatusCode.OK, ct);
        var retainedRefresh = await IdentityOidcRelyingPartyFixture.ExchangeRefreshTokenAsync(recoveredBrowser, confidentialFlow.RefreshToken!,
            IdentityOidcRelyingPartyFixture.ConfidentialClientId, IdentityOidcRelyingPartyFixture.ConfidentialClientSecret, ct);
        Assert.IsTrue(retainedRefresh.IsSuccessStatusCode, "同一用户的另一客户端会话无需随该次单会话撤权终止。");
        using var refreshed = JsonDocument.Parse(retainedRefresh.RawBody);
        var newAccessToken = refreshed.RootElement.GetProperty("access_token").GetString()!;
        Assert.AreEqual("rotation", new JsonWebToken(newAccessToken).Kid);
        await VerifyAccessAsync(recoveredBrowser, newAccessToken, HttpStatusCode.OK, ct);
    }

    private static HttpClient CreateHttpsClient(FullNetApiFactory factory)
    {
        var client = factory.CreateClientForHost("localhost");
        client.BaseAddress = new Uri("https://localhost");
        return client;
    }

    private static async Task<string> SynchronizeSigningPolicyAsync(FullNetApiFactory factory, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        await scope.ServiceProvider.GetRequiredService<IdentityOidcSigningPolicy>().SynchronizeAsync(ct);
        return scope.ServiceProvider.GetRequiredService<IdentityOidcSigningKeyRing>().ActiveSigningKeyId;
    }

    private static async Task AuthenticateOperatorAsync(HttpClient client, CancellationToken ct) =>
        client.DefaultRequestHeaders.Authorization = new("Bearer", await IntegrationTestAuthHelper.LoginAsHostUserAsync(
            client, "admin", FullNetApiFactory.TestPassword, ct));

    private static async Task<Guid> FindApplicationSessionAsync(HttpClient caller, Guid userId, string clientId, CancellationToken ct)
    {
        var page = await caller.GetFromJsonAsync<PagedResult<HostOnlineSessionResponse>>(
            $"/api/v1/identity/online-sessions?page=1&pageSize=50&userId={userId:D}", ct);
        Assert.IsNotNull(page);
        return page.Items.Single(item => item.ClientId == clientId).Id;
    }

    private static async Task RevokeAsync(HttpClient caller, Guid sessionId, CancellationToken ct)
    {
        using var response = await caller.PostAsJsonAsync($"/api/v1/identity/online-sessions/{sessionId:D}/revoke", new { }, ct);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync(ct));
    }

    private static async Task VerifyAccessAsync(HttpClient caller, string token, HttpStatusCode expected, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await caller.SendAsync(request, ct);
        Assert.AreEqual(expected, response.StatusCode);
    }

    private sealed class SigningMaterialBackup : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("fullnet-oidc-signing-recovery-");
        private readonly byte[] _password = RandomNumberGenerator.GetBytes(32);
        private readonly string _encryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        internal Dictionary<string, string?> CreateSourceSettings()
        {
            var settings = Settings();
            foreach (var keyId in new[] { "initial", "rotation" })
            {
                using var key = RSA.Create(2048);
                File.WriteAllBytes(Path.Combine(_root.FullName, keyId + ".pk8"),
                    key.ExportEncryptedPkcs8PrivateKey(_password, new(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 100_000)));
                AddKey(settings, keyId, key);
            }
            return settings;
        }

        internal Dictionary<string, string?> RestoreSettings()
        {
            var settings = Settings();
            foreach (var keyId in new[] { "initial", "rotation" })
            {
                using var key = RSA.Create();
                var data = File.ReadAllBytes(Path.Combine(_root.FullName, keyId + ".pk8"));
                key.ImportEncryptedPkcs8PrivateKey(_password, data, out var read);
                Assert.AreEqual(data.Length, read);
                AddKey(settings, keyId, key);
            }
            return settings;
        }

        public void Dispose()
        {
            CryptographicOperations.ZeroMemory(_password);
            _root.Delete(recursive: true);
        }

        private Dictionary<string, string?> Settings() => new(IdentityOidcProtocolAssertions.Settings)
        {
            ["Identity:Oidc:AllowDevelopmentEphemeralSigningKey"] = "false",
            ["Identity:Oidc:ActiveSigningKeyId"] = "initial",
            ["Identity:Oidc:EncryptionKeyBase64"] = _encryptionKey
        };

        private static void AddKey(Dictionary<string, string?> settings, string keyId, RSA key)
        {
            settings[$"Identity:Oidc:SigningKeys:{keyId}:PublicKeyPem"] = key.ExportRSAPublicKeyPem();
            settings[$"Identity:Oidc:SigningKeys:{keyId}:PrivateKeyPem"] = key.ExportRSAPrivateKeyPem();
        }
    }
}
