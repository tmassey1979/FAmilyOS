using FamilyOS.Maui.Services.Api;
using FamilyOS.Maui.Configuration;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.Maui.Networking;

namespace FamilyOS.Maui.Services;

/// <summary>Household creation and invitation acceptance using existing API contracts.</summary>
public sealed class OnboardingApiClient
{
    private static readonly Uri ApiBaseUri = FamilyOsEndpointConfiguration.Current.ApiBaseUri;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    private readonly IAuthSessionService _auth;
    private readonly StartupDiagnosticsService _diagnostics;

    public OnboardingApiClient(HttpClient http, IAuthSessionService auth, StartupDiagnosticsService diagnostics)
    {
        _http = http;
        _auth = auth;
        _diagnostics = diagnostics;
    }

    public async Task<bool> ProbeApiHealthAsync(CancellationToken ct = default)
    {
        var uri = new Uri(ApiBaseUri, "health");
        var timer = Stopwatch.StartNew();
        _diagnostics.RecordCheckpoint("AUTH API health probe started; scheme=" + uri.Scheme + "; host=" + uri.Host + "; port=" + uri.Port);
        try
        {
            using (var dns = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                dns.CancelAfter(TimeSpan.FromSeconds(8));
                var addresses = await Dns.GetHostAddressesAsync(uri.DnsSafeHost, dns.Token);
                _diagnostics.RecordCheckpoint("AUTH API health DNS resolved; addresses=" + string.Join(",", addresses.Select(a => a.ToString())));
            }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            _diagnostics.RecordCheckpoint("AUTH API health response; scheme=" + uri.Scheme + "; http_status=" + (int)response.StatusCode + "; elapsed_ms=" + timer.ElapsedMilliseconds);
            return response.IsSuccessStatusCode;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            var http = FindException<HttpRequestException>(ex);
            var web = FindException<WebException>(ex);
            var socket = FindException<SocketException>(ex);
            _diagnostics.RecordCheckpoint("AUTH API health failed; scheme=" + uri.Scheme + "; exception_chain=" + GetExceptionTypeChain(ex) + "; http_request_error=" + (http?.HttpRequestError.ToString() ?? "none") + "; web_exception_status=" + (web?.Status.ToString() ?? "none") + "; socket_error=" + (socket?.SocketErrorCode.ToString() ?? "none") + "; elapsed_ms=" + timer.ElapsedMilliseconds);
            return false;
        }
    }

    public Task<RegisterAccountResponse> RegisterAccountAsync(
        string username, string email, string password, string? displayName, CancellationToken ct = default)
    {
        var body = JsonSerializer.Serialize(new
        {
            username = username.Trim(),
            email = email.Trim(),
            password,
            displayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim()
        }, JsonOptions);
        return SendAsync<RegisterAccountResponse>(HttpMethod.Post, "api/auth/register",
            new StringContent(body, Encoding.UTF8, "application/json"), authenticated: false, ct);
    }

    public async Task<FamilyDto> CreateFamilyAsync(
        string name, string? displayName, string? email, string timeZone, CancellationToken ct = default)
    {
        var body = JsonSerializer.Serialize(new
        {
            name,
            timeZone,
            currency = "USD",
            ownerDisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim(),
            ownerEmail = string.IsNullOrWhiteSpace(email) ? null : email.Trim()
        }, JsonOptions);
        return await SendAsync<FamilyDto>(HttpMethod.Post, "api/family",
            new StringContent(body, Encoding.UTF8, "application/json"), authenticated: true, ct);
    }

    public Task<InvitePreviewDto> PreviewInviteAsync(string code, CancellationToken ct = default)
        => SendAsync<InvitePreviewDto>(HttpMethod.Get,
            $"api/invites/{Uri.EscapeDataString(NormalizeCode(code))}", null, authenticated: false, ct);

