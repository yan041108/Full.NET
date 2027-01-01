using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageTenantMembers.Persistence;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Mall.Features;
using Full.NET.Modules.Mall.Persistence;
using Full.NET.Modules.Mall.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Mall;

[TestClass]
public sealed class PhysicalMallApiTests
{
    [TestMethod]
    public async Task Address_requires_explicit_permission_and_authorized_warehouse()
    {
        await using var api = new FullNetApiFactory(DatabaseProvider.SqlServer, await SharedDatabaseFixture.CreateSqlServerDatabaseAsync());
        await api.InitializeAsync();
        using var operatorClient = api.CreateClientForHost("acme.localhost");
        using var unrelated = api.CreateClientForHost("acme.localhost");
        using var buyer = api.CreateClientForHost("acme.localhost");
        using var anonymous = api.CreateClientForHost("acme.localhost");
        using var host = api.CreateClientForHost("localhost");
        var tenant = await IntegrationTestTenantContextHelper.GetCurrentTenantAsync(operatorClient);
        var config = api.Services.GetRequiredService<IConfiguration>().GetSection("FullNet:Tenancy:Products:0");
        const string product = "physical-api";
        config["TenantId"] = tenant.Id.ToString();
        config["Host"] = "acme.localhost";
        config["Code"] = product;
        config["ClientId"] = "fullnet-admin";
        config["Version"] = "1";
        config["Enabled"] = "true";

        await using var scope = api.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetTenant(new(tenant.Id, "acme", "Acme"));
        var commands = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();
        var now = DateTimeOffset.UtcNow;
        async Task<Guid> SignInAsync(HttpClient client, int index, string permission)
        {
            var identity = await api.CreateHostIdentityAsync("physical-" + Guid.CreateVersion7().ToString("N"),
                [permission, "tenancy.tenants.switch"], password: FullNetApiFactory.TestPassword);
            config[$"Users:{index}"] = identity.UserId.ToString();
            Assert.AreEqual(1, await commands.ExecuteAsync(TenantMembershipSql.InsertMember, IdentitySqlParameters.Create(
                ("Id", Guid.CreateVersion7()), ("UserId", identity.UserId), ("MemberRole", TenantMemberRoles.Member),
                ("Status", TenantMemberStatuses.Active), ("CreatedAtUtc", now), ("UpdatedAtUtc", now), ("Version", 1))));
            var token = await IntegrationTestTenantContextHelper.SwitchToTenantAsync(host, identity.AccessToken, tenant.Id);
            client.DefaultRequestHeaders.Authorization = new("Bearer", token);
            return identity.UserId;
        }

        var warehouseUser = await SignInAsync(operatorClient, 0, "mall.addresses.reveal");
        await SignInAsync(unrelated, 1, "mall.addresses.reveal");
        var orderUser = await SignInAsync(buyer, 2, "mall.orders.read");
        var store = scope.ServiceProvider.GetRequiredService<MallStore>();
        var warehouse = Guid.CreateVersion7();
        var order = Guid.CreateVersion7();
        var address = new DeliveryAddress("CN-SH", "收件人样本", "01201234567", "测试仓库附近样本地址");
        var protector = scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("Full.NET.Mall.PhysicalAddress.v1").CreateProtector(tenant.Id.ToString("N"))
            .CreateProtector(product).CreateProtector(order.ToString("N"));

        // 已扣分原单由独立的四库流程覆盖。这里准备最小持久事实，专门验证实际 HTTP 授权与脱敏。
        await store.WriteAsync(PhysicalSql.AddWarehouse, MallStore.Args(product, ("Id", warehouse), ("Code", "WH-API"),
            ("RegionCode", address.RegionCode), ("OperatorId", warehouseUser)), CancellationToken.None);
        await store.WriteAsync(PhysicalSql.AddOrder, MallStore.Args(product, ("Id", order), ("UserId", orderUser),
            ("RequestId", Guid.CreateVersion7()), ("SkuId", Guid.CreateVersion7()), ("WarehouseId", warehouse),
            ("ProgramId", Guid.CreateVersion7()), ("AdmissionVersion", 1), ("Version", 1), ("Quantity", 1),
            ("UnitPrice", 100L), ("EvidenceId", Guid.CreateVersion7()), ("CreatedAtUtc", now)), CancellationToken.None);
        await store.WriteAsync(PhysicalSql.AddAddress, MallStore.Args(product, ("Id", order),
            ("Ciphertext", protector.Protect(JsonSerializer.Serialize(address, MallJsonContext.Default.DeliveryAddress))),
            ("RetainUntilUtc", now.AddDays(1))), CancellationToken.None);

        var path = $"/api/v1/mall/physical/warehouses/{warehouse}/orders/{order}/address-accesses";
        using var anonymousResponse = await anonymous.PostAsync(path, null);
        Assert.AreEqual(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);
        using var noPermission = await buyer.PostAsync(path, null);
        Assert.AreEqual(HttpStatusCode.Forbidden, noPermission.StatusCode);
        using var unpaid = await operatorClient.PostAsync(path, null);
        Assert.AreEqual(HttpStatusCode.NotFound, unpaid.StatusCode);

        await store.WriteAsync(PhysicalSql.Advance, MallStore.Args(product, ("Id", order), ("Status", "Pending"),
            ("NextStatus", "Ready"), ("SlotId", orderUser)), CancellationToken.None);
        using var otherWarehouse = await unrelated.PostAsync(path, null);
        Assert.AreEqual(HttpStatusCode.NotFound, otherWarehouse.StatusCode);
        Assert.IsFalse((await otherWarehouse.Content.ReadAsStringAsync()).Contains(address.Phone, StringComparison.Ordinal));
        using var authorized = await operatorClient.PostAsync(path, null);
        Assert.AreEqual(HttpStatusCode.OK, authorized.StatusCode);
        Assert.IsTrue(authorized.Headers.CacheControl?.NoStore == true);
        Assert.AreEqual(address, JsonSerializer.Deserialize(await authorized.Content.ReadAsStringAsync(), MallJsonContext.Default.DeliveryAddress));
    }
}
