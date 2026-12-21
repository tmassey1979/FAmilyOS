using FamilyOS.Api.Security;
using Xunit;

namespace FamilyOS.Api.Tests.Security;

public sealed class AvatarAccessPolicyTests
{
    [Theory]
    [InlineData(".jpg", "image/jpeg")]
    [InlineData(".png", "image/png")]
    [InlineData(".webp", "image/webp")]
    [InlineData(".gif", "image/gif")]
    [InlineData(".PNG", "image/png")]
    public void Stored_member_avatar_names_are_accepted(string extension, string expectedType)
    {
        var memberId = Guid.NewGuid();

        Assert.True(AvatarAccessPolicy.TryParse($"{memberId:N}{extension}", out var parsed, out var type));
        Assert.Equal(memberId, parsed);
        Assert.Equal(expectedType, type);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("avatar.png")]
    [InlineData("../secrets.png")]
    [InlineData("00000000000000000000000000000000.png")]
    [InlineData("0f8fad5bd9cb469fa16570867728950e.svg")]
    [InlineData("0f8fad5bd9cb469fa16570867728950e.png.exe")]
    [InlineData("0f8fad5b-d9cb-469f-a165-70867728950e.png")]
    [InlineData("0f8fad5bd9cb469fa16570867728950e")]
    public void Other_names_are_rejected(string? fileName)
    {
        Assert.False(AvatarAccessPolicy.TryParse(fileName, out _, out _));
    }
}
