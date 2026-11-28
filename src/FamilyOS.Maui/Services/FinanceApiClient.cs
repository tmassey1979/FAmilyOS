using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace FamilyOS.Maui.Services;

/// <summary>Budget envelopes and allowances against /api/finance.</summary>
public sealed class FinanceApiClient
{
    private static readonly Uri ApiBaseUri = new("https://api.18.226.226.118.sslip.io/");
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    private readonly IAuthSessionService _auth;

    public FinanceApiClient(HttpClient http, IAuthSessionService auth)
    {
        _http = http;
        _auth = auth;
    }

    public Task<List<BudgetEnvelopeDto>> ListEnvelopesAsync(bool includeArchived = false, CancellationToken ct = default) =>
        GetAsync<List<BudgetEnvelopeDto>>($"api/finance/envelopes?includeArchived={includeArchived.ToString().ToLowerInvariant()}", ct);

    public Task<List<AllowanceDto>> ListAllowancesAsync(bool includeEnded = false, CancellationToken ct = default) =>
        GetAsync<List<AllowanceDto>>($"api/finance/allowances?includeEnded={includeEnded.ToString().ToLowerInvariant()}", ct);

    public Task<BudgetEnvelopeDto> CreateEnvelopeAsync(string name, string? category = null, long initialFundMinor = 0, CancellationToken ct = default) =>
        PostAsync<BudgetEnvelopeDto>("api/finance/envelopes", new
        {
            name,
            category,
            initialFundMinor
        }, ct);

    public Task<BudgetEnvelopeDto> FundAsync(Guid id, long amountMinor, string? memo = null, CancellationToken ct = default) =>
        PostAsync<BudgetEnvelopeDto>($"api/finance/envelopes/{id}/fund", new { amountMinor, memo }, ct);

    public Task<int> ApplyDueAllowancesAsync(CancellationToken ct = default) =>
        PostAsync<ApplyDueResult>("api/finance/allowances/apply-due", new { }, ct)
            .ContinueWith(t => t.Result.Applied, ct, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default)
            .Unwrap();

    private async Task<T> GetAsync<T>(string relative, CancellationToken ct)
    {
        using var request = await AuthorizedAsync(HttpMethod.Get, relative, ct);
        return await SendAsync<T>(request, ct);
    }

    private async Task<T> PostAsync<T>(string relative, object body, CancellationToken ct)
    {
        using var request = await AuthorizedAsync(HttpMethod.Post, relative, ct);
        request.Content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
        return await SendAsync<T>(request, ct);
    }

    private async Task<HttpRequestMessage> AuthorizedAsync(HttpMethod method, string relative, CancellationToken ct)
    {
        var token = await _auth.GetAccessTokenAsync(ct);
        if (string.IsNullOrWhiteSpace(token))
            throw new FamilyApiException(HttpStatusCode.Unauthorized, "Sign in to view household budgets.");

        var request = new HttpRequestMessage(method, new Uri(ApiBaseUri, relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json");
        return request;
    }

    private async Task<T> SendAsync<T>(HttpRequestMessage request, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if (!response.IsSuccessStatusCode)
        {
            var message = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Your session has expired. Sign in again.",
                HttpStatusCode.Forbidden => "Your account cannot manage this household budget.",
                _ => $"FamilyOS could not load finance (HTTP {(int)response.StatusCode})."
            };
            throw new FamilyApiException(response.StatusCode, message);
        }

        if (typeof(T) == typeof(object) || response.StatusCode == HttpStatusCode.NoContent)
            return default!;

        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        if (typeof(T) == typeof(ApplyDueResult))
        {
            var result = await JsonSerializer.DeserializeAsync<ApplyDueResult>(stream, JsonOptions, timeout.Token)
                ?? new ApplyDueResult(0);
            return (T)(object)result;
        }

        var data = await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, timeout.Token);
        if (data is null)
            throw new InvalidOperationException("The FamilyOS finance API returned an empty response.");
        return data;
    }

    private sealed record ApplyDueResult(int Applied);
}

public sealed record BudgetEnvelopeDto(
    Guid Id,
    string Name,
    string? Category,
    string? Notes,
    long BalanceMinor,
    decimal BalanceUsd,
    string Currency,
    string Status,
    Guid? OwnerMemberId,
    Guid CreatedByMemberId,
    DateTime CreatedAtUtc);

public sealed record AllowanceDto(
    Guid Id,
    string Name,
    Guid BeneficiaryMemberId,
    Guid TargetEnvelopeId,
    Guid? SourceEnvelopeId,
    long AmountMinor,
    decimal AmountUsd,
    string Cadence,
    string Status,
    DateTime StartUtc,
    DateTime? NextPayoutUtc,
    DateTime? LastPayoutUtc,
    DateTime? EndUtc,
    bool RequiresApproval,
    string? Notes);
