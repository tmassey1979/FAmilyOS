using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Meals;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed class MealShoppingConversionTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public MealShoppingConversionTests(FamilyOsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Retrying_or_overlapping_day_and_week_conversions_never_duplicate_or_double_quantities()
    {
        using var owner = _factory.CreateAuthenticatedClient("meal-shop-overlap-owner");
        var familyId = await CreateFamilyAsync(owner, "Meal Shopping Overlap");
        var (recipeId, flour, eggs) = await SeedRecipeAsync(familyId);
        var monday = MealPlan.ToMonday(DateTime.UtcNow.Date.AddDays(14));
        await PlanAsync(owner, monday, "Dinner", recipeId: recipeId);
        await PlanAsync(owner, monday.AddDays(1), "Dinner", recipeId: recipeId);
        await PlanAsync(owner, monday.AddDays(2), "Dinner", ingredientsCsv: "Whole milk, Sourdough bread");

        Assert.Equal(2, await DayToShoppingAsync(owner, monday));
        Assert.Equal(0, await DayToShoppingAsync(owner, monday)); // retry
        await AssertOpenItemAsync(familyId, flour, "2 cup");
        await AssertOpenItemAsync(familyId, eggs, "3 each");

        Assert.Equal(2, await WeekToShoppingAsync(owner, monday)); // only milk and bread are new lines
        Assert.Equal(0, await WeekToShoppingAsync(owner, monday)); // retry
        await AssertOpenItemAsync(familyId, flour, "4 cup");
        await AssertOpenItemAsync(familyId, eggs, "6 each");
        await AssertOpenItemAsync(familyId, "Whole milk", null);
        await AssertOpenItemAsync(familyId, "Sourdough bread", null);
        Assert.Equal(4, await CountOpenItemsAsync(familyId));
    }

    [Fact]
    public async Task Recipe_push_merges_with_meal_plan_and_a_repush_replaces_its_own_quantity()
    {
        using var owner = _factory.CreateAuthenticatedClient("meal-shop-recipe-owner");
        var familyId = await CreateFamilyAsync(owner, "Meal Shopping Recipe Push");
        var (recipeId, flour, _) = await SeedRecipeAsync(familyId);
        var monday = MealPlan.ToMonday(DateTime.UtcNow.Date.AddDays(21));
        await PlanAsync(owner, monday, "Dinner", recipeId: recipeId);
        await WeekToShoppingAsync(owner, monday);
        await AssertOpenItemAsync(familyId, flour, "2 cup");

        Assert.Equal(0, await RecipeToShoppingAsync(owner, recipeId, targetServings: 8)); // merged, no new line
        await AssertOpenItemAsync(familyId, flour, "6 cup");

        await RecipeToShoppingAsync(owner, recipeId, targetServings: 4); // replaces the 8-serving push
        await AssertOpenItemAsync(familyId, flour, "4 cup");
        Assert.Equal(2, await CountOpenItemsAsync(familyId));
    }

    [Fact]
    public async Task Bought_meal_ingredients_are_not_added_again_but_a_new_recipe_push_is()
    {
        using var owner = _factory.CreateAuthenticatedClient("meal-shop-bought-owner");
        var familyId = await CreateFamilyAsync(owner, "Meal Shopping Bought");
        var (recipeId, flour, _) = await SeedRecipeAsync(familyId);
        var monday = MealPlan.ToMonday(DateTime.UtcNow.Date.AddDays(28));
        await PlanAsync(owner, monday, "Dinner", recipeId: recipeId);
        await WeekToShoppingAsync(owner, monday);
        await RecipeToShoppingAsync(owner, recipeId, targetServings: 4);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            foreach (var item in await db.ProcurementItems.Where(i => i.FamilyId == familyId).ToListAsync())
                item.MarkPurchased(1m);
            await db.SaveChangesAsync();
        }

        Assert.Equal(0, await WeekToShoppingAsync(owner, monday));
        Assert.Equal(0, await CountOpenItemsAsync(familyId));

        Assert.Equal(2, await RecipeToShoppingAsync(owner, recipeId, targetServings: 4));
        await AssertOpenItemAsync(familyId, flour, "2 cup");
    }

    [Fact]
    public async Task Concurrent_week_conversions_create_each_line_once()
    {
        using var owner = _factory.CreateAuthenticatedClient("meal-shop-race-owner");
        var familyId = await CreateFamilyAsync(owner, "Meal Shopping Race");
        var (recipeId, flour, eggs) = await SeedRecipeAsync(familyId);
        var monday = MealPlan.ToMonday(DateTime.UtcNow.Date.AddDays(35));
        await PlanAsync(owner, monday, "Dinner", recipeId: recipeId);
        await PlanAsync(owner, monday.AddDays(3), "Lunch", recipeId: recipeId);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => owner.PostAsync(
            $"/api/meals/week/to-shopping?weekStart={Uri.EscapeDataString(monday.ToString("O"))}", null)));

        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses, r => Assert.True(
            r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict, $"Unexpected {(int)r.StatusCode}"));
        await AssertOpenItemAsync(familyId, flour, "4 cup");
        await AssertOpenItemAsync(familyId, eggs, "6 each");
        Assert.Equal(2, await CountOpenItemsAsync(familyId));
    }

    private async Task<(Guid RecipeId, string Flour, string Eggs)> SeedRecipeAsync(Guid familyId)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var flourName = $"Flour {suffix}";
        var eggsName = $"Eggs {suffix}";
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var flour = IngredientCatalogItem.CreateFamily(familyId, flourName, "Baking");
        var eggs = IngredientCatalogItem.CreateFamily(familyId, eggsName, "Dairy");
        var recipe = Recipe.Create(familyId, $"Pancakes {suffix}", servings: 4);
        db.IngredientCatalog.AddRange(flour, eggs);
        db.Recipes.Add(recipe);
        db.RecipeIngredients.Add(RecipeIngredient.Create(recipe.Id, flour.Id, 2m, "cups", null, 0));
        db.RecipeIngredients.Add(RecipeIngredient.Create(recipe.Id, eggs.Id, 3m, "each", null, 1));
        await db.SaveChangesAsync();
        return (recipe.Id, flourName, eggsName);
    }

    private static async Task PlanAsync(HttpClient client, DateTime day, string slot, Guid? recipeId = null, string? ingredientsCsv = null)
    {
        var response = await client.PutAsJsonAsync("/api/meals/entries", new
        {
            dayUtc = DateTime.SpecifyKind(day, DateTimeKind.Utc),
            slot,
            dishName = recipeId is null ? "Freeform dinner" : "Pancakes",
            notes = (string?)null,
            ingredientsCsv,
            weekStartUtc = (DateTime?)null,
            recipeId,
            entryId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<int> DayToShoppingAsync(HttpClient client, DateTime day)
        => await ReadAddedAsync(await client.PostAsync(
            $"/api/meals/day/to-shopping?day={Uri.EscapeDataString(DateTime.SpecifyKind(day, DateTimeKind.Utc).ToString("O"))}", null));

    private static async Task<int> WeekToShoppingAsync(HttpClient client, DateTime monday)
        => await ReadAddedAsync(await client.PostAsync(
            $"/api/meals/week/to-shopping?weekStart={Uri.EscapeDataString(DateTime.SpecifyKind(monday, DateTimeKind.Utc).ToString("O"))}", null));

    private static async Task<int> RecipeToShoppingAsync(HttpClient client, Guid recipeId, int targetServings)
        => await ReadAddedAsync(await client.PostAsJsonAsync($"/api/recipes/{recipeId:D}/to-shopping", new { targetServings }));

    private static async Task<int> ReadAddedAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{(int)response.StatusCode}: {body}");
        using var json = JsonDocument.Parse(body);
        return json.RootElement.GetProperty("added").GetInt32();
    }

    private async Task AssertOpenItemAsync(Guid familyId, string name, string? expectedAmount)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var items = await db.ProcurementItems.AsNoTracking()
            .Where(i => i.FamilyId == familyId && i.Name == name
                && (i.Status == ProcurementItemStatus.Queued || i.Status == ProcurementItemStatus.InCart))
            .ToListAsync();
        var item = Assert.Single(items);
        Assert.Equal(expectedAmount, item.Size);
    }

    private async Task<int> CountOpenItemsAsync(Guid familyId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        return await db.ProcurementItems.CountAsync(i => i.FamilyId == familyId
            && (i.Status == ProcurementItemStatus.Queued || i.Status == ProcurementItemStatus.InCart));
    }

    private static async Task<Guid> CreateFamilyAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/family", new
        {
            name, timeZone = "America/Chicago", currency = "USD", ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }
}
