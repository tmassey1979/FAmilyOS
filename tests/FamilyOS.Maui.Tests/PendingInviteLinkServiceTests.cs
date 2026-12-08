using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class PendingInviteLinkServiceTests
{
    [Fact]
    public void Captures_valid_invite_link_and_normalizes_code()
    {
        var service = new PendingInviteLinkService();

        var captured = service.Capture(new Uri("familyos://invite/abcdefghjklmnpqr"));

        Assert.True(captured);
        Assert.Equal("ABCDEFGHJKLMNPQR", service.PendingInviteCode);
    }

    [Theory]
    [InlineData("familyos://auth")]
    [InlineData("familyos://other/ABCDEFGHJKLMNPQR")]
    [InlineData("https://invite/ABCDEFGHJKLMNPQR")]
    [InlineData("familyos://invite/ABC")]
    [InlineData("familyos://invite/ABCDEFGHJKLMNPQR/extra")]
    [InlineData("familyos://invite/ABCDEFGHJKLMNPQR?redirect=https://example.test")]
    [InlineData("familyos://invite/ABCDEFGHJKLMNPQR#fragment")]
    [InlineData("familyos://invite/ABCDEFGHJKLMNPQ0")]
    [InlineData("familyos://invite//ABCDEFGHJKLMNPQR")]
    [InlineData("familyos://invite/%2FABCDEFGHJKLMNPQR")]
    [InlineData("familyos://user@invite/ABCDEFGHJKLMNPQR")]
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
        Assert.True(service.Capture(new Uri("familyos://invite/ABCDEFGHJKLMNPQR")));

        Assert.False(service.Capture(new Uri("familyos://auth")));

        Assert.Equal("ABCDEFGHJKLMNPQR", service.PendingInviteCode);
    }

    [Fact]
    public void Clear_removes_pending_invite_after_successful_acceptance()
    {
        var service = new PendingInviteLinkService();
        Assert.True(service.Capture(new Uri("familyos://invite/ABCDEFGHJKLMNPQR")));

        service.Clear();

        Assert.Null(service.PendingInviteCode);
    }
}
