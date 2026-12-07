namespace FamilyOS.Api.Security;

/// <summary>Controls exposure of interactive API documentation.</summary>
public static class SwaggerPolicy
{
    public static bool IsEnabled(bool? configuredValue, string environmentName)
    {
        var isLocalEnvironment =
            string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase)
            || string.Equals(environmentName, "Testing", StringComparison.OrdinalIgnoreCase);

        // Explicit configuration must never expose interactive API documentation
        // from a deployed environment.
        if (!isLocalEnvironment)
            return false;

        return configuredValue ?? true;
    }
}
