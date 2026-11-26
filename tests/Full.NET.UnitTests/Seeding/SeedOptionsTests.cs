using Full.NET.Seeding.Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Full.NET.UnitTests.Seeding;

/// <summary>单元测试（种子）：Seed Options。</summary>
[TestClass]
public sealed class SeedOptionsTests
{
    [TestMethod]
    public async Task Startup_validation_rejects_an_invalid_default_locale()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{SeedOptions.SectionName}:DefaultLocale"] = "not a locale!",
            })
            .Build();
        using var provider = new ServiceCollection()
            .AddFullNetSeeding(configuration)
            .BuildServiceProvider();

        var exception = await Assert.ThrowsExactlyAsync<OptionsValidationException>(
            () => provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync());

        StringAssert.Contains(exception.Message, SeedErrorCodes.OptionsInvalid);
    }
}
