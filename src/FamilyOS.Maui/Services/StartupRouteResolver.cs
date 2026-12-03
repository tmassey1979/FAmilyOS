namespace FamilyOS.Maui.Services;

public enum StartupDestination
{
    SignIn,
    HouseholdOnboarding,
    HouseholdShell
}

public static class StartupRouteResolver
{
    public static StartupDestination Resolve(bool hasValidSession, bool hasHouseholdContext)
    {
        if (!hasValidSession)
            return StartupDestination.SignIn;

        return hasHouseholdContext
            ? StartupDestination.HouseholdShell
            : StartupDestination.HouseholdOnboarding;
    }
}
