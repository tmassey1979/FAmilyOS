using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class StartupRouteResolverTests
{
    [Fact]
    public void Missing_session_routes_to_sign_in_even_when_household_flag_is_true()
    {
        var destination = StartupRouteResolver.Resolve(
            hasValidSession: false,
            hasHouseholdContext: true);

        Assert.Equal(StartupDestination.SignIn, destination);
    }

    [Fact]
    public void Valid_session_without_household_routes_to_onboarding()
    {
        var destination = StartupRouteResolver.Resolve(
            hasValidSession: true,
            hasHouseholdContext: false);

        Assert.Equal(StartupDestination.HouseholdOnboarding, destination);
    }

    [Fact]
    public void Valid_session_with_household_routes_to_protected_shell()
    {
        var destination = StartupRouteResolver.Resolve(
            hasValidSession: true,
            hasHouseholdContext: true);

        Assert.Equal(StartupDestination.HouseholdShell, destination);
    }
}
