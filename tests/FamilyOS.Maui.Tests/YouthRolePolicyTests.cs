using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class YouthRolePolicyTests
{
    [Theory]
    [InlineData("Child")]
    [InlineData("child")]
    [InlineData(" Teen ")]
    [InlineData("TEEN")]
    public void ChildAndTeenRolesAreYouth(string role)
    {
        Assert.True(YouthRolePolicy.IsYouthRole(role));
        Assert.False(YouthRolePolicy.CanManageHouseholdTasks(role));
    }

    [Theory]
    [InlineData("Adult")]
    [InlineData("Parent")]
    [InlineData("Guardian")]
    public void AdultRolesCanManageHouseholdTasks(string role)
    {
        Assert.False(YouthRolePolicy.IsYouthRole(role));
        Assert.True(YouthRolePolicy.CanManageHouseholdTasks(role));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MissingRoleFailsClosed(string? role)
    {
        Assert.False(YouthRolePolicy.IsYouthRole(role));
        Assert.False(YouthRolePolicy.CanManageHouseholdTasks(role));
    }
}
