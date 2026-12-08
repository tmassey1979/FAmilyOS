namespace FamilyOS.Api.Security;

/// <summary>Controls exposure of interactive API documentation.</summary>
public static class SwaggerPolicy
{
    public static bool IsEnabled(bool? configuredValue, string environmentName)
    {
        // Swagger is intentionally available in production for the owner's
        // initial live API testing. Set Swagger:Enabled=false to disable it.
        return configuredValue ?? true;
    }
}