    public async Task<FamilyMemberDto> AcceptInviteAsync(
        string code, string? displayName, CancellationToken ct = default)
    {
        var body = JsonSerializer.Serialize(new
        {
            displayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim()
        }, JsonOptions);
        return await SendAsync<FamilyMemberDto>(HttpMethod.Post,
            $"api/invites/{Uri.EscapeDataString(NormalizeCode(code))}/accept",
            new StringContent(body, Encoding.UTF8, "application/json"), authenticated: true, ct);
    }

    public Task<GooglePlayBillingCatalogDto> GetGooglePlayBillingCatalogAsync(CancellationToken ct = default)
        => SendAsync<GooglePlayBillingCatalogDto>(
            HttpMethod.Get,
            "api/billing/google-play/catalog",
            null,
            authenticated: true,
            ct);

    public Task<GooglePlayPurchaseVerificationDto> VerifyGooglePlayPurchaseAsync(
        string purchaseToken,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purchaseToken);
        var body = JsonSerializer.Serialize(new { purchaseToken }, JsonOptions);
        return SendAsync<GooglePlayPurchaseVerificationDto>(
            HttpMethod.Post,
            "api/billing/google-play/verify",
            new StringContent(body, Encoding.UTF8, "application/json"),
            authenticated: true,
            ct);
    }

    public Task<ReferralRedemptionDto> RedeemReferralCodeAsync(string code, CancellationToken ct = default)
    {
        var body = JsonSerializer.Serialize(new { code }, JsonOptions);
        return SendAsync<ReferralRedemptionDto>(HttpMethod.Post, "api/billing/referrals/redeem",
            new StringContent(body, Encoding.UTF8, "application/json"), authenticated: true, ct);
    }
    public Task<LegalAgreementAcceptanceStatusDto> GetLegalAgreementAcceptanceStatusAsync(CancellationToken ct = default)
        => SendAsync<LegalAgreementAcceptanceStatusDto>(HttpMethod.Get, "api/legal/acceptance",
            null, authenticated: true, ct);

    public Task<LegalAgreementAcceptanceDto> RecordLegalAgreementAcceptanceAsync(string appVersion, CancellationToken ct = default)
    {
        var body = JsonSerializer.Serialize(new { accepted = true, appVersion }, JsonOptions);
        return SendAsync<LegalAgreementAcceptanceDto>(HttpMethod.Post, "api/legal/acceptance",
            new StringContent(body, Encoding.UTF8, "application/json"), authenticated: true, ct);
    }
    private async Task<T> SendAsync<T>(
        HttpMethod method, string path, HttpContent? content, bool authenticated, CancellationToken ct)
    {
        var requestUri = new Uri(ApiBaseUri, path);
        var elapsed = Stopwatch.StartNew();
        _diagnostics.RecordCheckpoint($"AUTH onboarding API request preparing; method={method.Method}; host={requestUri.Host}; authenticated={authenticated}");
        using var request = new HttpRequestMessage(method, requestUri) { Content = content };
        request.Headers.Accept.ParseAdd("application/json");

        if (authenticated)
        {
            var token = await _auth.GetAccessTokenAsync(ct);
            if (string.IsNullOrWhiteSpace(token))
                throw new FamilyApiException(HttpStatusCode.Unauthorized, "Sign in before continuing.");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            _diagnostics.RecordCheckpoint("AUTH onboarding API bearer token attached; value omitted");
        }

        var network = "unavailable";
        try { network = Connectivity.Current.NetworkAccess.ToString(); }
        catch (Exception ex) { network = $"unavailable:{ex.GetType().Name}"; }
        _diagnostics.RecordCheckpoint($"AUTH onboarding API request starting; network={network}; timeout_seconds=30");

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            _diagnostics.RecordCheckpoint($"AUTH onboarding API response headers received; http_status={(int)response.StatusCode}; elapsed_ms={elapsed.ElapsedMilliseconds}");
        if (!response.IsSuccessStatusCode)
        {
            var responseBody = await response.Content.ReadAsStringAsync(timeout.Token);
            var serverMessage = FamilyApiErrorParser.GetMessage(
                response.StatusCode, responseBody, "FamilyOS could not complete onboarding.");
            var message = serverMessage;
            _diagnostics.RecordCheckpoint($"AUTH onboarding API rejected; http_status={(int)response.StatusCode}; response_body_available={!string.IsNullOrWhiteSpace(responseBody)}");
            throw new FamilyApiException(response.StatusCode, message);
        }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            var result = await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, timeout.Token);
            _diagnostics.RecordCheckpoint($"AUTH onboarding API response parsed; elapsed_ms={elapsed.ElapsedMilliseconds}");
            return result ?? throw new InvalidOperationException("The FamilyOS API returned an empty onboarding response.");
        }
        catch (OperationCanceledException ex)
        {
            var reason = ct.IsCancellationRequested ? "caller_cancelled" : "30_second_client_timeout";
            _diagnostics.RecordCheckpoint($"AUTH onboarding API cancelled; reason={reason}; exception={ex.GetType().Name}; elapsed_ms={elapsed.ElapsedMilliseconds}");
            throw;
        }
        catch (Exception ex)
        {
            var http = FindException<HttpRequestException>(ex);
            var web = FindException<WebException>(ex);
            var socket = FindException<SocketException>(ex);
            var webResponse = web?.Response as HttpWebResponse;
            var exceptionChain = GetExceptionTypeChain(ex);
            _diagnostics.RecordCheckpoint(
                $"AUTH onboarding API transport failed; exception_chain={exceptionChain}; " +
                $"http_request_error={http?.HttpRequestError.ToString() ?? "none"}; " +
                $"web_exception_status={web?.Status.ToString() ?? "none"}; " +
                $"web_response_status={(webResponse is null ? "none" : ((int)webResponse.StatusCode).ToString())}; " +
                $"socket_error={socket?.SocketErrorCode.ToString() ?? "none"}; " +
                $"elapsed_ms={elapsed.ElapsedMilliseconds}");
            throw;
        }
    }

    private static TException? FindException<TException>(Exception exception)
        where TException : Exception
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is TException match) return match;
        }

        return null;
    }

    private static string GetExceptionTypeChain(Exception exception)
    {
        var types = new List<string>();
        for (Exception? current = exception; current is not null; current = current.InnerException)
            types.Add(current.GetType().Name);
        return string.Join(">", types);
    }

    private static string NormalizeCode(string code)
        => (code ?? string.Empty).Trim().ToUpperInvariant().Replace(" ", string.Empty);
}

