using FamilyOS.Maui.Configuration;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace FamilyOS.Maui.Services;

/// <summary>Authenticated meal planning and recipe operations using existing API contracts.</summary>
public sealed class MealsApiClient
{
    private static readonly Uri ApiBaseUri = FamilyOsEndpointConfiguration.Current.ApiBaseUri;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    private readonly IAuthSessionService _auth;

    public MealsApiClient(HttpClient http, IAuthSessionService auth)
    {
        _http = http;
        _auth = auth;
    }

    public Task<MealPlanDto> GetWeekAsync(DateTime weekStartUtc, CancellationToken ct = default)
        => SendAsync<MealPlanDto>(HttpMethod.Get,
            $"api/meals/week?weekStart={Uri.EscapeDataString(weekStartUtc.ToUniversalTime().ToString("O"))}", null, ct);

    public Task<List<MealNominationDto>> GetNominationsAsync(DateTime weekStartUtc, CancellationToken ct = default)
        => SendAsync<List<MealNominationDto>>(HttpMethod.Get,
            $"api/meals/nominations?weekStart={Uri.EscapeDataString(weekStartUtc.ToUniversalTime().ToString("O"))}", null, ct);

    public Task<MealNominationDto> NominateMealAsync(NominateMealDto body, CancellationToken ct = default)
        => SendAsync<MealNominationDto>(HttpMethod.Post, "api/meals/nominations", JsonContent(body), ct);

    public Task VoteForMealAsync(Guid id, bool voted, CancellationToken ct = default)
        => SendNoContentAsync(voted ? HttpMethod.Delete : HttpMethod.Put,
            $"api/meals/nominations/{id:D}/vote", ct);

    public Task<MealNominationDto> DecideNominationAsync(Guid id, DecideMealNominationDto body, CancellationToken ct = default)
        => SendAsync<MealNominationDto>(HttpMethod.Post, $"api/meals/nominations/{id:D}/decision", JsonContent(body), ct);

    public Task<MealEntryDto> UpsertEntryAsync(MealEntryWriteDto body, CancellationToken ct = default)
        => SendAsync<MealEntryDto>(HttpMethod.Put, "api/meals/entries", JsonContent(body), ct);

    public Task RemoveEntryAsync(Guid id, CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Delete, $"api/meals/entries/{id:D}", ct);

    public Task<MealShoppingPreviewDto> GetShoppingPreviewAsync(DateTime weekStartUtc, DateTime? dayUtc = null, CancellationToken ct = default)
    {
        var scope = dayUtc is null
            ? $"weekStart={Uri.EscapeDataString(weekStartUtc.ToUniversalTime().ToString("O"))}"
            : $"day={Uri.EscapeDataString(dayUtc.Value.ToUniversalTime().ToString("O"))}";
        return SendAsync<MealShoppingPreviewDto>(HttpMethod.Get, $"api/meals/shopping-preview?{scope}", null, ct);
    }

    public Task<MealShoppingResultDto> AddWeekToShoppingAsync(DateTime weekStartUtc, CancellationToken ct = default)
        => SendAsync<MealShoppingResultDto>(HttpMethod.Post,
            $"api/meals/week/to-shopping?weekStart={Uri.EscapeDataString(weekStartUtc.ToUniversalTime().ToString("O"))}", null, ct);

    public Task<MealShoppingResultDto> AddDayToShoppingAsync(DateTime dayUtc, CancellationToken ct = default)
        => SendAsync<MealShoppingResultDto>(HttpMethod.Post,
            $"api/meals/day/to-shopping?day={Uri.EscapeDataString(dayUtc.ToUniversalTime().ToString("O"))}", null, ct);

    public Task<List<RecipeDto>> GetRecipesAsync(CancellationToken ct = default)
        => SendAsync<List<RecipeDto>>(HttpMethod.Get, "api/recipes", null, ct);

    public Task<RecipePageDto> GetRecipesPageAsync(int skip = 0, int take = 24, CancellationToken ct = default,
        string? search = null, string? tag = null, bool favoritesOnly = false)
    {
        var path = $"api/recipes/page?skip={Math.Max(0, skip)}&take={Math.Clamp(take, 1, 48)}";
        if (!string.IsNullOrWhiteSpace(search)) path += $"&q={Uri.EscapeDataString(search.Trim())}";
        if (!string.IsNullOrWhiteSpace(tag)) path += $"&tag={Uri.EscapeDataString(tag.Trim())}";
        if (favoritesOnly) path += "&favoritesOnly=true";
        return SendAsync<RecipePageDto>(HttpMethod.Get, path, null, ct);
    }

