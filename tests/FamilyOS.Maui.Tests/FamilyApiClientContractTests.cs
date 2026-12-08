using System.Net;
using System.Text;
using System.Text.Json;
using FamilyOS.Maui.Configuration;
using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class FamilyApiClientContractTests
{
    [Fact]
    public async Task GetFamily_preserves_privacy_safe_experience_band_without_birth_date()
    {
        const string response = """
            {"id":"11111111-1111-1111-1111-111111111111","name":"Home","timeZone":"America/Chicago","currency":"USD","members":[{"id":"22222222-2222-2222-2222-222222222222","userId":"33333333-3333-3333-3333-333333333333","displayName":"Little One","role":"Child","isActive":true,"experienceBand":"Toddler"}],"currentMemberId":"22222222-2222-2222-2222-222222222222"}
            """;
        using var fixture = CreateFixture(responseBody: response);

        var family = await fixture.Client.GetFamilyAsync();

        Assert.Equal("Toddler", family.Members.Single().ExperienceBand);
        Assert.DoesNotContain("dateOfBirth", fixture.Handler.Body ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UpdateMemberRole_uses_the_owner_change_role_endpoint()
    {
        using var fixture = CreateFixture();
        await fixture.Client.UpdateMemberRoleAsync(Guid.NewGuid(), "Adult");

        Assert.Equal(HttpMethod.Post, fixture.Handler.Method);
        Assert.Contains("/api/family/members/", fixture.Handler.Path);
        Assert.EndsWith("/change-role", fixture.Handler.Path);
        using var body = JsonDocument.Parse(fixture.Handler.Body!);
        Assert.Equal("Adult", body.RootElement.GetProperty("role").GetString());
    }

    [Fact]
    public async Task UpdateHousehold_uses_the_implemented_family_put_endpoint()
    {
        using var fixture = CreateFixture();
        await fixture.Client.UpdateHouseholdAsync("Massey Home", "America/Chicago", "USD");

        Assert.Equal(HttpMethod.Put, fixture.Handler.Method);
        Assert.Equal("/api/family", fixture.Handler.Path);
        using var body = JsonDocument.Parse(fixture.Handler.Body!);
        Assert.Equal("Massey Home", body.RootElement.GetProperty("name").GetString());
    }

    [Fact]
    public async Task ReportBattery_uses_the_current_battery_endpoint()
    {
        using var fixture = CreateFixture();
        await fixture.Client.ReportBatteryAsync(73, true);

        Assert.Equal(HttpMethod.Post, fixture.Handler.Method);
        Assert.Equal("/api/location/battery/current", fixture.Handler.Path);
    }

    [Fact]
    public async Task SetLocationViewer_sends_the_server_enabled_field()
    {
        using var fixture = CreateFixture();
        await fixture.Client.SetLocationViewerAsync(Guid.NewGuid(), true);

        using var body = JsonDocument.Parse(fixture.Handler.Body!);
        Assert.True(body.RootElement.GetProperty("enabled").GetBoolean());
        Assert.False(body.RootElement.TryGetProperty("canView", out _));
    }

    [Fact]
    public async Task RequestCheckIn_sends_the_absolute_due_timestamp()
    {
        const string response = """
            {"id":"11111111-1111-1111-1111-111111111111","requesterMemberId":"22222222-2222-2222-2222-222222222222","requesterName":"Owner","targetMemberId":"33333333-3333-3333-3333-333333333333","targetName":"Teen","createdAtUtc":"2026-12-06T18:00:00Z","dueAtUtc":"2026-12-06T18:30:00Z","status":"Pending","respondedAtUtc":null,"responseMessage":null,"canRespond":false}
            """;
        using var fixture = CreateFixture(responseBody: response);
        var dueAt = new DateTimeOffset(2026, 12, 6, 18, 30, 0, TimeSpan.Zero);
        await fixture.Client.RequestCheckInAsync(Guid.NewGuid(), dueAt);

        Assert.Equal(HttpMethod.Post, fixture.Handler.Method);
        Assert.Equal("/api/checkins", fixture.Handler.Path);
        using var body = JsonDocument.Parse(fixture.Handler.Body!);
        Assert.Equal(dueAt, body.RootElement.GetProperty("dueAtUtc").GetDateTimeOffset());
        Assert.False(body.RootElement.TryGetProperty("dueInMinutes", out _));
    }

    [Fact]
    public async Task SendSos_sends_message_and_explicit_location_consent_fields()
    {
        using var fixture = CreateFixture(responseBody: "{\"alertsSent\":1,\"locationIncluded\":true}");
        await fixture.Client.SendSosAsync("Need help", 40.123, -89.456);

        Assert.Equal(HttpMethod.Post, fixture.Handler.Method);
        Assert.Equal("/api/location/sos", fixture.Handler.Path);
        using var body = JsonDocument.Parse(fixture.Handler.Body!);
        Assert.Equal("Need help", body.RootElement.GetProperty("message").GetString());
        Assert.True(body.RootElement.GetProperty("includeLocation").GetBoolean());
        Assert.Equal(40.123, body.RootElement.GetProperty("latitude").GetDouble());
        Assert.Equal(-89.456, body.RootElement.GetProperty("longitude").GetDouble());
        Assert.False(body.RootElement.TryGetProperty("accuracyMeters", out _));
    }

    private static Fixture CreateFixture(string? responseBody = null)
    {
        var endpoints = FamilyOsEndpointOptions.Create(
            "https://api.example.test/", "https://auth.example.test/realms/familyos", isReleaseBuild: false);
        var handler = new RecordingHandler(responseBody);
        var http = new HttpClient(handler);
        return new Fixture(new FamilyApiClient(http, new FakeAuthSessionService(), endpoints), handler, http);
    }

    private sealed record Fixture(FamilyApiClient Client, RecordingHandler Handler, HttpClient Http) : IDisposable
    {
        public void Dispose() => Http.Dispose();
    }

    private sealed class FakeAuthSessionService : IAuthSessionService
    {
        public Task<string> SignInAsync(CancellationToken cancellationToken = default)
            => Task.FromResult("test-token");

        public Task<string> SignInWithPasswordAsync(string username, string password, string? oneTimeCode = null, CancellationToken cancellationToken = default)
            => Task.FromResult("test-token");

        public Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<string?>("test-token");

        public Task SignOutAsync() => Task.CompletedTask;
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly string? _responseBody;

        public RecordingHandler(string? responseBody) => _responseBody = responseBody;
        public HttpMethod? Method { get; private set; }
        public string? Path { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Path = request.RequestUri?.PathAndQuery;
            Body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = _responseBody is null
                    ? null
                    : new StringContent(_responseBody, Encoding.UTF8, "application/json")
            };
        }
    }
}
