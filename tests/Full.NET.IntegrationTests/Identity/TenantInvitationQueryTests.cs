using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageMyTenantInvitations;
using Full.NET.Modules.Identity.Features.ManageTenantMembers;
using Full.NET.Modules.Identity.Features.ManageTenantMembers.Persistence;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Tenancy.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Identity;

[TestClass]
[DoNotParallelize]
public sealed class TenantInvitationQueryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Membership_and_invitation_pages_respect_scope_and_expiry(DatabaseProvider provider)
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
        var scenario = new TenantInvitationQueryScenario();
        await using (var seed = factory.Services.CreateAsyncScope())
        {
            await scenario.SeedAsync(seed.ServiceProvider, token);
        }

        await using var scope = factory.Services.CreateAsyncScope();
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}

/// <summary>六库共用同一组用户、成员、邀请及固定时刻，覆盖管理视图和受邀人视图的不同边界。</summary>
internal sealed class TenantInvitationQueryScenario : IClock
{
    public DateTimeOffset UtcNow { get; } = new(2026, 12, 30, 1, 0, 0, TimeSpan.Zero);
    private readonly TenantContext _first = new(Guid.CreateVersion7(), "invite-a", "租户甲");
    private readonly TenantContext _second = new(Guid.CreateVersion7(), "invite-b", "租户乙");
    private readonly Guid _user = Guid.CreateVersion7();
    private readonly Guid _other = Guid.CreateVersion7();
    private readonly Guid _member = Guid.CreateVersion7();
    private readonly Guid _pendingMember = Guid.CreateVersion7();
    private readonly Guid _invitation = Guid.CreateVersion7();
    private readonly Guid _accepted = Guid.CreateVersion7();
    private readonly Guid _revoked = Guid.CreateVersion7();

    internal async Task SeedAsync(IServiceProvider services, CancellationToken token)
    {
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        context.SetHost();
        var commands = services.GetRequiredService<ICommandExecutor>();
        var inactive = new TenantContext(Guid.CreateVersion7(), "invite-c", "停用租户");
        foreach (var tenant in new[] { _first, _second, inactive })
        {
            await commands.ExecuteAsync(TenantSql.Insert, new
            {
                tenant.Id, tenant.Identifier, tenant.Name, Domain = tenant.Identifier + ".localhost",
                IsActive = tenant != inactive, CreatedAtUtc = UtcNow.AddDays(-2), Version = 1,
                DefaultLocale = "zh-CN", TenantPackageId = (Guid?)null, LifecycleStatus = "Active",
                ProvisioningStatus = "Completed", ProvisioningStep = (string?)null,
            }, token);
        }
        foreach (var (id, username) in new[] { (_user, "invite-target"), (_other, "invite-other") })
        {
            await commands.ExecuteAsync(IdentitySql.InsertUser, new IdentityUserRecord(
                id, null, "host", username, username.ToUpperInvariant(), username, "unused", true, 0, null,
                Guid.NewGuid().ToString("N"), UtcNow.AddDays(-2), null, 1), token);
        }

        Task<int> MemberAsync(Guid id, Guid userId, string status, int age) =>
            commands.ExecuteAsync(TenantMembershipSql.InsertMember, new
            {
                Id = id, UserId = userId, MemberRole = TenantMemberRoles.Member, Status = status,
                CreatedAtUtc = UtcNow.AddHours(-age), UpdatedAtUtc = UtcNow, Version = 3,
            }, token);
        Task<int> InviteAsync(Guid id, Guid? target, string status, int age, int expiresIn) =>
            commands.ExecuteAsync(TenantMembershipSql.InsertInvitation, new
            {
                Id = id, TargetEmail = "same@example.test", TargetUserId = target, InvitedByUserId = _other,
                MemberRole = TenantMemberRoles.Member, TokenHash = id.ToString("N"), Status = status,
                ExpiresAtUtc = UtcNow.AddMinutes(expiresIn), CreatedAtUtc = UtcNow.AddMinutes(-age),
                UpdatedAtUtc = UtcNow, Version = 2,
            }, token);

        context.SetTenant(_first);
        await MemberAsync(_member, _user, TenantMemberStatuses.Active, 2);
        await MemberAsync(Guid.CreateVersion7(), _other, TenantMemberStatuses.Suspended, 1);
        // 相同邮箱下的其他用户、未绑定记录、到期临界点及已激活的接受记录均不得出现在本人列表。
        await InviteAsync(_invitation, _user, TenantInvitationStatuses.Pending, 2, 1);
        await InviteAsync(_revoked, _user, TenantInvitationStatuses.Revoked, 3, 5);
        await InviteAsync(Guid.CreateVersion7(), null, TenantInvitationStatuses.Pending, 4, 5);
        await InviteAsync(Guid.CreateVersion7(), _other, TenantInvitationStatuses.Pending, 5, 5);
        await InviteAsync(Guid.CreateVersion7(), _user, TenantInvitationStatuses.Pending, 6, 0);
        await InviteAsync(Guid.CreateVersion7(), _user, TenantInvitationStatuses.Accepted, 7, 5);

        context.SetTenant(_second);
        await MemberAsync(_pendingMember, _user, TenantMemberStatuses.Pending, 1);
        await InviteAsync(_accepted, _user, TenantInvitationStatuses.Accepted, 1, 0);

        context.SetTenant(inactive);
        await InviteAsync(Guid.CreateVersion7(), _user, TenantInvitationStatuses.Pending, 8, 5);
    }

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        context.SetHost();
        var management = services.GetRequiredService<TenantMembershipQueryService>();
        await Assert.ThrowsExactlyAsync<TenantContextMissingException>(() => management.ListMembersAsync(1, 10, null, token));
        await Assert.ThrowsExactlyAsync<TenantContextMissingException>(() => management.ListInvitationsAsync(1, 10, null, token));

