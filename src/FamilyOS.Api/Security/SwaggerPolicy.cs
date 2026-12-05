namespace FamilyOS.Api.Security;

/// <summary>Controls exposure of interactive API documentation.</summary>
public static class SwaggerPolicy
{
    public static bool IsEnabled(bool? configuredValue, string environmentName)
    {
        if (configuredValue.HasValue)
            return configuredValue.Value;

        return string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase)
            || string.Equals(environmentName, "Testing", StringComparison.OrdinalIgnoreCase);
    }
}
