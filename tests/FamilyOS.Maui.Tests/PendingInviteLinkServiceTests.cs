using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class PendingInviteLinkServiceTests
{
    [Fact]
    public void Captures_valid_invite_link_and_normalizes_code()
    {
        var service = new PendingInviteLinkService();

        var captured = service.Capture(new Uri("familyos://invite/abcdefgh"));

        Assert.True(captured);
        Assert.Equal("ABCDEFGH", service.PendingInviteCode);
    }

    [Theory]
    [InlineData("familyos://auth")]
    [InlineData("familyos://other/ABCDEFGH")]
    [InlineData("https://invite/ABCDEFGH")]
    [InlineData("familyos://invite/ABC")]
    [InlineData("familyos://invite/ABCDEFGH/extra")]
    [InlineData("familyos://invite/ABCDEFGH?redirect=https://example.test")]
    [InlineData("familyos://invite/ABCDEFGH#fragment")]
    [InlineData("familyos://invite/ABCD0FGH")]
    [InlineData("familyos://invite//ABCDEFGH")]
    [InlineData("familyos://invite/%2FABCDEFGH")]
    [InlineData("familyos://user@invite/ABCDEFGH")]
    public void Rejects_unrecognized_or_malformed_links(string value)
    {
        var service = new PendingInviteLinkService();

        Assert.False(service.Capture(new Uri(value)));
        Assert.Null(service.PendingInviteCode);
    }

    [Fact]
    public void Invalid_link_does_not_overwrite_a_previously_captured_invite()
    {
        var service = new PendingInviteLinkService();
        Assert.True(service.Capture(new Uri("familyos://invite/ABCDEFGH")));

        Assert.False(service.Capture(new Uri("familyos://auth")));

        Assert.Equal("ABCDEFGH", service.PendingInviteCode);
    }

    [Fact]
    public void Clear_removes_pending_invite_after_successful_acceptance()
    {
        var service = new PendingInviteLinkService();
        Assert.True(service.Capture(new Uri("familyos://invite/ABCDEFGH")));

        service.Clear();

        Assert.Null(service.PendingInviteCode);
    }
}
