using FamilyOS.Maui.Services.Api;
using FamilyOS.Maui.Configuration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace FamilyOS.Maui.Services;

/// <summary>Reads household details using the authenticated FamilyOS API.</summary>
public sealed class FamilyApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    private readonly IAuthSessionService _auth;
    private readonly Uri _apiBaseUri;

    public FamilyApiClient(HttpClient http, IAuthSessionService auth, FamilyOsEndpointOptions endpoints)
    {
        _http = http;
        _auth = auth;
        _apiBaseUri = endpoints.ApiBaseUri;
    }

    public FamilyApiClient(HttpClient http, IAuthSessionService auth)
        : this(http, auth, FamilyOsEndpointConfiguration.Current) { }

    public async Task<FamilyDto> GetMyFamilyAsync(CancellationToken ct = default)
        => await GetFamilyAsync(ct);

    public async Task<List<FamilyInviteDto>> GetInvitesAsync(CancellationToken ct = default)
        => await SendAsync<List<FamilyInviteDto>>(HttpMethod.Get, "api/invites", null, ct);

    public async Task<FamilyInviteDto> CreateInviteAsync(string role, string? emailHint = null, CancellationToken ct = default)
        => await SendAsync<FamilyInviteDto>(HttpMethod.Post, "api/invites",
            JsonContent.Create(new { role, emailHint }, options: JsonOptions), ct);

    public Task RevokeInviteAsync(Guid inviteId, CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Post, $"api/invites/{inviteId:D}/revoke", null, ct);

    public Task ResetFamilyAsync(string confirmation, CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Post, "api/family/reset", JsonContent.Create(new { confirmation }, options: JsonOptions), ct);

    public Task UpdateHouseholdAsync(string name, string? timeZone, string? currency, CancellationToken ct = default)
        => UpdateHouseholdAsync(name, timeZone, currency, null, ct);

    public Task UpdateHouseholdAsync(string name, string? timeZone, string? currency, decimal? starValueInUsd, CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Put, "api/family", JsonContent.Create(new { name, timeZone, currency, starValueInUsd }, options: JsonOptions), ct);

    public Task UpdateMemberRoleAsync(Guid memberId, string role, CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Post, $"api/family/members/{memberId:D}/change-role",
            JsonContent.Create(new { role }, options: JsonOptions), ct);

    public Task<DateOfBirthResponse> GetMemberDateOfBirthAsync(Guid memberId, CancellationToken ct = default)
        => SendAsync<DateOfBirthResponse>(HttpMethod.Get, $"api/family/members/{memberId:D}/date-of-birth", null, ct);

    public Task UpdateMemberDateOfBirthAsync(Guid memberId, DateOnly? dateOfBirth, bool? shareBirthday = null, CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Put, $"api/family/members/{memberId:D}/date-of-birth",
            JsonContent.Create(new { dateOfBirth, shareBirthday }, options: JsonOptions), ct);

    public Task RemoveMemberAsync(Guid memberId, CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Post, $"api/family/members/{memberId:D}/deactivate", null, ct);

    public Task<LocationConsentDto> SetLocationSharingAsync(bool enabled, CancellationToken ct = default)
        => SetLocationConsentAsync(enabled, ct);

    public Task<BatteryConsentDto> SetBatterySharingAsync(bool enabled, CancellationToken ct = default)
        => SetBatteryConsentAsync(enabled, ct);

    public Task ShareBatteryStatusAsync(int batteryPercent, bool isCharging, CancellationToken ct = default)
        => ReportBatteryAsync(batteryPercent, isCharging, ct);

    public Task ShareLocationAsync(double latitude, double longitude, double accuracyMeters, DateTime recordedAtUtc, CancellationToken ct = default)
        => ReportLocationAsync(latitude, longitude, accuracyMeters, recordedAtUtc, ct);

    public Task<SosResultDto> SendSosAsync(string? message, double? latitude = null, double? longitude = null, CancellationToken ct = default)
        => SendSosRequestAsync(message, latitude, longitude, ct);

    public Task CancelCheckInAsync(Guid checkInId, CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Post, $"api/checkins/{checkInId:D}/cancel", null, ct);

    public Task<CheckInDto> CreateCheckInAsync(Guid targetMemberId, int dueInMinutes = 30, CancellationToken ct = default)
        => RequestCheckInAsync(targetMemberId, DateTimeOffset.UtcNow.AddMinutes(dueInMinutes), ct);

    public Task<PottyChartDto> GetPottyChartAsync(Guid? memberId = null, CancellationToken ct = default)
    {
        var query = memberId.HasValue ? $"?memberId={memberId.Value:D}" : string.Empty;
        return SendAsync<PottyChartDto>(HttpMethod.Get, $"api/toddler-routines/potty-chart{query}", null, ct);
    }

    public Task<PottyAttemptDto> RecordPottyAttemptAsync(string kind, Guid? memberId = null, CancellationToken ct = default)
        => SendAsync<PottyAttemptDto>(HttpMethod.Post, "api/toddler-routines/potty-chart",
            JsonContent.Create(new { kind, memberId }, options: JsonOptions), ct);

    public Task<CheckInDto> CreateCheckInAsync(Guid targetMemberId, DateTimeOffset dueAtUtc, CancellationToken ct = default)
        => RequestCheckInAsync(targetMemberId, dueAtUtc, ct);

    public Task<List<CheckInDto>> GetCheckInsAsync(bool includeCompleted = false, CancellationToken ct = default)
        => SendAsync<List<CheckInDto>>(HttpMethod.Get, $"api/checkins?includeCompleted={includeCompleted.ToString().ToLowerInvariant()}", null, ct);

    public Task<CheckInDto> RequestCheckInAsync(Guid targetMemberId, int dueInMinutes = 30, CancellationToken ct = default)
        => RequestCheckInAsync(targetMemberId, DateTimeOffset.UtcNow.AddMinutes(dueInMinutes), ct);

    public Task<CheckInDto> RequestCheckInAsync(Guid targetMemberId, DateTimeOffset dueAtUtc, CancellationToken ct = default)
        => SendAsync<CheckInDto>(HttpMethod.Post, "api/checkins",
            JsonContent.Create(new { targetMemberId, dueAtUtc }, options: JsonOptions), ct);

    public Task RespondToCheckInAsync(Guid checkInId, string? message = null, CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Post, $"api/checkins/{checkInId:D}/respond",
            JsonContent.Create(new { message }, options: JsonOptions), ct);

    public Task<SosResultDto> TriggerSosAsync(double? latitude = null, double? longitude = null, double? accuracyMeters = null, CancellationToken ct = default)
        => SendSosRequestAsync(null, latitude, longitude, ct);

    private Task<SosResultDto> SendSosRequestAsync(
        string? message, double? latitude, double? longitude, CancellationToken ct)
    {
        if (latitude.HasValue != longitude.HasValue)
            throw new ArgumentException("Both latitude and longitude are required when sharing an SOS location.");

        var includeLocation = latitude.HasValue && longitude.HasValue;
        return SendAsync<SosResultDto>(HttpMethod.Post, "api/location/sos",
            JsonContent.Create(new { message, includeLocation, latitude, longitude }, options: JsonOptions), ct);
    }

    public Task<BatteryConsentDto> GetBatteryConsentAsync(CancellationToken ct = default)
        => SendAsync<BatteryConsentDto>(HttpMethod.Get, "api/location/battery/consent", null, ct);

    public Task<BatteryConsentDto> SetBatteryConsentAsync(bool enabled, CancellationToken ct = default)
        => SendAsync<BatteryConsentDto>(HttpMethod.Put, "api/location/battery/consent", JsonContent.Create(new { enabled }, options: JsonOptions), ct);

    public Task ReportBatteryAsync(int batteryPercent, bool isCharging, CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Post, "api/location/battery/current", JsonContent.Create(new { batteryPercent, isCharging }, options: JsonOptions), ct);

    public Task<List<FamilyBatteryDto>> GetFamilyBatteryAsync(CancellationToken ct = default)
        => SendAsync<List<FamilyBatteryDto>>(HttpMethod.Get, "api/location/battery/family", null, ct);

    public Task<LocationConsentDto> GetLocationConsentAsync(CancellationToken ct = default)
        => SendAsync<LocationConsentDto>(HttpMethod.Get, "api/location/consent", null, ct);

    public Task<LocationConsentDto> SetLocationConsentAsync(bool enabled, CancellationToken ct = default)
        => SendAsync<LocationConsentDto>(HttpMethod.Put, "api/location/consent", JsonContent.Create(new { enabled }, options: JsonOptions), ct);

    public Task ReportLocationAsync(double latitude, double longitude, double accuracyMeters, DateTime recordedAtUtc, CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Post, "api/location/current",
            JsonContent.Create(new { latitude, longitude, accuracyMeters, measuredAtUtc = recordedAtUtc }, options: JsonOptions), ct);

    public Task<List<FamilyLocationDto>> GetFamilyLocationsAsync(CancellationToken ct = default)
        => SendAsync<List<FamilyLocationDto>>(HttpMethod.Get, "api/location/family", null, ct);

    public Task<List<LocationViewerDto>> GetLocationViewersAsync(CancellationToken ct = default)
        => SendAsync<List<LocationViewerDto>>(HttpMethod.Get, "api/location/viewers", null, ct);

    public Task SetLocationViewerAsync(Guid memberId, bool canView, CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Put, $"api/location/viewers/{memberId:D}", JsonContent.Create(new { enabled = canView }, options: JsonOptions), ct);

    public Task<LocationHistoryConsentDto> GetLocationHistoryConsentAsync(CancellationToken ct = default)
        => SendAsync<LocationHistoryConsentDto>(HttpMethod.Get, "api/location/history/consent", null, ct);

    public Task<LocationHistoryConsentDto> SetLocationHistoryConsentAsync(bool enabled, CancellationToken ct = default)
        => SendAsync<LocationHistoryConsentDto>(HttpMethod.Put, "api/location/history/consent", JsonContent.Create(new { enabled }, options: JsonOptions), ct);

    public Task<List<LocationHistoryPointDto>> GetLocationHistoryAsync(Guid memberId, DateTimeOffset? fromUtc = null, DateTimeOffset? toUtc = null, CancellationToken ct = default)
    {
        var path = $"api/location/history/{memberId:D}";
        var query = new List<string>();
        if (fromUtc.HasValue) query.Add("fromUtc=" + Uri.EscapeDataString(fromUtc.Value.ToString("O")));
        if (toUtc.HasValue) query.Add("toUtc=" + Uri.EscapeDataString(toUtc.Value.ToString("O")));
        if (query.Count > 0) path += "?" + string.Join("&", query);
        return SendAsync<List<LocationHistoryPointDto>>(HttpMethod.Get, path, null, ct);
    }

    public Task<List<LocationTripDto>> GetLocationTripsAsync(Guid memberId, DateTimeOffset? fromUtc = null, DateTimeOffset? toUtc = null, CancellationToken ct = default)
    {
        var path = $"api/location/trips/{memberId:D}";
        var query = new List<string>();
        if (fromUtc.HasValue) query.Add("fromUtc=" + Uri.EscapeDataString(fromUtc.Value.ToString("O")));
        if (toUtc.HasValue) query.Add("toUtc=" + Uri.EscapeDataString(toUtc.Value.ToString("O")));
        if (query.Count > 0) path += "?" + string.Join("&", query);
        return SendAsync<List<LocationTripDto>>(HttpMethod.Get, path, null, ct);
    }

    public Task ClearLocationHistoryAsync(CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Delete, "api/location/history", null, ct);

    public Task<List<SavedPlaceDto>> GetSavedPlacesAsync(CancellationToken ct = default)
        => SendAsync<List<SavedPlaceDto>>(HttpMethod.Get, "api/location/places", null, ct);

    public Task<SavedPlaceDto> CreateSavedPlaceAsync(string name, double latitude, double longitude, double radiusMeters, bool alertOnArrival, bool alertOnDeparture, CancellationToken ct = default)
        => SendAsync<SavedPlaceDto>(HttpMethod.Post, "api/location/places", JsonContent.Create(new { name, latitude, longitude, radiusMeters, alertOnArrival, alertOnDeparture }, options: JsonOptions), ct);

    public Task UpdateSavedPlaceAsync(Guid placeId, string name, double latitude, double longitude,
        double radiusMeters, bool alertOnArrival, bool alertOnDeparture, CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Put, $"api/location/places/{placeId:D}",
            JsonContent.Create(new { name, latitude, longitude, radiusMeters, alertOnArrival, alertOnDeparture }, options: JsonOptions), ct);

    public Task DeleteSavedPlaceAsync(Guid placeId, CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Delete, $"api/location/places/{placeId:D}", null, ct);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, HttpContent? content, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var request = new HttpRequestMessage(method, new Uri(_apiBaseUri, path));
        if (content is not null) request.Content = content;
        await ApplyAuthAsync(request, timeout.Token);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            var message = FamilyApiErrorParser.GetMessage(
                response.StatusCode, body, "FamilyOS could not complete the household request.");
            throw new FamilyApiException(response.StatusCode, message);
        }
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, timeout.Token)
            ?? throw new InvalidOperationException("Empty API response.");
    }

    private async Task SendNoContentAsync(HttpMethod method, string path, HttpContent? content, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var request = new HttpRequestMessage(method, new Uri(_apiBaseUri, path));
        if (content is not null) request.Content = content;
        await ApplyAuthAsync(request, timeout.Token);
        using var response = await _http.SendAsync(request, timeout.Token);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            var message = FamilyApiErrorParser.GetMessage(
                response.StatusCode, body, "FamilyOS could not complete the household request.");
            throw new FamilyApiException(response.StatusCode, message);
        }
    }

    private async Task ApplyAuthAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var token = await _auth.GetAccessTokenAsync(ct);
        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public async Task<FamilyDto> GetFamilyAsync(CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_apiBaseUri, "api/family"));
        await ApplyAuthAsync(request, timeout.Token);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if (!response.IsSuccessStatusCode)
        {
            var message = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Sign in to view your family.",
                HttpStatusCode.Forbidden => "You are not currently linked to a family.",
                HttpStatusCode.NotFound => "Your family could not be found.",
                _ => $"FamilyOS could not load your family (HTTP {(int)response.StatusCode})."
            };
            throw new FamilyApiException(response.StatusCode, message);
        }
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        return await JsonSerializer.DeserializeAsync<FamilyDto>(stream, JsonOptions, timeout.Token)
            ?? throw new InvalidOperationException("The FamilyOS API returned an empty family response.");
    }
}

