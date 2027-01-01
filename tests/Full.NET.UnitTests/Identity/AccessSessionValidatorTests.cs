using System.Security.Claims;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Hosting.Security;
using Full.NET.Modules.Identity.Configuration;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Oidc;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Identity.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using NSubstitute;

namespace Full.NET.UnitTests.Identity;

/// <summary>单元测试（Identity）：Access Session Validator。</summary>
[TestClass]
public sealed class AccessSessionValidatorTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 18, 1, 2, 3, TimeSpan.Zero);
    private static readonly Guid UserId =
        Guid.Parse("01981f2a-1200-7000-8000-000000000001");
    private static readonly Guid SessionId =
        Guid.Parse("01981f2a-1200-7000-8000-000000000002");
    private static readonly Guid TenantId =
        Guid.Parse("01981f2a-1200-7000-8000-000000000003");

    [TestMethod]
    public async Task Active_host_session_is_accepted()
    {
        var fixture = new Fixture(CreateRecord());

        var accepted = await fixture.Validator.IsValidAsync(CreatePrincipal());

        Assert.IsTrue(accepted);
    }

    [TestMethod]
    [DataRow("revoked")]
    [DataRow("consumed")]
    [DataRow("expired")]
    [DataRow("disabled")]
    [DataRow("locked")]
    public async Task Inactive_session_or_account_is_rejected(string state)
    {
        var record = CreateRecord();
        switch (state)
        {
            case "revoked":
                record.RevokedAtUtc = Now;
                break;
            case "consumed":
                record.ConsumedAtUtc = Now;
                break;
            case "expired":
                record.ExpiresAtUtc = Now;
                break;
            case "disabled":
                record.IsActive = false;
                break;
            case "locked":
                record.LockoutEndUtc = Now.AddMinutes(5);
                break;
        }

        var fixture = new Fixture(record);

        var accepted = await fixture.Validator.IsValidAsync(CreatePrincipal());

        Assert.IsFalse(accepted);
    }

    [TestMethod]
    public async Task Rotated_security_stamp_rejects_the_old_access_token()
    {
        var fixture = new Fixture(CreateRecord(securityStamp: "new-stamp"));

        var accepted = await fixture.Validator.IsValidAsync(CreatePrincipal());

        Assert.IsFalse(accepted);
    }

    [TestMethod]
    public async Task Tenant_context_switch_rejects_old_token_and_accepts_new_token()
    {
        var fixture = new Fixture(CreateRecord(activeTenantId: TenantId));

        var oldTokenAccepted = await fixture.Validator.IsValidAsync(CreatePrincipal());
        var newTokenAccepted = await fixture.Validator.IsValidAsync(
            CreatePrincipal(TenantId));

        Assert.IsFalse(oldTokenAccepted);
        Assert.IsTrue(newTokenAccepted);
    }

    [TestMethod]
    public async Task Actor_scope_mismatch_is_rejected()
    {
        var fixture = new Fixture(CreateRecord(scopeKey: "host"));

        var accepted = await fixture.Validator.IsValidAsync(
            CreatePrincipal(actorScope: $"tenant:{TenantId:N}"));

        Assert.IsFalse(accepted);
    }

    [TestMethod]
    public async Task Database_outage_fails_closed_for_legacy_session()
    {
        var fixture = new Fixture(CreateRecord());
        fixture.QueryExecutor
            .QuerySingleOrDefaultAsync<AccessSessionValidationRecord>(
                IdentitySql.FindAccessSessionValidationById,
                Arg.Any<object?>(),
                Arg.Any<CancellationToken>())
            .Returns<AccessSessionValidationRecord?>(_ =>
                throw new InvalidOperationException("Simulated session state outage."));

        await Assert.ThrowsExactlyAsync<ServiceDependencyUnavailableException>(
            () => fixture.Validator.IsValidAsync(CreatePrincipal()));
    }

    [TestMethod]
    public async Task Database_outage_fails_closed_for_oidc_access_token()
    {
        var queryExecutor = Substitute.For<IQueryExecutor>();
        queryExecutor
            .QuerySingleOrDefaultAsync<IdentityOidcApplicationSessionValidationRecord>(
                IdentityOidcSessionSql.FindApplicationSessionValidationById,
                Arg.Any<object?>(),
                Arg.Any<CancellationToken>())
            .Returns<IdentityOidcApplicationSessionValidationRecord?>(_ =>
                throw new InvalidOperationException("Simulated session state outage."));
        var oidcValidator = new IdentityOidcAccessSessionValidator(
            queryExecutor,
            new FixedClock(),
            new Full.NET.Abstractions.Tenancy.CurrentTenantAccessor(),
            Options.Create(new IdentityOidcOptions
            {
                Enable = true,
                Issuer = "https://localhost/identity",
            }),
            Options.Create(new IdentityOptions { Audience = "Full.NET.Api" }));
        var validator = new AccessSessionValidator(
            queryExecutor,
            new FixedClock(),
            oidcValidator,
            Options.Create(new IdentityOidcOptions
            {
                Enable = true,
                Issuer = "https://localhost/identity",
            }));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(JwtRegisteredClaimNames.Sub, UserId.ToString("D")),
            new Claim(JwtRegisteredClaimNames.Iss, "https://localhost/identity"),
            new Claim(JwtRegisteredClaimNames.Aud, "Full.NET.Api"),
            new Claim(FullNetIdentityClaimTypes.ApplicationSessionId, SessionId.ToString("D")),
            new Claim(FullNetIdentityClaimTypes.TokenUse, IdentityOidcPrincipalFactory.TokenUseAccess),
            new Claim(IdentityClaimTypes.ActorScope, "host"),
            new Claim(IdentityClaimTypes.Scope, "host"),
        ],
        "unit-test"));

        await Assert.ThrowsExactlyAsync<ServiceDependencyUnavailableException>(
            () => validator.IsValidAsync(principal));
    }

    [TestMethod]
    public async Task Missing_or_malformed_identity_claims_are_rejected_without_querying_database()
    {
        var fixture = new Fixture(CreateRecord());
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(JwtRegisteredClaimNames.Sub, "not-a-guid")],
            "unit-test"));

        var accepted = await fixture.Validator.IsValidAsync(principal);

        Assert.IsFalse(accepted);
        await fixture.QueryExecutor.DidNotReceiveWithAnyArgs()
            .QuerySingleOrDefaultAsync<AccessSessionValidationRecord>(
                default!,
                default,
                default);
    }

    [TestMethod]
    public async Task Same_http_request_reuses_completed_session_validation()
    {
        var fixture = new Fixture(CreateRecord(), withRequestMemo: true);

        Assert.IsTrue(await fixture.Validator.IsValidAsync(CreatePrincipal()));
        Assert.IsTrue(await fixture.Validator.IsValidAsync(CreatePrincipal()));

        await fixture.QueryExecutor.Received(1).QuerySingleOrDefaultAsync<AccessSessionValidationRecord>(
            IdentitySql.FindAccessSessionValidationById,
            Arg.Any<object?>(),
            Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Current_user_profile_is_bound_to_the_validated_identity_and_request()
    {
        var fixture = new Fixture(CreateRecord(), withRequestMemo: true);
        var record = new CurrentUserAccessSessionRecord
        {
            UserId = UserId,
            ExpiresAtUtc = Now.AddHours(1),
            ScopeKey = "host",
            IsActive = true,
            SecurityStamp = "stamp",
            Username = "profile-user",
            DisplayName = "Profile User",
            PreferredLocale = "zh-CN",
            ProfileVersion = 3,
            MustChangePassword = true,
            PasswordChangedAtUtc = Now,
        };
        fixture.QueryExecutor.QuerySingleOrDefaultAsync<CurrentUserAccessSessionRecord>(
                IdentitySql.FindCurrentUserAccessSessionById,
                Arg.Any<object?>(),
                Arg.Any<CancellationToken>())
            .Returns(record);

        Assert.IsTrue(await fixture.Validator.IsValidAsync(CreatePrincipal(), includeProfile: true));
        var profile = fixture.Validator.GetValidatedProfile(UserId, SessionId, "host");
        Assert.IsNotNull(profile);
        Assert.AreEqual("profile-user", profile.Username);
        Assert.AreEqual("zh-CN", profile.PreferredLocale);
        Assert.AreEqual(3, profile.ProfileVersion);
        Assert.IsTrue(profile.MustChangePassword);
        Assert.IsNull(fixture.Validator.GetValidatedProfile(Guid.Empty, SessionId, "host"));
        Assert.IsNull(fixture.Validator.GetValidatedProfile(UserId, Guid.Empty, "host"));
        Assert.IsNull(fixture.Validator.GetValidatedProfile(UserId, SessionId, "other"));

        fixture.StartNewRequest();
        record.RevokedAtUtc = Now;
        Assert.IsFalse(await fixture.Validator.IsValidAsync(CreatePrincipal(), includeProfile: true));
        Assert.IsNull(fixture.Validator.GetValidatedProfile(UserId, SessionId, "host"));
        await fixture.QueryExecutor.Received(2).QuerySingleOrDefaultAsync<CurrentUserAccessSessionRecord>(
            IdentitySql.FindCurrentUserAccessSessionById,
            Arg.Any<object?>(),
            Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Missing_http_context_revalidates_session_on_each_call()
    {
        var fixture = new Fixture(CreateRecord(), withRequestMemo: true, attachHttpContext: false);

        Assert.IsTrue(await fixture.Validator.IsValidAsync(CreatePrincipal()));
        Assert.IsTrue(await fixture.Validator.IsValidAsync(CreatePrincipal()));

        await fixture.QueryExecutor.Received(2).QuerySingleOrDefaultAsync<AccessSessionValidationRecord>(
            IdentitySql.FindAccessSessionValidationById,
            Arg.Any<object?>(),
            Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Capacity_failure_is_not_stored_in_request_memo()
    {
        var fixture = new Fixture(CreateRecord(), withRequestMemo: true);
        var failure = new ServiceCapacityExceededException(
            ServiceCapacityFailureKind.Rejected,
            TimeSpan.FromMilliseconds(250));
        fixture.QueryExecutor
            .QuerySingleOrDefaultAsync<AccessSessionValidationRecord>(
                IdentitySql.FindAccessSessionValidationById,
                Arg.Any<object?>(),
                Arg.Any<CancellationToken>())
            .Returns<AccessSessionValidationRecord?>(_ => throw failure);

        var first = await Assert.ThrowsExactlyAsync<ServiceCapacityExceededException>(
            () => fixture.Validator.IsValidAsync(CreatePrincipal()));
        var second = await Assert.ThrowsExactlyAsync<ServiceCapacityExceededException>(
            () => fixture.Validator.IsValidAsync(CreatePrincipal()));

        Assert.AreSame(failure, first);
        Assert.AreSame(failure, second);
        await fixture.QueryExecutor.Received(2).QuerySingleOrDefaultAsync<AccessSessionValidationRecord>(
            IdentitySql.FindAccessSessionValidationById,
            Arg.Any<object?>(),
            Arg.Any<CancellationToken>());
    }

    private static ClaimsPrincipal CreatePrincipal(
        Guid? activeTenantId = null,
        string actorScope = "host")
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, UserId.ToString("D")),
            new(IdentityClaimTypes.SessionId, SessionId.ToString("D")),
            new(IdentityClaimTypes.ActorScope, actorScope),
            new(
                IdentityClaimTypes.Scope,
                activeTenantId.HasValue
                    ? $"tenant:{activeTenantId.Value:N}"
                    : "host"),
            new(IdentityClaimTypes.SecurityStamp, "stamp"),
        };
        if (activeTenantId.HasValue)
        {
            claims.Add(new Claim(
                IdentityClaimTypes.TenantId,
                activeTenantId.Value.ToString("D")));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "unit-test"));
    }

    private static AccessSessionValidationRecord CreateRecord(
        string securityStamp = "stamp",
        string scopeKey = "host",
        Guid? activeTenantId = null) => new()
    {
        UserId = UserId,
        ExpiresAtUtc = Now.AddHours(1),
        ActiveTenantId = activeTenantId,
        ScopeKey = scopeKey,
        IsActive = true,
        SecurityStamp = securityStamp,
    };

    private sealed class Fixture
    {
        private readonly HttpContextAccessor _httpContextAccessor = new();

        public Fixture(
            AccessSessionValidationRecord record,
            bool withRequestMemo = false,
            bool attachHttpContext = true)
        {
            QueryExecutor = Substitute.For<IQueryExecutor>();
            QueryExecutor.QuerySingleOrDefaultAsync<AccessSessionValidationRecord>(
                    IdentitySql.FindAccessSessionValidationById,
                    Arg.Any<object?>(),
                    Arg.Any<CancellationToken>())
                .Returns(record);
            HttpRequestAuthorityMemo? memo = null;
            if (withRequestMemo)
            {
                _httpContextAccessor.HttpContext = attachHttpContext ? new DefaultHttpContext() : null;
                memo = new HttpRequestAuthorityMemo(_httpContextAccessor);
            }

            var oidcValidator = new IdentityOidcAccessSessionValidator(
                QueryExecutor,
                new FixedClock(),
                new Full.NET.Abstractions.Tenancy.CurrentTenantAccessor(),
                Options.Create(new IdentityOidcOptions()),
                Options.Create(new IdentityOptions()),
                memo);
            Validator = new AccessSessionValidator(
                QueryExecutor,
                new FixedClock(),
                oidcValidator,
                Options.Create(new IdentityOidcOptions()),
                memo);
        }

        public IQueryExecutor QueryExecutor { get; }

        public AccessSessionValidator Validator { get; }

        public void StartNewRequest() => _httpContextAccessor.HttpContext = new DefaultHttpContext();
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }
}
