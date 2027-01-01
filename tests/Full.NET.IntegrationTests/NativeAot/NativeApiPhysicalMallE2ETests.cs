using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageTenantMembers.Persistence;
using Full.NET.Modules.Identity.HostUsers;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Mall;
using Full.NET.Modules.Mall.Features;
using Full.NET.Modules.Mall.Persistence;
using Full.NET.Modules.Points;
using Full.NET.Modules.Points.Features;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features;
using Full.NET.Serialization.MemoryPack;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.NativeAot;

/// <summary>通过实际 Linux 原生 API 下单、查读地址和分批发货，积分扣分由原消息处理器执行。</summary>
[TestClass]
[DoNotParallelize]
public sealed class NativeApiPhysicalMallE2ETests
{
    private const string Product = "native-physical";
    private const string Path = "/api/v1/mall/physical";

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Native_physical_checkout_protects_address_and_replays_shipments(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(9));
        var token = timeout.Token;
        var artifact = NativeApiArtifactLocator.RequireArtifact();
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        await NativeApiDatabaseBootstrap.BootstrapAsync(provider, connection, token);
        Guid user;
        TenantContextSummary tenant;
        await using (var initial = await NativeApiProcessHost.StartAsync(artifact, provider, connection,
            new Dictionary<string, string?>(), NativeAotTestTimeouts.ProcessStartup, token))
        {
            using var setup = initial.CreateClient();
            setup.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                await NativeApiE2EAssertions.LoginAsync(setup, initial.LogFilePath, token));
            user = (await setup.GetFromJsonAsync<CurrentUserResponse>("/api/v1/me", token))!.Id;
            tenant = (await setup.GetFromJsonAsync<TenantContextSummary[]>("/api/v1/tenancy/available", token))!
                .Single(row => row.Identifier == "local");
            await initial.StopGracefullyAsync();
        }

        const string prefix = "FullNet:Tenancy:Products:0:";
        var settings = new Dictionary<string, string?>
        {
            [prefix + "TenantId"] = tenant.Id.ToString("D"), [prefix + "Host"] = "localhost",
            [prefix + "Code"] = Product, [prefix + "ClientId"] = "fullnet-admin",
            [prefix + "Version"] = "1", [prefix + "Enabled"] = "true", [prefix + "Users:0"] = user.ToString("D"),
            [$"FullNet:Mall:PhysicalProducts:{tenant.Id:N}:{Product}:Enabled"] = "true"
        };
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = provider.ToString(), ["Database:ConnectionString"] = connection,
                ["Database:MySqlGuidStorageMode"] = "Binary16"
            }).Build();
        var services = new ServiceCollection().AddLogging().AddSingleton<IConfiguration>(config)
            .AddScoped<CurrentTenantAccessor>()
            .AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenantAccessor>())
            .AddScoped<IProductAdmission, ProductAdmissionDirectory>()
            .AddScoped<ITenantMemberSelectionDirectory, TenantMemberSelectionDirectory>()
            .AddFullNetDapper(config, "Testing");
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddFullNetMemoryPack();
        new PointsModule().AddServices(services, config);
        var mall = new MallModule();
        mall.AddServices(services, config);
        mall.AddBackgroundServices(services, config);
        await using var root = services.BuildServiceProvider();
        await using var owner = root.CreateAsyncScope();
        await using var relay = root.CreateAsyncScope();
        owner.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetTenant(new(tenant.Id, tenant.Identifier, tenant.Name));
        relay.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
        if (await owner.ServiceProvider.GetRequiredService<ITenantMemberSelectionDirectory>().FindActiveTenantMemberAsync(user, token) is null)
        {
            var now = DateTimeOffset.UtcNow;
            Assert.AreEqual(1, await owner.ServiceProvider.GetRequiredService<ICommandExecutor>().ExecuteAsync(
                TenantMembershipSql.InsertMember, IdentitySqlParameters.Create(("Id", Guid.CreateVersion7()), ("UserId", user),
                    ("MemberRole", TenantMemberRoles.Member), ("Status", TenantMemberStatuses.Active),
                    ("CreatedAtUtc", now), ("UpdatedAtUtc", now), ("Version", 1)), token));
        }
        var points = owner.ServiceProvider.GetRequiredService<PointsService>();
        var author = new Access(tenant.Id, Product, 1, Guid.CreateVersion7(), static () => true);
        var reviewer = author with { Actor = Guid.CreateVersion7() };
        var program = (await points.OpenAsync(author, new(Guid.CreateVersion7(), "300", 90), token)).Value!.Id;
        Assert.IsTrue((await points.ChangeAsync(reviewer, program, 1, "Active", token)).IsSuccess);
        var key = Guid.CreateVersion7();
        var grant = (await points.GrantAsync(author, program, new(key, user, "100", "原生商城测试"), token)).Value!.Id;
        Assert.IsTrue((await points.ReviewAsync(reviewer, program, grant, new(key, user, "100", null, true), false, token)).IsSuccess);

        await using var host = await NativeApiProcessHost.StartAsync(artifact, provider, connection, settings,
            NativeAotTestTimeouts.ProcessStartup, token);
        using var client = host.CreateClient();
        var hostToken = await NativeApiE2EAssertions.LoginAsync(client, host.LogFilePath, token);
        var tenantToken = await IntegrationTestTenantContextHelper.SwitchToTenantAsync(client, hostToken, tenant.Id, token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tenantToken);
        var warehouse = await PostAsync<WarehouseRow>("/warehouses", new WarehouseInput("WH-NATIVE", "CN-SH", user));
        var sku = await PostAsync<PhysicalOffer>("/inventory", new PhysicalPublication(Guid.CreateVersion7(),
            warehouse.Id, "原生测试商品", "25", 3, 3));
        var quote = await PostAsync<PhysicalQuote>("/quotes", new PhysicalQuoteInput(sku.Id, 2, warehouse.RegionCode));
        Assert.AreEqual("50", quote.Total);
        var address = new DeliveryAddress(warehouse.RegionCode, "原生测试收件人", "01055779911", "虚构配送地址");
        var checkout = new PhysicalCheckout(quote.RequestId, sku.Id, program, sku.Version, 2, sku.UnitPrice, address);
        var order = await PostAsync<PhysicalOrder>("/orders", checkout);
        Assert.AreEqual(order.Id, (await PostAsync<PhysicalOrder>("/orders", checkout)).Id);
        var warehouseOrder = $"/warehouses/{warehouse.Id}/orders/{order.Id}";
        using (var denied = await client.PostAsync(Path + warehouseOrder + "/address-accesses", null, token))
            Assert.AreEqual(HttpStatusCode.NotFound, denied.StatusCode);

        var queue = relay.ServiceProvider.GetRequiredService<IOutboxStore>();
        var message = (await queue.AcquireAsync(20, TimeSpan.FromMinutes(1), token))
            .Single(item => item.MessageType == PhysicalOrderRequested.Type);
        var orderHandler = owner.ServiceProvider.GetServices<IIntegrationEventHandler>()
            .Single(item => item.EventType == PhysicalOrderRequested.Type);
        await orderHandler.HandleAsync(new(message.Id, message.MessageType, message.SchemaVersion, message.TenantId,
            message.TraceId, message.OccurredAtUtc), message.Payload, token);
        await queue.MarkProcessedAsync(message.Id, message.LockId, token);

        using (var result = await client.PostAsync(Path + warehouseOrder + "/address-accesses", null, token))
        {
            Assert.AreEqual(HttpStatusCode.OK, result.StatusCode);
            Assert.IsTrue(result.Headers.CacheControl?.NoStore == true);
            Assert.AreEqual(address, await result.Content.ReadFromJsonAsync<DeliveryAddress>(token));
        }
        var shipment = new WarehouseShipment(Guid.CreateVersion7(), "CARRIER", "NATIVE-TRACKING", [1]);
        var shipped = await PostAsync<PhysicalShipment>(warehouseOrder + "/shipments", shipment);
        Assert.AreEqual(shipped.Id, (await PostAsync<PhysicalShipment>(warehouseOrder + "/shipments", shipment)).Id);
        var signed = await PostAsync<PhysicalShipment>($"/orders/{order.Id}/shipments/{shipped.Id}/receipts", new { });
        Assert.AreEqual("Delivered", signed.Status);
        var stock = await client.GetFromJsonAsync<PhysicalStockAudit>(Path +
            $"/warehouses/{warehouse.Id}/inventory/{sku.Id}/reconciliation", token);
        Assert.IsNotNull(stock);
        Assert.IsTrue(stock.Balanced);
        Assert.AreEqual(1, stock.Sold);
        Assert.AreEqual(1, stock.Reserved);
        host.AssertNoFatalMarkersInLogs();
        await host.StopGracefullyAsync();

        async Task<T> PostAsync<T>(string route, object input)
        {
            using var response = await client.PostAsJsonAsync(Path + route, input, token);
            await NativeApiE2EAssertions.AssertStatusAsync(response, HttpStatusCode.OK, route,
                nativeLogFilePath: host.LogFilePath);
            return (await response.Content.ReadFromJsonAsync<T>(token))!;
        }
    }
}
