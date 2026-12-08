using FamilyOS.Maui.Services.Api;
using FamilyOS.Maui.Configuration;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace FamilyOS.Maui.Services;

/// <summary>Budget envelopes, accounts, bills, and allowances against /api/finance.</summary>
public sealed class FinanceApiClient
{
    private static readonly Uri ApiBaseUri = FamilyOsEndpointConfiguration.Current.ApiBaseUri;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    private readonly IAuthSessionService _auth;

    public FinanceApiClient(HttpClient http, IAuthSessionService auth)
    {
        _http = http;
        _auth = auth;
    }

    // ── Envelopes ─────────────────────────────────────────────────────────────

    public Task<List<BudgetEnvelopeDto>> ListEnvelopesAsync(bool includeArchived = false, CancellationToken ct = default) =>
        GetAsync<List<BudgetEnvelopeDto>>($"api/finance/envelopes?includeArchived={includeArchived.ToString().ToLowerInvariant()}", ct);

    public Task<List<LedgerEntryDto>> GetLedgerAsync(Guid envelopeId, int take = 40, CancellationToken ct = default) =>
        GetAsync<List<LedgerEntryDto>>($"api/finance/envelopes/{envelopeId}/ledger?take={take}", ct);

    public Task<BudgetEnvelopeDto> CreateEnvelopeAsync(
        string name,
        string? category = null,
        long initialFundMinor = 0,
        string backingKind = "Cash",
        Guid? physicalAccountId = null,
        Guid? ownerMemberId = null,
        CancellationToken ct = default) =>
        PostAsync<BudgetEnvelopeDto>("api/finance/envelopes", new
        {
            name,
            category,
            initialFundMinor,
            backingKind,
            physicalAccountId,
            ownerMemberId
        }, ct);

    public Task<BudgetEnvelopeDto> RenameAsync(Guid id, string name, CancellationToken ct = default) =>
        PutAsync<BudgetEnvelopeDto>($"api/finance/envelopes/{id}/name", new { name }, ct);

    public Task<BudgetEnvelopeDto> SetBackingAsync(Guid id, string backingKind, Guid? physicalAccountId = null, CancellationToken ct = default) =>
        PutAsync<BudgetEnvelopeDto>($"api/finance/envelopes/{id}/backing", new { backingKind, physicalAccountId }, ct);

    public Task<BudgetEnvelopeDto> FundAsync(Guid id, long amountMinor, string? memo = null, CancellationToken ct = default) =>
        PostAsync<BudgetEnvelopeDto>($"api/finance/envelopes/{id}/fund", new { amountMinor, memo }, ct);

    public Task<BudgetEnvelopeDto> ExpenseAsync(Guid id, long amountMinor, string? memo = null, string? externalRef = null, CancellationToken ct = default) =>
        PostAsync<BudgetEnvelopeDto>($"api/finance/envelopes/{id}/expense", new { amountMinor, memo, externalRef }, ct);

    public Task TransferAsync(Guid sourceEnvelopeId, Guid targetEnvelopeId, long amountMinor, string? memo = null, CancellationToken ct = default) =>
        PostAsync<object>("api/finance/transfers", new { sourceEnvelopeId, targetEnvelopeId, amountMinor, memo }, ct);

    public Task ArchiveAsync(Guid id, CancellationToken ct = default) =>
        PostAsync<object>($"api/finance/envelopes/{id}/archive", new { }, ct);

    // ── Savings goals ─────────────────────────────────────────────────────────

    public Task<List<SavingsGoalDto>> ListSavingsGoalsAsync(bool includeArchived = false, Guid? ownerMemberId = null, CancellationToken ct = default) =>
        GetAsync<List<SavingsGoalDto>>($"api/finance/savings-goals?includeArchived={includeArchived.ToString().ToLowerInvariant()}&ownerMemberId={ownerMemberId}", ct);

    public Task<SavingsGoalDto> CreateSavingsGoalAsync(Guid ownerMemberId, Guid envelopeId, string name, long targetAmountMinor, CancellationToken ct = default) =>
        PostAsync<SavingsGoalDto>("api/finance/savings-goals", new { ownerMemberId, envelopeId, name, targetAmountMinor }, ct);

