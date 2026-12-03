using FamilyOS.Maui.Configuration;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace FamilyOS.Maui.Services;

/// <summary>Authenticated access to the existing request workflow endpoints.</summary>
public sealed class RequestsApiClient
{
    private static readonly Uri ApiBaseUri = FamilyOsEndpointConfiguration.Current.ApiBaseUri;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    private readonly IAuthSessionService _auth;

    public RequestsApiClient(HttpClient http, IAuthSessionService auth)
    {
        _http = http;
        _auth = auth;
    }

    public Task<List<FamilyRequestDto>> GetMineAsync(CancellationToken ct = default)
        => SendAsync<List<FamilyRequestDto>>(HttpMethod.Get, "api/requests/mine", null, ct);

    public Task<List<FamilyRequestDto>> GetApprovalQueueAsync(CancellationToken ct = default)
        => SendAsync<List<FamilyRequestDto>>(HttpMethod.Get, "api/requests/approval-queue", null, ct);

    public Task<List<RequestTypeOptionDto>> GetTypesAsync(CancellationToken ct = default)
        => SendAsync<List<RequestTypeOptionDto>>(HttpMethod.Get, "api/requests/types", null, ct);

    public Task<FamilyRequestDto> GetAsync(Guid id, CancellationToken ct = default)
        => SendAsync<FamilyRequestDto>(HttpMethod.Get, $"api/requests/{id:D}", null, ct);

    public Task<ExecutionPlanDto> GenerateExecutionPlanAsync(Guid requestId, CancellationToken ct = default)
        => SendAsync<ExecutionPlanDto>(HttpMethod.Post, $"api/requests/{requestId:D}/execution-plan", null, ct);

    public Task<ExecutionPlanDto> GetExecutionPlanAsync(Guid planId, CancellationToken ct = default)
        => SendAsync<ExecutionPlanDto>(HttpMethod.Get, $"api/execution-plans/{planId:D}", null, ct);

    public Task<ExecutionPlanDto> CommitExecutionPlanAsync(Guid planId, List<Guid> deselectedItemIds, CancellationToken ct = default)
    {
        var body = JsonSerializer.Serialize(new { deselectedItemIds }, JsonOptions);
        return SendAsync<ExecutionPlanDto>(HttpMethod.Post, $"api/requests/execution-plans/{planId:D}/commit",
            new StringContent(body, Encoding.UTF8, "application/json"), ct);
    }

    public Task<FamilyRequestDto> CreateAsync(string type, string title, Dictionary<string, object?> answers,
        decimal? amount = null, DateTime? neededBy = null, CancellationToken ct = default)
    {
        var body = JsonSerializer.Serialize(new { type, title, answers, amount, neededBy }, JsonOptions);
        return SendAsync<FamilyRequestDto>(HttpMethod.Post, "api/requests",
            new StringContent(body, Encoding.UTF8, "application/json"), ct);
    }

    public Task<FamilyRequestDto> UpdateDraftAsync(Guid id, string title, Dictionary<string, object?> answers,
        decimal? amount = null, DateTime? neededBy = null, CancellationToken ct = default)
    {
        var body = JsonSerializer.Serialize(new { title, answers, amount, neededBy }, JsonOptions);
        return SendAsync<FamilyRequestDto>(HttpMethod.Put, $"api/requests/{id:D}",
            new StringContent(body, Encoding.UTF8, "application/json"), ct);
    }

    public Task<PolicyEvaluationDto> GetPolicyAsync(Guid id, CancellationToken ct = default)
        => SendAsync<PolicyEvaluationDto>(HttpMethod.Get, $"api/requests/{id:D}/policy", null, ct);

    public Task<FamilyRequestDto> OverridePolicyAsync(Guid id, bool approve, string? reason = null,
        bool conditional = false, CancellationToken ct = default)
    {
        var body = JsonSerializer.Serialize(new { approve, reason, conditional }, JsonOptions);
        return SendAsync<FamilyRequestDto>(HttpMethod.Post, $"api/requests/{id:D}/override-policy",
            new StringContent(body, Encoding.UTF8, "application/json"), ct);
    }

    public Task<List<RequestConditionDto>> GetConditionsAsync(Guid id, CancellationToken ct = default)
        => SendAsync<List<RequestConditionDto>>(HttpMethod.Get, $"api/conditions/by-request/{id:D}", null, ct);

    public Task<RequestConditionDto> CreateConditionAsync(Guid requestId, string name, string description, string logicGroup = "All", CancellationToken ct = default)
    {
        var body = JsonSerializer.Serialize(new { name, type = "Manual", requestId, taskId = (Guid?)null,
            description, deadlineUtc = (DateTime?)null, logicGroup, groupOrder = 0 }, JsonOptions);
        return SendAsync<RequestConditionDto>(HttpMethod.Post, "api/conditions",
            new StringContent(body, Encoding.UTF8, "application/json"), ct);
    }

    public Task<RequestConditionDto> SatisfyConditionAsync(Guid id, CancellationToken ct = default)
        => SendAsync<RequestConditionDto>(HttpMethod.Post, $"api/conditions/{id:D}/satisfy", null, ct);

    public Task<List<RequestHistoryEntryDto>> GetHistoryAsync(Guid id, CancellationToken ct = default)
        => SendAsync<List<RequestHistoryEntryDto>>(HttpMethod.Get, $"api/requests/{id:D}/history", null, ct);

