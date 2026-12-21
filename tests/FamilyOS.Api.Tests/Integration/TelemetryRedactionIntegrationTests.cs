using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

/// <summary>Invite codes are bearer secrets carried in the URL; they must never reach the logs.</summary>
public sealed class TelemetryRedactionIntegrationTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public TelemetryRedactionIntegrationTests(FamilyOsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Invite_codes_in_request_paths_never_reach_log_events()
    {
        var sink = new CapturingSink();
        using var host = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<ILogEventSink>(sink)));

        HttpClient Client(string identity)
        {
            var client = host.CreateClient();
            client.DefaultRequestHeaders.Add(TestAuthenticationHandler.IdentityHeader, identity);
            return client;
        }

        using var owner = Client("telemetry-redaction-owner");
        using (var family = await owner.PostAsJsonAsync("/api/family", new
               {
                   name = "Telemetry household",
                   timeZone = "America/Chicago",
                   currency = "USD",
                   ownerDisplayName = "Owner"
               }))
            Assert.Equal(HttpStatusCode.OK, family.StatusCode);

        using var created = await owner.PostAsJsonAsync("/api/invites", new { role = "Teen" });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        using var json = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var code = json.RootElement.GetProperty("code").GetString()!;

        using var anonymous = host.CreateClient();
        using (await anonymous.GetAsync($"/api/invites/{code}")) { }
        using var joiner = Client("telemetry-redaction-joiner");
        using (await joiner.PostAsync($"/api/invites/{code}/accept", null)) { }
        using (await joiner.PostAsync("/api/invites/NOTAREALCODE2345/accept", null)) { }

        Assert.NotEmpty(sink.Rendered);
        Assert.Contains(sink.Rendered, line => line.Contains("/api/invites/{code}", StringComparison.Ordinal));
        var leaks = sink.Rendered.Where(line => line.Contains(code, StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.True(leaks.Count == 0, "Leaked:\n" + string.Join("\n", leaks.Take(5)));
        Assert.DoesNotContain(sink.Rendered, line => line.Contains("NOTAREALCODE2345", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class CapturingSink : ILogEventSink
    {
        private readonly ConcurrentQueue<string> _rendered = new();

        public IReadOnlyCollection<string> Rendered => _rendered.ToArray();

        public void Emit(LogEvent logEvent)
        {
            var properties = string.Join(" ", logEvent.Properties.Select(p => $"{p.Key}={p.Value}"));
            _rendered.Enqueue($"{logEvent.RenderMessage()} {properties} {logEvent.Exception}");
        }
    }
}
