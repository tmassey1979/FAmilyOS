using FamilyOS.Api.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace FamilyOS.Api.Tests.Configuration;

public sealed class DevelopmentAuthenticationPolicyTests
{
    [Fact]
    public void Production_cannot_enable_dev_bypass_even_when_configuration_is_true()
    {
        var environment = CreateEnvironment(Environments.Production);
        var configuration = CreateConfiguration(("Auth:UseDevBypass", "true"));

        Assert.False(DevelopmentAuthenticationPolicy.IsEnabled(environment, configuration));
    }

    [Fact]
    public void Development_enables_dev_bypass_by_default()
    {
        var environment = CreateEnvironment(Environments.Development);
        var configuration = CreateConfiguration();

        Assert.True(DevelopmentAuthenticationPolicy.IsEnabled(environment, configuration));
    }

    [Fact]
    public void Development_can_explicitly_disable_dev_bypass()
    {
        var environment = CreateEnvironment(Environments.Development);
        var configuration = CreateConfiguration(("Auth:UseDevBypass", "false"));

        Assert.False(DevelopmentAuthenticationPolicy.IsEnabled(environment, configuration));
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
