using FamilyOS.Api.Security;
using Xunit;

namespace FamilyOS.Api.Tests.Security;

public sealed class SwaggerPolicyTests
{
    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void Swagger_is_enabled_by_default_in_local_environments(string environmentName)
    {
        Assert.True(SwaggerPolicy.IsEnabled(null, environmentName));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Swagger_is_disabled_by_default_outside_local_environments(string environmentName)
    {
        Assert.False(SwaggerPolicy.IsEnabled(null, environmentName));
    }

    [Fact]
    public void Explicit_configuration_can_enable_or_disable_Swagger()
    {
        Assert.True(SwaggerPolicy.IsEnabled(true, "Production"));
        Assert.False(SwaggerPolicy.IsEnabled(false, "Development"));
    }
}
