using FamilyOS.Maui.Services.Api;
using FamilyOS.Maui.Configuration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace FamilyOS.Maui.Services;

/// <summary>Authenticated inbox and device-registration operations.</summary>
public sealed class NotificationsApiClient
{
    private static readonly Uri ApiBaseUri = FamilyOsEndpointConfiguration.Current.ApiBaseUri;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    private readonly IAuthSessionService _auth;

    public NotificationsApiClient(HttpClient http, IAuthSessionService auth)
    {
        _http = http;
        _auth = auth;
    }

    public Task<List<FamilyNotificationDto>> GetMineAsync(CancellationToken ct = default)
        => SendAsync<List<FamilyNotificationDto>>(HttpMethod.Get, "api/notifications", null, ct);

    public Task<FamilyNotificationDto> MarkReadAsync(Guid id, CancellationToken ct = default)
        => SendAsync<FamilyNotificationDto>(HttpMethod.Post, $"api/notifications/{id:D}/read", null, ct);

    public Task<MarkNotificationsReadDto> MarkAllReadAsync(CancellationToken ct = default)
        => SendAsync<MarkNotificationsReadDto>(HttpMethod.Post, "api/notifications/read-all", null, ct);

    public Task RegisterDeviceAsync(
        string token,
        string platform,
        string? deviceName = null,
        CancellationToken ct = default)
        => SendNoContentAsync(
            HttpMethod.Put,
            "api/notifications/devices",
            JsonContent.Create(new RegisterNotificationDeviceRequest(token, platform, deviceName)),
            ct);

    public Task<TestNotificationResult> SendTestNotificationAsync(CancellationToken ct = default)
        => SendAsync<TestNotificationResult>(HttpMethod.Post, "api/notifications/test", null, ct);

    public Task UnregisterDeviceAsync(string token, CancellationToken ct = default)
        => SendNoContentAsync(
            HttpMethod.Delete,
            $"api/notifications/devices?token={Uri.EscapeDataString(token)}",
            null,
            ct);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, HttpContent? content, CancellationToken ct)
    {
        using var response = await SendRequestAsync(method, path, content, ct);
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var result = await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, ct);
        return result ?? throw new InvalidOperationException("The FamilyOS API returned an empty notification response.");
    }

    private async Task SendNoContentAsync(
        HttpMethod method,
        string path,
        HttpContent? content,
        CancellationToken ct)
    {
        using var response = await SendRequestAsync(method, path, content, ct);
    }

    private async Task<HttpResponseMessage> SendRequestAsync(
        HttpMethod method,
        string path,
        HttpContent? content,
        CancellationToken ct)
    {
        var token = await _auth.GetAccessTokenAsync(ct);
        if (string.IsNullOrWhiteSpace(token))
            throw new FamilyApiException(HttpStatusCode.Unauthorized, "Sign in to manage notification devices.");

        using var request = new HttpRequestMessage(method, new Uri(ApiBaseUri, path)) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);

        if (response.IsSuccessStatusCode)
            return response;

        var body = await response.Content.ReadAsStringAsync(timeout.Token);
        var message = FamilyApiErrorParser.GetMessage(
            response.StatusCode, body, "FamilyOS could not update notification devices.");
        response.Dispose();
        throw new FamilyApiException(response.StatusCode, message);
    }
}

public sealed record FamilyNotificationDto(
    Guid Id, string Type, string Title, string Body, Guid? RelatedEntityId,
    string? RelatedEntityType, bool IsRead, DateTime? ReadAtUtc, DateTime CreatedAtUtc);

public sealed record MarkNotificationsReadDto(int Marked);

public sealed record TestNotificationResult(bool Sent);

public sealed record RegisterNotificationDeviceRequest(string Token, string Platform, string? DeviceName);
