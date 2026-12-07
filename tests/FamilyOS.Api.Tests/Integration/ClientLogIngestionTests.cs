using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Anonymous_client_log_ingestion_uses_global_rate_limit_without_missing_named_policy()
    {
        using var anonymous = _factory.CreateClient();
        var response = await anonymous.PostAsJsonAsync("/api/client-logs", new
        {
            platform = "android",
            deviceId = "integration-device",
            appVersion = "0.1.0",
            entries = new[]
            {
                new
                {
                    level = "error",
                    message = "pre-login startup failure",
                    screen = "startup",
                    stackTrace = (string?)null,
                    timestampUtc = DateTimeOffset.UtcNow
                }
            }
        });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }
}
