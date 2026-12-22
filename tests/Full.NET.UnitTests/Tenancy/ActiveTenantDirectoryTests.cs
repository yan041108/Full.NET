using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Directories;
using Full.NET.Modules.Tenancy.Persistence;
using NSubstitute;

namespace Full.NET.UnitTests.Tenancy;

/// <summary>Identity 种子枚举必须走 Tenancy 权威活动目录，不得回退到后台切换排序。</summary>
[TestClass]
public sealed class ActiveTenantDirectoryTests
{
    [TestMethod]
    public async Task List_active_tenants_uses_identity_seed_statement()
    {
        var first = new IdentityActiveTenantDirectoryEntry(Guid.CreateVersion7(), "acme", "Acme");
        var second = new IdentityActiveTenantDirectoryEntry(Guid.CreateVersion7(), "local", "Local");
        var query = Substitute.For<IQueryExecutor>();
        query.QueryAsync<IdentityActiveTenantDirectoryEntry>(
                TenantSql.ListActiveForIdentitySeed,
                null,
                Arg.Any<CancellationToken>())
            .Returns([first, second]);

        var directory = new ActiveTenantDirectory(query);
        var tenants = await directory.ListActiveTenantsAsync();

        Assert.HasCount(2, tenants);
        Assert.AreEqual("acme", tenants[0].Identifier);
        Assert.AreEqual("local", tenants[1].Identifier);
        await query.Received(1).QueryAsync<IdentityActiveTenantDirectoryEntry>(
            TenantSql.ListActiveForIdentitySeed,
            null,
            Arg.Any<CancellationToken>());
    }
}