    public Task<List<RecipeMemberPreferenceDto>> GetRecipePreferencesAsync(IEnumerable<Guid> recipeIds, CancellationToken ct = default)
    {
        var ids = string.Join(",", recipeIds.Distinct().Take(48).Select(id => id.ToString("D")));
        return SendAsync<List<RecipeMemberPreferenceDto>>(HttpMethod.Get,
            $"api/recipes/preferences?recipeIds={Uri.EscapeDataString(ids)}", null, ct);
    }

    public Task<RecipeMemberPreferenceDto> SetRecipePreferenceAsync(Guid recipeId, RecipeMemberPreferenceWriteDto body, CancellationToken ct = default)
        => SendAsync<RecipeMemberPreferenceDto>(HttpMethod.Put,
            $"api/recipes/{recipeId:D}/preference", JsonContent(body), ct);

    public Task<List<IngredientCatalogDto>> SearchIngredientsAsync(string query, int limit = 25, CancellationToken ct = default, string? category = null, int skip = 0)
    {
        var path = $"api/ingredients/search?q={Uri.EscapeDataString(query ?? string.Empty)}&limit={Math.Clamp(limit, 1, 50)}&skip={Math.Max(0, skip)}";
        if (!string.IsNullOrWhiteSpace(category)) path += $"&category={Uri.EscapeDataString(category.Trim())}";
        return SendAsync<List<IngredientCatalogDto>>(HttpMethod.Get, path, null, ct);
    }

    public Task<IngredientCatalogDto> CreateIngredientAsync(CreateIngredientDto body, CancellationToken ct = default)
        => SendAsync<IngredientCatalogDto>(HttpMethod.Post, "api/ingredients", JsonContent(body), ct);

    public Task<StructuredRecipeDto> SaveStructuredRecipeAsync(StructuredRecipeWriteDto body, CancellationToken ct = default)
        => SendAsync<StructuredRecipeDto>(HttpMethod.Post, "api/recipes/structured", JsonContent(body), ct);

    public Task<RecipeImportPreviewDto> ImportRecipePreviewAsync(string url, CancellationToken ct = default)
        => SendAsync<RecipeImportPreviewDto>(HttpMethod.Post, "api/recipes/import-preview",
            JsonContent(new RecipeImportRequestDto(url)), ct);

    public Task<StructuredRecipeDto> GetRecipeDetailsAsync(Guid id, CancellationToken ct = default)
        => SendAsync<StructuredRecipeDto>(HttpMethod.Get, $"api/recipes/{id:D}/details", null, ct);

    public Task<RecipeDto> CreateRecipeAsync(RecipeWriteDto body, CancellationToken ct = default)
        => SendAsync<RecipeDto>(HttpMethod.Post, "api/recipes", JsonContent(body), ct);

    public Task DeleteRecipeAsync(Guid id, CancellationToken ct = default)
        => SendNoContentAsync(HttpMethod.Delete, $"api/recipes/{id:D}", ct);

    public Task<MealEntryDto> ApplyRecipeAsync(Guid id, ApplyRecipeDto body, CancellationToken ct = default)
        => SendAsync<MealEntryDto>(HttpMethod.Post, $"api/recipes/{id:D}/apply", JsonContent(body), ct);

    public Task<MealShoppingResultDto> AddRecipeToShoppingAsync(Guid id, int? targetServings = null, CancellationToken ct = default)
        => SendAsync<MealShoppingResultDto>(HttpMethod.Post, $"api/recipes/{id:D}/to-shopping",
            JsonContent(new RecipeShoppingDto(targetServings)), ct);

    private static StringContent JsonContent<T>(T value)
        => new(JsonSerializer.Serialize(value, JsonOptions), Encoding.UTF8, "application/json");

    private async Task<T> SendAsync<T>(HttpMethod method, string path, HttpContent? content, CancellationToken ct)
    {
        using var request = await CreateRequestAsync(method, path, content, ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        await EnsureSuccessAsync(response, timeout.Token);
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, timeout.Token)
            ?? throw new InvalidOperationException("The FamilyOS meals API returned an empty response.");
    }

    private async Task SendNoContentAsync(HttpMethod method, string path, CancellationToken ct)
    {
        using var request = await CreateRequestAsync(method, path, null, ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        await EnsureSuccessAsync(response, timeout.Token);
    }

    private async Task<HttpRequestMessage> CreateRequestAsync(HttpMethod method, string path, HttpContent? content, CancellationToken ct)
    {
        var token = await _auth.GetAccessTokenAsync(ct);
        if (string.IsNullOrWhiteSpace(token))
            throw new FamilyApiException(HttpStatusCode.Unauthorized, "Sign in to use family meal planning.");
        var request = new HttpRequestMessage(method, new Uri(ApiBaseUri, path)) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json");
        return request;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;
        var message = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Your session has expired. Sign in again.",
            HttpStatusCode.Forbidden => "Your account cannot access this household's meal plan.",
            HttpStatusCode.NotFound => "That meal or recipe could not be found.",
            _ => $"FamilyOS could not complete the meal request (HTTP {(int)response.StatusCode})."
        };
        try
        {
            var payload = await response.Content.ReadAsStringAsync(ct);
            using var document = JsonDocument.Parse(payload);
            foreach (var key in new[] { "detail", "error", "title" })
                if (document.RootElement.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(value.GetString()))
                {
                    message = value.GetString()!;
                    break;
                }
        }
        catch (JsonException) { }
        throw new FamilyApiException(response.StatusCode, message);
    }
}

