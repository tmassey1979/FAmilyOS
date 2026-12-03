using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace FamilyOS.Api.Configuration;

public static class DevelopmentAuthenticationPolicy
{
    public static bool IsEnabled(IHostEnvironment environment, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(configuration);

        return environment.IsDevelopment()
            && configuration.GetValue("Auth:UseDevBypass", defaultValue: true);
    }
}
