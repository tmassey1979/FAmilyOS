using FamilyOS.Api.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace FamilyOS.Api.Tests.Configuration;

public sealed class DevelopmentSeedPolicyTests
{
    [Fact]
    public void Production_cannot_enable_seed_data_through_configuration()
    {
        var environment = CreateEnvironment(Environments.Production);
        var configuration = CreateConfiguration(("Seed:Enabled", "true"));

        Assert.False(DevelopmentSeedPolicy.IsEnabled(environment, configuration));
    }

    [Fact]
    public void Development_seeding_is_enabled_by_default()
    {
        var environment = CreateEnvironment(Environments.Development);
        var configuration = CreateConfiguration();

        Assert.True(DevelopmentSeedPolicy.IsEnabled(environment, configuration));
    }

    [Fact]
    public void Development_seeding_can_be_disabled_explicitly()
    {
        var environment = CreateEnvironment(Environments.Development);
        var configuration = CreateConfiguration(("Seed:Enabled", "false"));

        Assert.False(DevelopmentSeedPolicy.IsEnabled(environment, configuration));
    }

    private static IConfiguration CreateConfiguration(params (string Key, string Value)[] values)
    {
        var data = values.ToDictionary(pair => pair.Key, pair => (string?)pair.Value);
        return new ConfigurationBuilder().AddInMemoryCollection(data).Build();
    }

    private static IHostEnvironment CreateEnvironment(string name) => new TestHostEnvironment
    {
        EnvironmentName = name,
        ApplicationName = "FamilyOS.Api.Tests",
        ContentRootPath = AppContext.BaseDirectory,
        ContentRootFileProvider = new NullFileProvider()
    };

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = string.Empty;
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
