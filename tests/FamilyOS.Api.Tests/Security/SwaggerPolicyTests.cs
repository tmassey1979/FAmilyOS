using FamilyOS.Api.Security;
using Xunit;

namespace FamilyOS.Api.Tests.Security;

public sealed class SwaggerPolicyTests
{
    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Swagger_is_enabled_by_default_in_all_environments(string environmentName)
    {
        Assert.True(SwaggerPolicy.IsEnabled(null, environmentName));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Explicit_configuration_can_disable_Swagger_in_any_environment(string environmentName)
    {
        Assert.False(SwaggerPolicy.IsEnabled(false, environmentName));
    }

    [Fact]
    public void Explicit_configuration_can_enable_Swagger_in_production()
    {
        Assert.True(SwaggerPolicy.IsEnabled(true, "Production"));
    }
}
