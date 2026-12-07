using System.Net;
using System.Net.Http.Json;
using FamilyOS.Domain.Finance;
using FamilyOS.Domain.Meals;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyOS.Api.Tests.Integration;

public sealed class FamilyResetDataDeletionTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public FamilyResetDataDeletionTests(FamilyOsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Family_reset_physically_deletes_finance_and_recipe_children_but_preserves_sign_in_identity()
    {
        using var owner = _factory.CreateAuthenticatedClient("family-reset-data-owner");
        using var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Reset Data Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Reset Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        Guid familyId;
        Guid memberId;
        Guid userId;
        Guid recipeId;
        int builtInIngredientCount;
        int builtInTagCount;
        await using (var seedScope = _factory.Services.CreateAsyncScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var user = await db.Users.SingleAsync(x => x.ExternalIdentityId == "family-reset-data-owner");
            var member = await db.FamilyMembers.SingleAsync(x => x.UserId == user.Id);
            familyId = user.FamilyId!.Value;
            memberId = member.Id;
            userId = user.Id;
            builtInIngredientCount = await db.IngredientCatalog.IgnoreQueryFilters().CountAsync(x => x.FamilyId == null);
            builtInTagCount = await db.RecipeTags.IgnoreQueryFilters().CountAsync(x => x.FamilyId == null);

            var account = PhysicalAccount.Create(
                familyId, "Household checking", memberId,
                initialBalanceMinor: 125000, institution: "Test Bank", lastFour: "1234");
            var envelope = BudgetEnvelope.Create(
                familyId, "Emergency fund", memberId,
                ownerMemberId: memberId,
                initialFundMinor: 25000,
                fundedByMemberId: memberId,
                backingKind: EnvelopeBackingKind.PhysicalAccount,
                physicalAccountId: account.Id);
            var allowance = Allowance.Create(
                familyId, "Weekly allowance", memberId, envelope.Id,
                1000, AllowanceCadence.Weekly, memberId);
            var bill = Bill.Create(
                familyId, "Electric bill", 9000, BillCadence.Monthly,
                envelope.Id, memberId, physicalAccountId: account.Id);

            var ingredient = IngredientCatalogItem.CreateFamily(familyId, "Family test ingredient", "Pantry");
            var recipe = Recipe.Create(familyId, "Family test recipe", 4, "1 cup Family test ingredient", "Mix and cook");
            recipeId = recipe.Id;
            var recipeIngredient = RecipeIngredient.Create(recipe.Id, ingredient.Id, 1, "cup", null, 0);
            var recipeStep = RecipeInstructionStep.Create(recipe.Id, 1, "Mix and cook");
            var tag = RecipeTag.CreateFamily(familyId, "Family test tag");
            var tagLink = RecipeTagLink.Create(recipe.Id, tag.Id);
            var nomination = MealNomination.Create(familyId, DateTime.UtcNow, "Family test dinner", memberId, recipe.Id);
            var vote = MealNominationVote.Create(familyId, nomination.Id, memberId);

            db.PhysicalAccounts.Add(account);
            db.BudgetEnvelopes.Add(envelope);
            db.Allowances.Add(allowance);
            db.Bills.Add(bill);
            db.IngredientCatalog.Add(ingredient);
            db.Recipes.Add(recipe);
            db.RecipeIngredients.Add(recipeIngredient);
            db.RecipeInstructionSteps.Add(recipeStep);
            db.RecipeTags.Add(tag);
            db.RecipeTagLinks.Add(tagLink);
            db.MealNominations.Add(nomination);
            db.MealNominationVotes.Add(vote);
            await db.SaveChangesAsync();
        }

        using var reset = await owner.PostAsJsonAsync("/api/family/reset", new { confirmation = "RESET FAMILY" });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        await using var verifyScope = _factory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        Assert.Equal(0, await verifyDb.PhysicalAccounts.IgnoreQueryFilters().CountAsync(x => x.FamilyId == familyId));
        Assert.Equal(0, await verifyDb.BudgetEnvelopes.IgnoreQueryFilters().CountAsync(x => x.FamilyId == familyId));
        Assert.Equal(0, await verifyDb.EnvelopeLedgerEntries.IgnoreQueryFilters().CountAsync(x => x.FamilyId == familyId));
        Assert.Equal(0, await verifyDb.Allowances.IgnoreQueryFilters().CountAsync(x => x.FamilyId == familyId));
        Assert.Equal(0, await verifyDb.Bills.IgnoreQueryFilters().CountAsync(x => x.FamilyId == familyId));
        Assert.Equal(0, await verifyDb.Recipes.IgnoreQueryFilters().CountAsync(x => x.FamilyId == familyId));
        Assert.Equal(0, await verifyDb.RecipeIngredients.IgnoreQueryFilters().CountAsync(x => x.RecipeId == recipeId));
        Assert.Equal(0, await verifyDb.RecipeInstructionSteps.IgnoreQueryFilters().CountAsync(x => x.RecipeId == recipeId));
        Assert.Equal(0, await verifyDb.RecipeTagLinks.IgnoreQueryFilters().CountAsync(x => x.RecipeId == recipeId));
        Assert.Equal(0, await verifyDb.RecipeTags.IgnoreQueryFilters().CountAsync(x => x.FamilyId == familyId));
        Assert.Equal(0, await verifyDb.IngredientCatalog.IgnoreQueryFilters().CountAsync(x => x.FamilyId == familyId));
        Assert.Equal(builtInIngredientCount, await verifyDb.IngredientCatalog.IgnoreQueryFilters().CountAsync(x => x.FamilyId == null));
        Assert.Equal(builtInTagCount, await verifyDb.RecipeTags.IgnoreQueryFilters().CountAsync(x => x.FamilyId == null));
        Assert.Equal(0, await verifyDb.MealNominations.IgnoreQueryFilters().CountAsync(x => x.FamilyId == familyId));
        Assert.Equal(0, await verifyDb.MealNominationVotes.IgnoreQueryFilters().CountAsync(x => x.FamilyId == familyId));

        var retainedUser = await verifyDb.Users.SingleAsync(x => x.Id == userId);
        Assert.Null(retainedUser.FamilyId);
        Assert.Null(retainedUser.FamilyMemberId);
        Assert.False(await verifyDb.FamilyMembers.IgnoreQueryFilters().AnyAsync(x => x.Id == memberId));
    }
}
