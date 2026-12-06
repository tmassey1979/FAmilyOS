using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class StartupPermissionRequestPolicyTests
{
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    public void ShouldRequest_OnlyWhenNotGrantedAndNeverPrompted(
        bool isGranted,
        bool hasPromptedBefore,
        bool expected)
    {
        Assert.Equal(
            expected,
            StartupPermissionRequestPolicy.ShouldRequest(isGranted, hasPromptedBefore));
    }
}