    public Task<FamilyRequestDto> AskQuestionAsync(Guid id, string questionText, CancellationToken ct = default)
    {
        var body = JsonSerializer.Serialize(new { questionText }, JsonOptions);
        return SendAsync<FamilyRequestDto>(HttpMethod.Post, $"api/requests/{id:D}/ask-question",
            new StringContent(body, Encoding.UTF8, "application/json"), ct);
    }

    public Task<FamilyRequestDto> AnswerQuestionAsync(Guid id, Guid questionId, string answer, CancellationToken ct = default)
    {
        var body = JsonSerializer.Serialize(new { questionId, answer }, JsonOptions);
        return SendAsync<FamilyRequestDto>(HttpMethod.Post, $"api/requests/{id:D}/answer",
            new StringContent(body, Encoding.UTF8, "application/json"), ct);
    }

    public Task<FamilyRequestDto> RunActionAsync(Guid id, string action, string? reason = null, CancellationToken ct = default)
    {
        var body = action switch
        {
            "approve" => JsonSerializer.Serialize(new { conditional = false }, JsonOptions),
            "conditional-approve" => JsonSerializer.Serialize(new { conditional = true }, JsonOptions),
            "deny" => JsonSerializer.Serialize(new { reason = string.IsNullOrWhiteSpace(reason) ? "Not approved" : reason }, JsonOptions),
            "cancel" => JsonSerializer.Serialize(new { reason }, JsonOptions),
            _ => "{}"
        };
        var allowed = new[] { "submit", "approve", "conditional-approve", "deny", "cancel" };
        if (!allowed.Contains(action, StringComparer.Ordinal))
            throw new ArgumentOutOfRangeException(nameof(action), "Unsupported request action.");
        var content = action == "submit" ? null : new StringContent(body, Encoding.UTF8, "application/json");
        var route = action == "conditional-approve" ? "approve" : action;
        return SendAsync<FamilyRequestDto>(HttpMethod.Post, $"api/requests/{id:D}/{route}", content, ct);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, HttpContent? content, CancellationToken ct)
    {
        var token = await _auth.GetAccessTokenAsync(ct);
        if (string.IsNullOrWhiteSpace(token))
            throw new FamilyApiException(HttpStatusCode.Unauthorized, "Sign in to view family requests.");

        using var request = new HttpRequestMessage(method, new Uri(ApiBaseUri, path)) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);

        if (!response.IsSuccessStatusCode)
        {
            var message = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Your session has expired. Sign in again.",
                HttpStatusCode.Forbidden => "Your family role does not allow that request action.",
                HttpStatusCode.NotFound => "That request could not be found.",
                HttpStatusCode.Conflict => "This request changed before the action could be saved. Refresh and try again.",
                _ => $"FamilyOS could not complete the request action (HTTP {(int)response.StatusCode})."
            };
            var detail = await response.Content.ReadAsStringAsync(timeout.Token);
            if (!string.IsNullOrWhiteSpace(detail))
            {
                try
                {
                    using var document = JsonDocument.Parse(detail);
                    var root = document.RootElement;
                    var serverMessage = root.TryGetProperty("detail", out var detailValue) && detailValue.ValueKind == JsonValueKind.String ? detailValue.GetString()
                        : root.TryGetProperty("error", out var errorValue) && errorValue.ValueKind == JsonValueKind.String ? errorValue.GetString()
                        : root.TryGetProperty("message", out var messageValue) && messageValue.ValueKind == JsonValueKind.String ? messageValue.GetString()
                        : root.TryGetProperty("title", out var titleValue) && titleValue.ValueKind == JsonValueKind.String ? titleValue.GetString()
                        : null;
                    if (!string.IsNullOrWhiteSpace(serverMessage))
                        message = $"{message} {serverMessage}";
                }
                catch (JsonException)
                {
                    if (detail.Length <= 240)
                        message = $"{message} {detail}";
                }
            }
            throw new FamilyApiException(response.StatusCode, message);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        var result = await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, timeout.Token);
        return result ?? throw new InvalidOperationException("The FamilyOS API returned an empty request response.");
    }
}

public sealed record FamilyRequestDto(
    Guid Id, string Type, string Status, string Title, string? Summary,
    decimal? Amount, DateTime? NeededByUtc, Guid RequesterMemberId, string RequesterName,
    Guid? CurrentApproverMemberId, string? DenialReason, DateTime CreatedAtUtc,
    Dictionary<string, JsonElement>? Answers = null, Guid? ExecutionPlanId = null,
    List<PendingRequestQuestionDto>? PendingQuestions = null);

public sealed record PendingRequestQuestionDto(Guid Id, string QuestionText, bool IsAnswered, string? Answer);


public sealed record RequestTypeOptionDto(Guid Id, string Code, string Name, string? Description, List<JsonElement> Questions);

public sealed record ExecutionPlanDto(Guid Id, Guid RequestId, string Status, List<ExecutionItemDto> Items);
public sealed record ExecutionItemDto(Guid Id, string Type, string Title, Guid? AssigneeMemberId, bool IsSelected, Guid? ResultingEntityId);

public sealed record RequestHistoryEntryDto(Guid Id, string Status, Guid ActorMemberId, string ActorName, string Detail, DateTime TimestampUtc);
public sealed record PolicyEvaluationDto(bool IsAllowed, bool RequiresOwner, bool AutoApproved, string Explanation);

public sealed record RequestConditionDto(Guid Id, Guid? RequestId, Guid? TaskId, string Name, string? Description,
    string Type, string Status, string LogicGroup, int GroupOrder, DateTime? DeadlineUtc,
    Guid? SatisfiedByMemberId, DateTime? SatisfiedAtUtc);
