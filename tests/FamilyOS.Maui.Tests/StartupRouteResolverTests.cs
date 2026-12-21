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

    [Fact]
    public void Active_subscriber_with_household_scope_enters_household_not_checkout()
    {
        var route = StartupRouteResolver.ResolveAccountAccess(hasHousehold: true, hasHouseholdScope: true);

        Assert.Equal(AccountAccessRoute.Household, route);
    }

    [Fact]
    public void Household_without_server_confirmed_access_requires_subscription()
    {
        var route = StartupRouteResolver.ResolveAccountAccess(hasHousehold: true, hasHouseholdScope: false);

        Assert.Equal(AccountAccessRoute.SubscriptionRequired, route);
    }

    [Fact]
    public void Account_without_household_chooses_create_or_join()
    {
        var route = StartupRouteResolver.ResolveAccountAccess(hasHousehold: false, hasHouseholdScope: false);

        Assert.Equal(AccountAccessRoute.HouseholdChoice, route);
    }
}