public sealed record MealPlanDto(Guid Id, DateTime WeekStartUtc, string? Notes, List<MealEntryDto> Entries);
public sealed record MealEntryDto(Guid Id, DateTime DayUtc, string Slot, string DishName, string? Notes, string? IngredientsCsv, Guid? RecipeId = null);
public sealed record MealEntryWriteDto(DateTime DayUtc, string Slot, string DishName, string? Notes = null, string? IngredientsCsv = null, DateTime? WeekStartUtc = null, Guid? RecipeId = null, Guid? EntryId = null);
public sealed record RecipeDto(Guid Id, string Name, int Servings, string? IngredientsCsv, string? Instructions, bool IsBuiltIn = false, List<string>? Tags = null, string? Description = null, string? ImageUrl = null, string? SourceUrl = null, int? PrepMinutes = null, int? CookMinutes = null, string? Cuisine = null, string? Difficulty = null, List<string>? IngredientNames = null);
public sealed record RecipePageDto(List<RecipeDto> Items, int TotalCount, int Skip, int Take);
public sealed record RecipeMemberPreferenceDto(Guid RecipeId, Guid MemberId, string MemberName, string? Preference, bool IsFavorite, bool IsCurrentMember);
public sealed record RecipeMemberPreferenceWriteDto(string? Preference, bool IsFavorite);
public sealed record RecipeWriteDto(string Name, int? Servings = 4, string? IngredientsCsv = null, string? Instructions = null);
public sealed record ApplyRecipeDto(DateTime DayUtc, string Slot, DateTime? WeekStartUtc = null);
public sealed record RecipeShoppingDto(int? TargetServings = null);
public sealed record MealShoppingResultDto(int Added, int? TargetServings = null);
public sealed record IngredientCatalogDto(Guid Id, string Name, string Category, string? AliasesCsv, bool IsBuiltIn);

public sealed record CreateIngredientDto(string Name, string? Category = null, string? AliasesCsv = null);
public sealed record RecipeImportRequestDto(string Url);
public sealed record RecipeImportPreviewDto(string Name, string? Description, int Servings, List<string> Ingredients, List<string> Steps, List<string> Tags, int? PrepMinutes, int? CookMinutes, string? ImageUrl, string SourceUrl);
public sealed record StructuredRecipeIngredientWriteDto(Guid IngredientId, decimal? Quantity, string? Unit,
    string? PreparationNote, string? Section, int SortOrder);
public sealed record StructuredRecipeStepWriteDto(string Text, int? DurationMinutes = null);
public sealed record StructuredRecipeWriteDto(Guid? Id, string Name, int Servings,
    List<StructuredRecipeIngredientWriteDto> Ingredients, List<StructuredRecipeStepWriteDto> Steps, List<string> Tags,
    string? Description = null, string? ImageUrl = null, string? SourceUrl = null, int? PrepMinutes = null, int? CookMinutes = null, string? Cuisine = null, string? Difficulty = null);
public sealed record StructuredRecipeDto(Guid Id, string Name, int Servings, bool IsBuiltIn, string? LegacyIngredientsCsv,
    List<StructuredRecipeIngredientDto> Ingredients, List<StructuredRecipeStepDto> Steps, List<string> Tags,
    string? Description, string? ImageUrl, string? SourceUrl, int? PrepMinutes, int? CookMinutes, string? Cuisine, string? Difficulty);
public sealed record StructuredRecipeIngredientDto(Guid IngredientId, string Name, string Category, decimal? Quantity,
    string? Unit, string? PreparationNote, string? Section, int SortOrder);
public sealed record StructuredRecipeStepDto(int StepNumber, string Text, int? DurationMinutes);

public sealed record MealShoppingPreviewDto(string Scope, List<string> Items);

public sealed record MealNominationDto(Guid Id, string Title, Guid? RecipeId, string? Note, Guid ProposedByMemberId, string Status, int VoteCount, bool HasVoted, DateTime? PlannedDayUtc, string? PlannedSlot);
public sealed record NominateMealDto(string Title, DateTime? WeekStartUtc = null, Guid? RecipeId = null, string? Note = null);
public sealed record DecideMealNominationDto(bool Selected, DateTime? DayUtc = null, string? Slot = null);