public sealed record FamilyInviteDto(Guid Id, string Code, string Role, string? EmailHint, DateTime ExpiresAtUtc, bool IsOpen, DateTime? AcceptedAtUtc, bool EmailSent = false);
public sealed record FamilyDto(Guid Id, string Name, string? TimeZone, string? Currency, List<FamilyMemberDto> Members, Guid CurrentMemberId, decimal StarValueInUsd = 0.01m);
public sealed record FamilyMemberDto(Guid Id, Guid UserId, string DisplayName, string Role, bool IsActive, string? AvatarUrl = null, string? ExperienceBand = null);
public sealed record SosResultDto(int AlertsSent, bool LocationIncluded);
public sealed record LocationConsentDto(bool SharingEnabled, DateTime? ConsentUpdatedAtUtc);
public sealed record BatteryConsentDto(bool BatterySharingEnabled);
public sealed record FamilyBatteryDto(Guid MemberId, string DisplayName, int? BatteryPercent, bool? IsCharging, DateTime? UpdatedAtUtc);
public sealed record FamilyLocationDto(Guid MemberId, string DisplayName, double? Latitude, double? Longitude, double? AccuracyMeters, DateTime? UpdatedAtUtc);
public sealed record LocationViewerDto(Guid MemberId, string DisplayName, bool CanView);
public sealed record SavedPlaceDto(Guid Id, string Name, double Latitude, double Longitude, double RadiusMeters, bool AlertOnArrival, bool AlertOnDeparture, bool CanEdit);
public sealed record LocationHistoryConsentDto(bool HistoryEnabled);
public sealed record LocationHistoryPointDto(double Latitude, double Longitude, double AccuracyMeters, DateTime RecordedAtUtc);
public sealed record LocationTripDto(DateTime StartedAtUtc, DateTime EndedAtUtc, double StartLatitude, double StartLongitude, double EndLatitude, double EndLongitude, double DistanceMeters, double DurationMinutes);
public sealed record PottyAttemptDto(Guid Id, Guid MemberId, string Kind, DateTime RecordedAtUtc);
public sealed record PottyChartDayDto(DateOnly Date, int Tries, int UsedPotty);
public sealed record PottyChartDto(Guid MemberId, string MemberName, DateOnly LocalDate, int TriesThisWeek, int UsedPottyThisWeek, List<PottyChartDayDto> Days, List<PottyAttemptDto> RecentAttempts);
public sealed record CheckInDto(Guid Id, Guid RequesterMemberId, string RequesterName, Guid TargetMemberId, string TargetName, DateTime CreatedAtUtc, DateTime DueAtUtc, string Status, DateTime? RespondedAtUtc, string? ResponseMessage, bool CanRespond);

public sealed record DateOfBirthResponse(DateOnly? DateOfBirth, bool ShareBirthday, string? SuggestedRole);