        var mine = new MyTenantInvitationQueryService(services.GetRequiredService<IQueryExecutor>(),
            services.GetRequiredService<IActiveTenantContextResolver>(), this, services.GetRequiredService<IOptions<DatabaseOptions>>());
        var page = Read(await mine.ListPendingAsync(_user, token));
        CollectionAssert.AreEqual(new[] { _accepted, _invitation }, page.Items.Select(row => row.Id).ToArray());
        Assert.AreEqual(_second.Name, page.Items[0].TenantName);
        Assert.AreEqual(TenantInvitationStatuses.Accepted, page.Items[0].Status);
        Assert.AreEqual(_invitation, Read(await mine.ListPendingAsync(_user, token, 2, 1)).Items.Single().Id);
        Assert.IsEmpty(Read(await mine.ListPendingAsync(_user, token, int.MaxValue, 100)).Items);
        Assert.IsEmpty(Read(await mine.ListPendingAsync(Guid.CreateVersion7(), token)).Items);

        context.SetTenant(_first);
        var members = Read(await management.ListMembersAsync(2, 1, " ", token));
        Assert.AreEqual(2L, members.Total);
        Assert.AreEqual(_member, members.Items.Single().Id);
        Assert.AreEqual(3, members.Items.Single().Version);
        var active = Read(await management.ListMembersAsync(0, 101, " Active ", token));
        Assert.AreEqual(1L, active.Total);
        Assert.AreEqual(1, active.Page);
        Assert.AreEqual(100, active.PageSize);
        Assert.AreEqual("invite-target", active.Items.Single().Username);
        Assert.AreEqual(_member, Read(await management.GetCurrentMemberAsync(_user, token)).Id);
        Assert.AreEqual(IdentityErrorCodes.TenantMemberNotFound, (await management.GetMemberByIdAsync(_pendingMember, token)).Error?.Code);
        Assert.IsEmpty(Read(await management.ListMembersAsync(int.MaxValue, 100, null, token)).Items);

        var invitations = Read(await management.ListInvitationsAsync(2, 1, null, token));
        Assert.AreEqual(6L, invitations.Total);
        Assert.AreEqual(_revoked, invitations.Items.Single().Id);
        var pending = Read(await management.ListInvitationsAsync(1, 10, " Pending ", token));
        Assert.AreEqual(4L, pending.Total);
        Assert.AreEqual(_invitation, pending.Items[0].Id);
        Assert.IsNull(pending.Items[1].TargetUserId);
        Assert.AreEqual(_user, Read(await management.GetInvitationByIdAsync(_invitation, token)).TargetUserId);
        Assert.AreEqual(IdentityErrorCodes.TenantInvitationNotFound, (await management.GetInvitationByIdAsync(_accepted, token)).Error?.Code);
        Assert.IsEmpty(Read(await management.ListInvitationsAsync(int.MaxValue, 100, null, token)).Items);

        context.SetTenant(_second);
        Assert.AreEqual(_pendingMember, Read(await management.ListMembersAsync(1, 10, null, token)).Items.Single().Id);
        Assert.AreEqual(_accepted, Read(await management.ListInvitationsAsync(1, 10, null, token)).Items.Single().Id);
    }

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }
}
