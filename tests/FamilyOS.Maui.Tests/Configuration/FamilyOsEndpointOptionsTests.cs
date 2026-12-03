using FamilyOS.Maui.Configuration;
using Xunit;

namespace FamilyOS.Maui.Tests.Configuration;

public sealed class FamilyOsEndpointOptionsTests
{
    [Fact]
    public void Defaults_preserve_the_configured_production_services()
    {
        var options = FamilyOsEndpointOptions.Create(null, null, isReleaseBuild: true);

        Assert.Equal(FamilyOsEndpointOptions.DefaultApiBaseUrl, options.ApiBaseUri.ToString());
        Assert.Equal(FamilyOsEndpointOptions.DefaultKeycloakAuthority, options.KeycloakAuthority);
    }

    [Theory]
    [InlineData("http://localhost:5000/", "https://auth.example/realms/familyos")]
    [InlineData("https://api.example/", "http://localhost:8080/realms/familyos")]
    public void Release_rejects_non_https_or_local_endpoints(string api, string authority)
    {
        Assert.Throws<ArgumentException>(
            () => FamilyOsEndpointOptions.Create(api, authority, isReleaseBuild: true));
    }

    [Fact]
    public void Debug_allows_local_http_endpoints()
    {
        var options = FamilyOsEndpointOptions.Create(
            "http://localhost:5000",
            "http://localhost:8080/realms/familyos",
            isReleaseBuild: false);

        Assert.Equal("http://localhost:5000/", options.ApiBaseUri.ToString());
        Assert.Equal("http://localhost:8080/realms/familyos", options.KeycloakAuthority);
    }

    [Theory]
    [InlineData("https://127.0.0.1/")]
    [InlineData("https://192.168.1.20/")]
    [InlineData("https://api.local/")]
    [InlineData("https://api.internal/")]
    public void Release_rejects_private_or_local_api_hosts(string api)
    {
        Assert.Throws<ArgumentException>(
            () => FamilyOsEndpointOptions.Create(api, "https://auth.example/realms/familyos", isReleaseBuild: true));
    }

    [Fact]
    public void Rejects_endpoint_credentials_and_query_strings()
    {
        Assert.Throws<ArgumentException>(
            () => FamilyOsEndpointOptions.Create(
                "https://user:secret@api.example/",
                "https://auth.example/realms/familyos",
                isReleaseBuild: true));
    }
}