public sealed record RegisterAccountResponse(string Message);

public sealed record InvitePreviewDto(string Code, string FamilyName, string Role, DateTime ExpiresAtUtc, bool IsOpen);


public sealed record GooglePlayBillingCatalogDto(
    string PackageName,
    IReadOnlyList<GooglePlayCatalogProductDto> Products);

public sealed record GooglePlayCatalogProductDto(
    string ProductId,
    string[] Entitlements,
    string? MonthlyBasePlanId,
    string? AnnualBasePlanId,
    string[] BasePlanIds,
    string[] PublicOfferIds,
    string? TrialOfferId);

public sealed record GooglePlayPurchaseVerificationDto(
    bool Verified,
    string SubscriptionState,
    string ProductId,
    DateTimeOffset ExpiresAtUtc,
    string[] Entitlements);

public sealed record LegalAgreementAcceptanceDto(
    DateTime AcceptedAtUtc,
    string TermsVersion,
    string PrivacyPolicyVersion,
    string EndUserLicenseAgreementVersion,
    string SubscriptionBillingTermsVersion,
    string AcceptableUsePolicyVersion);

public sealed record LegalAgreementAcceptanceStatusDto(
    bool IsAccepted,
    DateTime? AcceptedAtUtc,
    string TermsVersion,
    string PrivacyPolicyVersion,
    string EndUserLicenseAgreementVersion,
    string SubscriptionBillingTermsVersion,
    string AcceptableUsePolicyVersion);

public sealed record ReferralRedemptionDto(bool Redeemed, string CodeName, bool LifetimeFullAccess, DateTime RedeemedAtUtc);
