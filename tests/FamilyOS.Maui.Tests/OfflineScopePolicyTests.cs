using Xunit;
using FamilyOS.Maui.Services.Offline;

namespace FamilyOS.Maui.Tests;

public sealed class OfflineScopePolicyTests
{
    [Fact]
    public void CreateKey_IsDeterministic_ForSameAccountAndHousehold()
    {
        var userId = Guid.NewGuid();
        var familyId = Guid.NewGuid();

        var first = OfflineScopePolicy.CreateKey(userId, familyId);
        var second = OfflineScopePolicy.CreateKey(userId, familyId);

        Assert.Equal(first, second);
        Assert.True(OfflineScopePolicy.IsValidKey(first));
    }

    [Fact]
    public void CreateKey_SeparatesDifferentUsersInSameHousehold()
    {
        var familyId = Guid.NewGuid();

        var first = OfflineScopePolicy.CreateKey(Guid.NewGuid(), familyId);
        var second = OfflineScopePolicy.CreateKey(Guid.NewGuid(), familyId);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void CreateKey_SeparatesDifferentHouseholdsForSameUser()
    {
        var userId = Guid.NewGuid();

        var first = OfflineScopePolicy.CreateKey(userId, Guid.NewGuid());
        var second = OfflineScopePolicy.CreateKey(userId, Guid.NewGuid());

        Assert.NotEqual(first, second);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, "00000000-0000-0000-0000-000000000001")]
    [InlineData("00000000-0000-0000-0000-000000000001", null)]
    [InlineData("00000000-0000-0000-0000-000000000000", "00000000-0000-0000-0000-000000000001")]
    [InlineData("00000000-0000-0000-0000-000000000001", "00000000-0000-0000-0000-000000000000")]
    public void CreateKey_RejectsMissingOrEmptyIdentifiers(string? userText, string? familyText)
    {
        Guid? userId = Guid.TryParse(userText, out var user) ? user : null;
        Guid? familyId = Guid.TryParse(familyText, out var family) ? family : null;

        Assert.Throws<ArgumentException>(() => OfflineScopePolicy.CreateKey(userId, familyId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-scope")]
    [InlineData("0123456789abcdef")]
    [InlineData("gggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggg")]
    public void IsValidKey_RejectsMalformedKeys(string? key) =>
        Assert.False(OfflineScopePolicy.IsValidKey(key));
}
