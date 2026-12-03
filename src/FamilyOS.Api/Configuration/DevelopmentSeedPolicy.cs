using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace FamilyOS.Api.Configuration;

public static class DevelopmentSeedPolicy
{
    public static bool IsEnabled(IHostEnvironment environment, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(configuration);

        return environment.IsDevelopment()
            && configuration.GetValue("Seed:Enabled", defaultValue: true);
    }
}
