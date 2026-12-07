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


    [Fact]
    public void Client_supplied_log_content_and_metadata_are_not_written_to_server_logs()
    {
        var logger = new CapturingLogger();
        var controller = new FamilyOS.Api.Controllers.ClientLogsController(logger);
        var result = controller.Post(new FamilyOS.Api.Controllers.ClientLogBatchDto(
            "android",
            "device-secret-123",
            "private-app-build",
            [
                new FamilyOS.Api.Controllers.ClientLogEntryDto(
                    "error",
                    "private-message-should-not-appear",
                    "private-screen-name",
                    "private-stack-secret",
                    DateTimeOffset.UtcNow)
            ]));

        Assert.IsType<Microsoft.AspNetCore.Mvc.AcceptedResult>(result);
        var output = string.Join("\\n", logger.Messages);
        Assert.DoesNotContain("device-secret-123", output, StringComparison.Ordinal);
        Assert.DoesNotContain("private-app-build", output, StringComparison.Ordinal);
        Assert.DoesNotContain("private-message-should-not-appear", output, StringComparison.Ordinal);
        Assert.DoesNotContain("private-screen-name", output, StringComparison.Ordinal);
        Assert.DoesNotContain("private-stack-secret", output, StringComparison.Ordinal);
        Assert.Contains("MessageLength", output, StringComparison.Ordinal);
        Assert.Contains("StackTraceLength", output, StringComparison.Ordinal);
    }

    private sealed class CapturingLogger : Microsoft.Extensions.Logging.ILogger<FamilyOS.Api.Controllers.ClientLogsController>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(
            Microsoft.Extensions.Logging.LogLevel logLevel,
            Microsoft.Extensions.Logging.EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
        }
    }
}
