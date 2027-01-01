using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageMyTenantInvitations;
using Full.NET.Modules.Identity.Features.ManageTenantMembers;
using Full.NET.Modules.Identity.Features.ManageTenantMembers.Persistence;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Full.NET.UnitTests.Identity;

[TestClass]
public sealed class TenantInvitationQueryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.TiDb)]
    [DataRow(DatabaseProvider.OceanBase)]
    public async Task Invitee_resolves_only_distinct_page_tenants_and_rechecks_activity(DatabaseProvider provider)
    {
        var query = Substitute.For<IQueryExecutor>();
        var resolver = Substitute.For<IActiveTenantContextResolver>();
        var clock = Substitute.For<IClock>();
        var now = DateTimeOffset.UtcNow;
        clock.UtcNow.Returns(now);
        var user = Guid.CreateVersion7();
        var tenant = new TenantContext(Guid.CreateVersion7(), "active", "活动租户");
        var inactive = Guid.CreateVersion7();
        TenantInvitationRecord Invite(Guid tenantId) => new(Guid.CreateVersion7(), tenantId, "invite@example.test",
            user, Guid.CreateVersion7(), TenantMemberRoles.Member, "unused", TenantInvitationStatuses.Pending,
            now.AddHours(1), now, now, 1);
        var rows = new[] { Invite(tenant.Id), Invite(inactive), Invite(tenant.Id) };
        query.QuerySingleOrDefaultAsync<long>(TenantMembershipSql.CountPendingInvitationsForInvitee,
            Arg.Any<object?>(), Arg.Any<CancellationToken>()).Returns(3L);
        query.QueryAsync<TenantInvitationRecord>(TenantMembershipSql.ListPendingInvitationsPageMySql,
            Arg.Any<object?>(), Arg.Any<CancellationToken>()).Returns(rows);
        IReadOnlyDictionary<Guid, TenantContext> active = new Dictionary<Guid, TenantContext> { [tenant.Id] = tenant };
        IReadOnlyDictionary<Guid, TenantContext> none = new Dictionary<Guid, TenantContext>();
        resolver.ResolveActiveByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(active, none);
        var service = new MyTenantInvitationQueryService(query, resolver, clock,
            Options.Create(new DatabaseOptions { Provider = provider }));

        var result = await service.ListPendingAsync(user);
        Assert.IsNotNull(result.Value);
        CollectionAssert.AreEqual(new[] { rows[0].Id, rows[2].Id }, result.Value.Items.Select(x => x.Id).ToArray());
        var afterSuspension = await service.ListPendingAsync(user);
        Assert.IsNotNull(afterSuspension.Value);
        Assert.IsEmpty(afterSuspension.Value.Items);
        await resolver.Received(2).ResolveActiveByIdsAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids != null && ids.Count == 2 && ids.Contains(tenant.Id) && ids.Contains(inactive)),
            Arg.Any<CancellationToken>());
        await resolver.DidNotReceiveWithAnyArgs().ResolveActiveByIdAsync(default, default);
    }
}
