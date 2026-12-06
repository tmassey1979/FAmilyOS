using System.Net;
using System.Net.Http.Json;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Meal_entry_removal_requires_its_parent_plan_to_belong_to_the_current_household()
    {
        using var firstOwner = _factory.CreateAuthenticatedClient("meal-plan-owner-one");
        using var secondOwner = _factory.CreateAuthenticatedClient("meal-plan-owner-two");

        var firstFamilyResponse = await firstOwner.PostAsJsonAsync("/api/family", new
        {
            name = "Meal Plan Tenant One",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "First Owner"
        });
        Assert.Equal(HttpStatusCode.OK, firstFamilyResponse.StatusCode);
        using var firstFamilyJson = System.Text.Json.JsonDocument.Parse(
            await firstFamilyResponse.Content.ReadAsStringAsync());
        var firstFamilyId = firstFamilyJson.RootElement.GetProperty("id").GetGuid();

        var secondFamilyResponse = await secondOwner.PostAsJsonAsync("/api/family", new
        {
            name = "Meal Plan Tenant Two",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Second Owner"
        });
        Assert.Equal(HttpStatusCode.OK, secondFamilyResponse.StatusCode);
        using var secondFamilyJson = System.Text.Json.JsonDocument.Parse(
            await secondFamilyResponse.Content.ReadAsStringAsync());
        var secondFamilyId = secondFamilyJson.RootElement.GetProperty("id").GetGuid();

        var day = DateTime.UtcNow.Date.AddDays(1);
        var createEntry = await firstOwner.PutAsJsonAsync("/api/meals/entries", new
        {
            dayUtc = day,
            slot = "Dinner",
            dishName = "Household one dinner",
            notes = (string?)null,
            ingredientsCsv = (string?)null,
            weekStartUtc = (DateTime?)null,
            recipeId = (Guid?)null,
            entryId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.OK, createEntry.StatusCode);
        using var entryJson = System.Text.Json.JsonDocument.Parse(
            await createEntry.Content.ReadAsStringAsync());
        var entryId = entryJson.RootElement.GetProperty("id").GetGuid();

        Guid planId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var entry = await db.MealEntries.SingleAsync(item => item.Id == entryId);
            planId = entry.MealPlanId;

            var plan = await db.MealPlans.SingleAsync(item => item.Id == planId);
            db.Entry(plan).Property("FamilyId").CurrentValue = secondFamilyId;
            await db.SaveChangesAsync();
        }

        var remove = await firstOwner.DeleteAsync($"/api/meals/entries/{entryId:D}");
        Assert.Equal(HttpStatusCode.NotFound, remove.StatusCode);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var entry = await db.MealEntries.SingleAsync(item => item.Id == entryId);
            Assert.False(entry.IsDeleted);
            Assert.Equal(secondFamilyId,
                await db.MealPlans.Where(plan => plan.Id == planId)
                    .Select(plan => plan.FamilyId).SingleAsync());
        }
    }
}
