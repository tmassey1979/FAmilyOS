namespace FamilyOS.Maui.Services;

public enum StartupDestination
{
    SignIn,
    HouseholdOnboarding,
    HouseholdShell
}

/// <summary>Where a signed-in account belongs once <c>/api/me</c> has answered.</summary>
public enum AccountAccessRoute
{
    /// <summary>No household yet: create one or join with an invite.</summary>
    HouseholdChoice,
    /// <summary>A household exists but the server has not confirmed paid access.</summary>
    SubscriptionRequired,
    /// <summary>The server exposed household scope: enter the app.</summary>
    Household
}

public static class StartupRouteResolver
{
    /// <summary>
    /// Routes a signed-in account from the server's answer alone. The API exposes household
    /// scope only after it has confirmed access (a verified core entitlement, or the
    /// Development bypass), so scope wins over the entitlement flag; checkout is shown only
    /// for a household the server did not unlock.
    /// </summary>
    public static AccountAccessRoute ResolveAccountAccess(bool hasHousehold, bool hasHouseholdScope)
    {
        if (hasHouseholdScope)
            return AccountAccessRoute.Household;

        return hasHousehold
            ? AccountAccessRoute.SubscriptionRequired
            : AccountAccessRoute.HouseholdChoice;
    }

    public static StartupDestination Resolve(bool hasValidSession, bool hasHouseholdContext)
    {
        if (!hasValidSession)
            return StartupDestination.SignIn;

        return hasHouseholdContext
            ? StartupDestination.HouseholdShell
            : StartupDestination.HouseholdOnboarding;
    }
}
