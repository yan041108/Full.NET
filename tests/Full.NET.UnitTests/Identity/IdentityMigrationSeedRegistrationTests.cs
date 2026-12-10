using Full.NET.Modules.Identity;
using Full.NET.Composition;
using Full.NET.Hosting.Migrator;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Seeding.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.UnitTests.Identity;

[TestClass]
public sealed class IdentityMigrationSeedRegistrationTests
{
    [TestMethod]
    public async Task Migrator_resolves_tenant_provisioning_and_seed_graph_without_HTTP_services()
    {
        var builder = FullNetMigratorHost.CreateBuilder(["--environment", "Testing"]);
        builder.Configuration["Database:Provider"] = "MySql";
        builder.Configuration["Database:ConnectionString"] = "Server=localhost;Database=fullnet_registration_test;User ID=fixture;Password=fixture";
        builder.Services.AddFullNetApplicationModules(builder.Configuration, FullNetHostProfile.Migrator);
        using var host = builder.Build();
        await using var scope = host.Services.CreateAsyncScope();
        // 只解析真实依赖图，不启动宿主、不连接数据库或执行种子。
        Assert.IsNotNull(scope.ServiceProvider.GetRequiredService<ITenantProvisioningService>());
        Assert.IsNotNull(scope.ServiceProvider.GetRequiredService<ISeedOrchestrator>());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Oidc_seed_follows_enablement_and_is_registered_once(bool enabled)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["Identity:Oidc:Enable"] = enabled.ToString() }).Build();
        var services = new ServiceCollection(); var module = new IdentityModule();
        module.AddMigrationServices(services, configuration);
        module.AddMigrationServices(services, configuration);
        var seeds = services.Where(descriptor => descriptor.ServiceType == typeof(IDataSeedContributor)).ToArray();
        Assert.AreEqual(enabled ? 1 : 0, seeds.Count(descriptor => descriptor.ImplementationType?.Name == "IdentityOidcClientSeedContributor"));
        Assert.AreEqual(1, seeds.Count(descriptor => descriptor.ImplementationType?.Name == "HostAdministratorSeedContributor"));
        Assert.IsTrue(seeds.All(descriptor => descriptor.Lifetime == ServiceLifetime.Scoped));
    }
}
