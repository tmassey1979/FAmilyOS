using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed class ClientLogIngestionTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public ClientLogIngestionTests(FamilyOsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Anonymous_client_log_ingestion_uses_the_dedicated_per_ip_limit()
    {
        using var anonymous = _factory.CreateClient();
        var payload = new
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
        };

        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var accepted = await anonymous.PostAsJsonAsync("/api/client-logs", payload);
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        }

        using var limited = await anonymous.PostAsJsonAsync("/api/client-logs", payload);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }
}
