using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class SettingsAccessPolicyTests
{
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void Family_data_reset_requires_debug_build_and_owner(
        bool isDebugBuild,
        bool isOwner,
        bool expected)
    {
        Assert.Equal(expected, SettingsAccessPolicy.CanResetFamilyData(isDebugBuild, isOwner));
    }
}
