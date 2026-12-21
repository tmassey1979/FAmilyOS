using FamilyOS.Api.Security;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FamilyOS.Api.Tests.Security;

public sealed class FamilyResetPolicyTests
{
    private static IConfiguration Config(string? value) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [FamilyResetPolicy.EnabledSetting] = value })
            .Build();

    [Theory]
    [InlineData("Production", null, false)]
    [InlineData("Production", "true", false)]
    [InlineData("production", "TRUE", false)]
    [InlineData("Development", null, true)]
    [InlineData("Development", "false", false)]
    [InlineData("Staging", null, false)]
    [InlineData("Staging", "true", true)]
    [InlineData("Testing", "", false)]
    [InlineData("Testing", "true", true)]
    [InlineData(null, null, false)]
    public void Reset_is_never_available_in_production_and_opt_in_elsewhere(string? environment, string? setting, bool expected)
    {
        Assert.Equal(expected, FamilyResetPolicy.IsEnabled(environment, Config(setting)));
    }

    [Fact]
    public void Invalid_setting_fails_loudly()
    {
        Assert.Throws<InvalidOperationException>(() => FamilyResetPolicy.IsEnabled("Staging", Config("yes")));
    }
}
