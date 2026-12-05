using FamilyOS.Api.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace FamilyOS.Api.Tests.Configuration;

public sealed class KeycloakConfigurationTests
{
    [Fact]
    public void Production_requires_an_explicit_authority()
    {
        var environment = CreateEnvironment(Environments.Production);
        var configuration = CreateConfiguration();

        Assert.Throws<InvalidOperationException>(
            () => KeycloakConfiguration.ResolveAuthority(environment, configuration));
    }

    [Fact]
    public void Production_rejects_an_http_authority()
    {
        var environment = CreateEnvironment(Environments.Production);
        var configuration = CreateConfiguration(("Keycloak:Authority", "http://identity.example/realms/familyos"));

        Assert.Throws<InvalidOperationException>(
            () => KeycloakConfiguration.ResolveAuthority(environment, configuration));
    }

    [Fact]
    public void Production_accepts_an_https_authority()
    {
        var environment = CreateEnvironment(Environments.Production);
        var configuration = CreateConfiguration(("Keycloak:Authority", "https://identity.example/realms/familyos/"));

        Assert.Equal(
            "https://identity.example/realms/familyos",
            KeycloakConfiguration.ResolveAuthority(environment, configuration));
    }

    [Fact]
    public void Development_uses_the_local_authority_when_unconfigured()
    {
        var environment = CreateEnvironment(Environments.Development);
        var configuration = CreateConfiguration();

        Assert.Equal(
            "http://localhost:8080/realms/familyos",
            KeycloakConfiguration.ResolveAuthority(environment, configuration));
    }

    [Fact]
    public void Production_rejects_an_http_metadata_address()
    {
        var environment = CreateEnvironment(Environments.Production);
        var configuration = CreateConfiguration(("Keycloak:MetadataAddress", "http://identity.example/realms/familyos/.well-known/openid-configuration"));

        Assert.Throws<InvalidOperationException>(
            () => KeycloakConfiguration.ResolveMetadataAddress(environment, configuration));
    }

    [Fact]
    public void Production_accepts_an_https_metadata_address()
    {
        var environment = CreateEnvironment(Environments.Production);
        const string metadataAddress = "https://identity.example/realms/familyos/.well-known/openid-configuration";
        var configuration = CreateConfiguration(("Keycloak:MetadataAddress", metadataAddress));

        Assert.Equal(metadataAddress, KeycloakConfiguration.ResolveMetadataAddress(environment, configuration));
    }

    [Fact]
    public void Development_allows_an_http_metadata_address()
    {
        var environment = CreateEnvironment(Environments.Development);
        const string metadataAddress = "http://keycloak:8080/realms/familyos/.well-known/openid-configuration";
        var configuration = CreateConfiguration(("Keycloak:MetadataAddress", metadataAddress));

        Assert.Equal(metadataAddress, KeycloakConfiguration.ResolveMetadataAddress(environment, configuration));
    }

    [Fact]
    public void Production_requires_https_metadata()
    {
        Assert.True(KeycloakConfiguration.RequiresHttpsMetadata(CreateEnvironment(Environments.Production)));
        Assert.False(KeycloakConfiguration.RequiresHttpsMetadata(CreateEnvironment(Environments.Development)));
    }

    [Fact]
    public void Production_requires_an_explicit_Keycloak_client_id()
    {
        var environment = CreateEnvironment(Environments.Production);
        var configuration = CreateConfiguration();

        Assert.Throws<InvalidOperationException>(
            () => KeycloakConfiguration.ResolveAudience(environment, configuration));
    }

    [Fact]
    public void Production_resolves_the_configured_Keycloak_client_id()
    {
        var environment = CreateEnvironment(Environments.Production);
        var configuration = CreateConfiguration(("Keycloak:Audience", " familyos-mobile "));

        Assert.Equal("familyos-mobile", KeycloakConfiguration.ResolveAudience(environment, configuration));
    }

    [Fact]
    public void Development_uses_the_familyos_mobile_client_id_when_unconfigured()
    {
        var environment = CreateEnvironment(Environments.Development);
        var configuration = CreateConfiguration();

        Assert.Equal("familyos-mobile", KeycloakConfiguration.ResolveAudience(environment, configuration));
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
