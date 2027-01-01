using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Dapper;
using Full.NET.Data.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Full.NET.UnitTests.Data;

[TestClass]
public sealed class DapperServiceRegistrationTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.TiDb)]
    [DataRow(DatabaseProvider.OceanBase)]
    public void Distributed_database_rejects_shadow_capture_even_without_worker(DatabaseProvider provider)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = provider.ToString(),
            ["Database:ConnectionString"] = "Server=localhost;Database=fullnet",
            ["Database:MySqlGuidStorageMode"] = "Binary16",
            ["Messaging:ShadowCapture:Enabled"] = "true",
            ["Messaging:ShadowCapture:EventType"] = "fullnet.organization.unit.changed",
        }).Build();
        using var services = new ServiceCollection()
            .AddFullNetDapper(configuration, Environments.Development, migrationHost: true).BuildServiceProvider();
        var error = Assert.ThrowsExactly<OptionsValidationException>(() =>
            services.GetRequiredService<IOptions<Full.NET.Messaging.Abstractions.ShadowCaptureOptions>>().Value);
        StringAssert.Contains(error.Message, "Messaging:ShadowCapture:Enabled");
    }

    [TestMethod]
    [DataRow(DatabaseProvider.TiDb)]
    [DataRow(DatabaseProvider.OceanBase)]
    public void Distributed_pool_cannot_disable_session_reset(DatabaseProvider provider)
    {
        var options = Options.Create(new DatabaseOptions
        {
            Provider = provider,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
            ConnectionString = "Server=localhost;Database=fullnet;Pooling=true;Connection Reset=false",
        });
        Assert.ThrowsExactly<InvalidOperationException>(() => new DbConnectionFactory(options));
    }

    [TestMethod]
    [DataRow(DatabaseProvider.TiDb)]
    [DataRow(DatabaseProvider.OceanBase)]
    public void Distributed_providers_require_migration_host_and_binary_uuid(DatabaseProvider provider)
    {
        DatabaseOptions Resolve(bool migrationHost, string mode)
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = provider.ToString(),
                ["Database:ConnectionString"] = "Server=localhost;Database=fullnet",
                ["Database:MySqlGuidStorageMode"] = mode,
            }).Build();
            using var services = new ServiceCollection()
                .AddFullNetDapper(configuration, Environments.Development, migrationHost).BuildServiceProvider();
            return services.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        }

        Assert.ThrowsExactly<OptionsValidationException>(() => Resolve(false, "Binary16"));
        Assert.ThrowsExactly<OptionsValidationException>(() => Resolve(true, "LegacyChar36"));
        Assert.AreEqual(provider, Resolve(true, "Binary16").Provider);
    }

    [TestMethod]
    public void AddFullNetDapper_RegistersOutboxIdAndClockWithoutBusinessModules()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "SqlServer",
                ["Database:ConnectionString"] = "Server=localhost;Database=fullnet",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddFullNetDapper(configuration, Environments.Development);

        using var provider = services.BuildServiceProvider();
        Assert.IsInstanceOfType<GuidV7IdGenerator>(provider.GetRequiredService<IIdGenerator>());
        Assert.IsInstanceOfType<SystemClock>(provider.GetRequiredService<IClock>());
    }
}