    public Task<SavingsGoalDto> UpdateSavingsGoalAsync(Guid id, string name, long targetAmountMinor, CancellationToken ct = default) =>
        PutAsync<SavingsGoalDto>($"api/finance/savings-goals/{id}", new { name, targetAmountMinor }, ct);

    public Task ArchiveSavingsGoalAsync(Guid id, CancellationToken ct = default) =>
        PostAsync<object>($"api/finance/savings-goals/{id}/archive", new { }, ct);

    // ── Physical accounts ─────────────────────────────────────────────────────

    public Task<List<PhysicalAccountDto>> ListAccountsAsync(bool includeArchived = false, CancellationToken ct = default) =>
        GetAsync<List<PhysicalAccountDto>>($"api/finance/accounts?includeArchived={includeArchived.ToString().ToLowerInvariant()}", ct);

    public Task<PhysicalAccountDto> CreateAccountAsync(
        string name,
        string accountType = "Checking",
        long initialBalanceMinor = 0,
        string? institution = null,
        string? lastFour = null,
        bool isIncomeAccount = false,
        string? notes = null,
        CancellationToken ct = default) =>
        PostAsync<PhysicalAccountDto>("api/finance/accounts", new
        {
            name,
            accountType,
            initialBalanceMinor,
            institution,
            lastFour,
            isIncomeAccount,
            notes
        }, ct);

    public Task<PhysicalAccountDto> RecordIncomeAsync(
        Guid accountId,
        long amountMinor,
        string? memo = null,
        Guid? allocateToEnvelopeId = null,
        CancellationToken ct = default) =>
        PostAsync<PhysicalAccountDto>($"api/finance/accounts/{accountId}/income",
            new { amountMinor, memo, allocateToEnvelopeId }, ct);

    public Task<PhysicalAccountDto> SetAccountBalanceAsync(Guid accountId, long balanceMinor, CancellationToken ct = default) =>
        PutAsync<PhysicalAccountDto>($"api/finance/accounts/{accountId}/balance", new { balanceMinor }, ct);

    public Task ArchiveAccountAsync(Guid accountId, CancellationToken ct = default) =>
        PostAsync<object>($"api/finance/accounts/{accountId}/archive", new { }, ct);

    // ── Bills ─────────────────────────────────────────────────────────────────

    public Task<List<BillDto>> ListBillsAsync(bool includeEnded = false, CancellationToken ct = default) =>
        GetAsync<List<BillDto>>($"api/finance/bills?includeEnded={includeEnded.ToString().ToLowerInvariant()}", ct);

    public Task<BillDto> CreateBillAsync(
        string name,
        long amountMinor,
        string cadence,
        Guid envelopeId,
        Guid? physicalAccountId = null,
        string? payee = null,
        string? notes = null,
        bool autoPay = false,
        CancellationToken ct = default) =>
        PostAsync<BillDto>("api/finance/bills", new
        {
            name,
            amountMinor,
            cadence,
            envelopeId,
            physicalAccountId,
            payee,
            notes,
            autoPay
        }, ct);

    public Task<BillDto> PayBillAsync(Guid billId, long? actualAmountMinor = null, string? memo = null, CancellationToken ct = default) =>
        PostAsync<BillDto>($"api/finance/bills/{billId}/pay", new { actualAmountMinor, memo }, ct);

    public Task<BillDto> PauseBillAsync(Guid id, CancellationToken ct = default) =>
        PostAsync<BillDto>($"api/finance/bills/{id}/pause", new { }, ct);

    public Task<BillDto> ResumeBillAsync(Guid id, CancellationToken ct = default) =>
        PostAsync<BillDto>($"api/finance/bills/{id}/resume", new { }, ct);

    public Task<BillDto> EndBillAsync(Guid id, CancellationToken ct = default) =>
        PostAsync<BillDto>($"api/finance/bills/{id}/end", new { }, ct);

    public Task<BillDto> SetBillEnvelopeAsync(Guid billId, Guid envelopeId, CancellationToken ct = default) =>
        PutAsync<BillDto>($"api/finance/bills/{billId}/envelope", new { envelopeId }, ct);

