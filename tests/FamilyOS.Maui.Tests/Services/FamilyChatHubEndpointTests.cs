using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests.Services;

public sealed class FamilyChatHubEndpointTests
{
    [Fact]
    public void Maps_api_base_uri_to_authenticated_chat_hub_route()
    {
        var endpoint = FamilyChatHubEndpoint.Create(new Uri("https://api.example/"));

        Assert.Equal("https://api.example/hubs/chat", endpoint.ToString());
    }

    [Fact]
    public void Preserves_a_configured_api_path_prefix()
    {
        var endpoint = FamilyChatHubEndpoint.Create(new Uri("https://api.example/familyos/"));

        Assert.Equal("https://api.example/familyos/hubs/chat", endpoint.ToString());
    }

    [Fact]
    public void Rejects_relative_api_base_uris()
    {
        Assert.Throws<ArgumentException>(
            () => FamilyChatHubEndpoint.Create(new Uri("api/", UriKind.Relative)));
    }
}