    // ── Allowances ────────────────────────────────────────────────────────────

    public Task<List<AllowanceDto>> ListAllowancesAsync(bool includeEnded = false, CancellationToken ct = default) =>
        GetAsync<List<AllowanceDto>>($"api/finance/allowances?includeEnded={includeEnded.ToString().ToLowerInvariant()}", ct);

    public Task<AllowanceDto> CreateAllowanceAsync(
        string name,
        Guid beneficiaryMemberId,
        Guid targetEnvelopeId,
        long amountMinor,
        string cadence,
        Guid? sourceEnvelopeId = null,
        bool requiresApproval = false,
        string? notes = null,
        CancellationToken ct = default) =>
        PostAsync<AllowanceDto>("api/finance/allowances", new
        {
            name,
            beneficiaryMemberId,
            targetEnvelopeId,
            amountMinor,
            cadence,
            sourceEnvelopeId,
            requiresApproval,
            notes
        }, ct);

    public Task<AllowanceDto> PauseAllowanceAsync(Guid id, CancellationToken ct = default) =>
        PostAsync<AllowanceDto>($"api/finance/allowances/{id}/pause", new { }, ct);

    public Task<AllowanceDto> ResumeAllowanceAsync(Guid id, CancellationToken ct = default) =>
        PostAsync<AllowanceDto>($"api/finance/allowances/{id}/resume", new { }, ct);

    public Task<AllowanceDto> EndAllowanceAsync(Guid id, CancellationToken ct = default) =>
        PostAsync<AllowanceDto>($"api/finance/allowances/{id}/end", new { }, ct);

    public Task<AllowanceDto> SetAllowanceSourceAsync(Guid id, Guid? sourceEnvelopeId, CancellationToken ct = default) =>
        PutAsync<AllowanceDto>($"api/finance/allowances/{id}/source", new { sourceEnvelopeId }, ct);

    public async Task<int> ApplyDueAllowancesAsync(CancellationToken ct = default)
    {
        var result = await PostAsync<ApplyDueResult>("api/finance/allowances/apply-due", new { }, ct);
        return result.Applied;
    }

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

    private async Task<T> PutAsync<T>(string relative, object body, CancellationToken ct)
    {
        using var request = await AuthorizedAsync(HttpMethod.Put, relative, ct);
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
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            var message = FamilyApiErrorParser.GetMessage(
                response.StatusCode, body, "FamilyOS could not complete the finance request.");
            throw new FamilyApiException(response.StatusCode, message);
        }

        if (typeof(T) == typeof(object))
            return default!;

        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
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
    DateTime CreatedAtUtc,
    string BackingKind = "Cash",
    Guid? PhysicalAccountId = null);

public sealed record SavingsGoalDto(
    Guid Id,
    Guid OwnerMemberId,
    Guid EnvelopeId,
    string Name,
    long TargetAmountMinor,
    long CurrentAmountMinor,
    string Currency,
    decimal ProgressPercent,
    bool IsAchieved,
    bool IsArchived);

public sealed record PhysicalAccountDto(
    Guid Id,
    string Name,
    string AccountType,
    string Status,
    string? Institution,
    string? LastFour,
    long BalanceMinor,
    decimal BalanceUsd,
    bool IsIncomeAccount,
    string? Notes,
    Guid CreatedByMemberId,
    DateTime CreatedAtUtc);

public sealed record BillDto(
    Guid Id,
    string Name,
    string? Payee,
    string? Notes,
    long AmountMinor,
    decimal AmountUsd,
    string Cadence,
    string Status,
    Guid EnvelopeId,
    Guid? PhysicalAccountId,
    DateTime StartUtc,
    DateTime? NextDueUtc,
    DateTime? LastPaidUtc,
    DateTime? EndUtc,
    bool AutoPay);

public sealed record LedgerEntryDto(
    Guid Id,
    Guid EnvelopeId,
    string Kind,
    long AmountMinor,
    long BalanceAfterMinor,
    Guid ActorMemberId,
    string? Memo,
    Guid? RelatedEnvelopeId,
    Guid? CorrelationId,
    Guid? RelatedAllowanceId,
    DateTime OccurredAtUtc);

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
