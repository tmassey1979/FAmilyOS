using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOS.Domain.Calendar;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public TenantIsolationIntegrationTests(FamilyOsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Member_cannot_read_or_modify_a_task_owned_by_another_household()
    {
        using var householdA = _factory.CreateAuthenticatedClient("integration-user-a");
        using var householdB = _factory.CreateAuthenticatedClient("integration-user-b");

        var createFamilyA = await householdA.PostAsJsonAsync("/api/family", new
        {
            name = "Integration Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Household A"
        });
        Assert.True(createFamilyA.StatusCode == HttpStatusCode.OK, await createFamilyA.Content.ReadAsStringAsync());

        var createFamilyB = await householdB.PostAsJsonAsync("/api/family", new
        {
            name = "Integration Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Household B"
        });
        Assert.True(createFamilyB.StatusCode == HttpStatusCode.OK, await createFamilyB.Content.ReadAsStringAsync());

        var createTask = await householdB.PostAsJsonAsync("/api/tasks", new
        {
            title = "Household B private task",
            description = "Must never be visible to household A",
            assignToMemberId = (Guid?)null,
            priority = "Normal",
            dueDate = (DateTime?)null,
            category = (string?)null,
            calendarBacked = false,
            estimatedDurationMinutes = 30
        });
        Assert.Equal(HttpStatusCode.OK, createTask.StatusCode);

        using var taskJson = JsonDocument.Parse(await createTask.Content.ReadAsStringAsync());
        var taskId = taskJson.RootElement.GetProperty("id").GetGuid();

        var crossHouseholdRead = await householdA.GetAsync($"/api/tasks/{taskId:D}");
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdRead.StatusCode);

        var crossHouseholdWrite = await householdA.PutAsJsonAsync($"/api/tasks/{taskId:D}", new
        {
            title = "Unauthorized change",
            description = "Household A must not mutate this",
            priority = "Urgent",
            category = (string?)null,
            dueDate = (DateTime?)null,
            clearDueDate = false
        });
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdWrite.StatusCode);
    }


    [Fact]
    public async Task Household_cannot_read_or_modify_calendar_events_owned_by_another_household()
    {
        using var householdA = _factory.CreateAuthenticatedClient("calendar-user-a");
        using var householdB = _factory.CreateAuthenticatedClient("calendar-user-b");

        var createFamilyA = await householdA.PostAsJsonAsync("/api/family", new
        {
            name = "Calendar Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Calendar A"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyA.StatusCode);

        var createFamilyB = await householdB.PostAsJsonAsync("/api/family", new
        {
            name = "Calendar Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Calendar B"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyB.StatusCode);

        var startUtc = DateTime.UtcNow.AddDays(2);
        var createEvent = await householdB.PostAsJsonAsync("/api/calendar", new
        {
            title = "Household B private event",
            startUtc,
            endUtc = startUtc.AddHours(1),
            allDay = false,
            location = "Private location",
            description = "Must not leak across households",
            linkedTaskId = (Guid?)null,
            linkedRequestId = (Guid?)null
        });
        Assert.True(createEvent.StatusCode == HttpStatusCode.OK, $"Calendar event creation failed ({(int)createEvent.StatusCode}): {await createEvent.Content.ReadAsStringAsync()}");

        using var eventJson = JsonDocument.Parse(await createEvent.Content.ReadAsStringAsync());
        var eventId = eventJson.RootElement.GetProperty("id").GetGuid();

        var upcomingEvents = await householdA.GetAsync("/api/calendar/upcoming?days=14");
        Assert.Equal(HttpStatusCode.OK, upcomingEvents.StatusCode);
        var upcomingJson = await upcomingEvents.Content.ReadAsStringAsync();
        Assert.DoesNotContain(eventId.ToString("D"), upcomingJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Household B private event", upcomingJson, StringComparison.Ordinal);

        var rangeEvents = await householdA.GetAsync(
            $"/api/calendar?from={Uri.EscapeDataString(startUtc.AddDays(-1).ToString("O"))}&to={Uri.EscapeDataString(startUtc.AddDays(1).ToString("O"))}");
        Assert.Equal(HttpStatusCode.OK, rangeEvents.StatusCode);
        var rangeJson = await rangeEvents.Content.ReadAsStringAsync();
        Assert.DoesNotContain(eventId.ToString("D"), rangeJson, StringComparison.OrdinalIgnoreCase);

        var crossHouseholdUpdate = await householdA.PutAsJsonAsync($"/api/calendar/{eventId:D}", new
        {
            title = "Unauthorized calendar change",
            startUtc,
            endUtc = startUtc.AddHours(2),
            allDay = false,
            location = "Changed by another household"
        });

        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdUpdate.StatusCode);

        var crossHouseholdCancel = await householdA.PostAsync($"/api/calendar/{eventId:D}/cancel", content: null);
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdCancel.StatusCode);
    }


    [Fact]
    public async Task Household_cannot_read_or_fund_an_envelope_owned_by_another_household()
    {
        using var householdA = _factory.CreateAuthenticatedClient("finance-user-a");
        using var householdB = _factory.CreateAuthenticatedClient("finance-user-b");

        var createFamilyA = await householdA.PostAsJsonAsync("/api/family", new
        {
            name = "Finance Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Finance A"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyA.StatusCode);

        var createFamilyB = await householdB.PostAsJsonAsync("/api/family", new
        {
            name = "Finance Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Finance B"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyB.StatusCode);

        var createEnvelope = await householdB.PostAsJsonAsync("/api/finance/envelopes", new
        {
            name = "Household B private savings",
            category = "Savings",
            notes = "Private household budget",
            ownerMemberId = (Guid?)null,
            initialFundMinor = 0,
            backingKind = "Cash",
            physicalAccountId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.OK, createEnvelope.StatusCode);

        using var envelopeJson = JsonDocument.Parse(await createEnvelope.Content.ReadAsStringAsync());
        var envelopeId = envelopeJson.RootElement.GetProperty("id").GetGuid();

        var listEnvelopes = await householdA.GetAsync("/api/finance/envelopes");
        Assert.Equal(HttpStatusCode.OK, listEnvelopes.StatusCode);
        var listJson = await listEnvelopes.Content.ReadAsStringAsync();
        Assert.DoesNotContain(envelopeId.ToString("D"), listJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Household B private savings", listJson, StringComparison.Ordinal);

        var crossHouseholdRead = await householdA.GetAsync($"/api/finance/envelopes/{envelopeId:D}");
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdRead.StatusCode);

        var crossHouseholdFund = await householdA.PostAsJsonAsync(
            $"/api/finance/envelopes/{envelopeId:D}/fund",
            new { amountMinor = 5000, memo = "Unauthorized funding attempt" });
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdFund.StatusCode);
    }

    [Fact]
    public async Task Child_finance_visibility_and_member_directory_default_to_least_privilege()
    {
        using var owner = _factory.CreateAuthenticatedClient("privacy-owner");
        using var child = _factory.CreateAuthenticatedClient("privacy-child");
        using var teen = _factory.CreateAuthenticatedClient("privacy-teen");

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Privacy Boundary Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Privacy Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);
        using var familyJson = JsonDocument.Parse(await createFamily.Content.ReadAsStringAsync());
        var ownerMemberId = familyJson.RootElement.GetProperty("members")[0].GetProperty("id").GetGuid();

        var childMemberId = await _factory.CreateFamilyMemberAsync(
            "privacy-owner",
            "privacy-child",
            "privacy-child@integration.test",
            "Privacy Child",
            FamilyOS.Domain.Common.FamilyRole.Child);
        var teenMemberId = await _factory.CreateFamilyMemberAsync(
            "privacy-owner",
            "privacy-teen",
            "privacy-teen@integration.test",
            "Privacy Teen");

        var createOwnerEnvelope = await owner.PostAsJsonAsync("/api/finance/envelopes", new
        {
            name = "Owner private savings",
            category = "Savings",
            notes = "Private owner-only budget",
            ownerMemberId,
            initialFundMinor = 0,
            backingKind = "Cash",
            physicalAccountId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.OK, createOwnerEnvelope.StatusCode);
        using var ownerEnvelopeJson = JsonDocument.Parse(await createOwnerEnvelope.Content.ReadAsStringAsync());
        var ownerEnvelopeId = ownerEnvelopeJson.RootElement.GetProperty("id").GetGuid();

        var createChildEnvelope = await owner.PostAsJsonAsync("/api/finance/envelopes", new
        {
            name = "Child allowance",
            category = "Allowance",
            notes = "Child's own allowance",
            ownerMemberId = childMemberId,
            initialFundMinor = 0,
            backingKind = "Cash",
            physicalAccountId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.OK, createChildEnvelope.StatusCode);
        using var childEnvelopeJson = JsonDocument.Parse(await createChildEnvelope.Content.ReadAsStringAsync());
        var childEnvelopeId = childEnvelopeJson.RootElement.GetProperty("id").GetGuid();

        var createTeenEnvelope = await owner.PostAsJsonAsync("/api/finance/envelopes", new
        {
            name = "Teen wallet",
            category = "Rewards",
            notes = "Teen's own Stars",
            ownerMemberId = teenMemberId,
            initialFundMinor = 500,
            backingKind = "Cash",
            physicalAccountId = (Guid?)null
        });
        Assert.Equal(HttpStatusCode.OK, createTeenEnvelope.StatusCode);
        using var teenEnvelopeJson = JsonDocument.Parse(await createTeenEnvelope.Content.ReadAsStringAsync());
        var teenEnvelopeId = teenEnvelopeJson.RootElement.GetProperty("id").GetGuid();

        var childEnvelopes = await child.GetAsync("/api/finance/envelopes");
        Assert.Equal(HttpStatusCode.OK, childEnvelopes.StatusCode);
        var childEnvelopeList = await childEnvelopes.Content.ReadAsStringAsync();
        Assert.DoesNotContain(ownerEnvelopeId.ToString("D"), childEnvelopeList, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Owner private savings", childEnvelopeList, StringComparison.Ordinal);
        Assert.Contains(childEnvelopeId.ToString("D"), childEnvelopeList, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Child allowance", childEnvelopeList, StringComparison.Ordinal);

        var childCannotReadOwnerEnvelope = await child.GetAsync(
            $"/api/finance/envelopes/{ownerEnvelopeId:D}");
        Assert.Equal(HttpStatusCode.Forbidden, childCannotReadOwnerEnvelope.StatusCode);

        var childCanReadOwnEnvelope = await child.GetAsync(
            $"/api/finance/envelopes/{childEnvelopeId:D}");
        Assert.Equal(HttpStatusCode.OK, childCanReadOwnEnvelope.StatusCode);

        var childCannotRecordSpending = await child.PostAsJsonAsync(
            $"/api/finance/envelopes/{childEnvelopeId:D}/expense",
            new { amountMinor = 100, memo = "Child spending must be guardian-approved" });
        Assert.Equal(HttpStatusCode.Forbidden, childCannotRecordSpending.StatusCode);

        var teenCanRecordOwnSpending = await teen.PostAsJsonAsync(
            $"/api/finance/envelopes/{teenEnvelopeId:D}/expense",
            new { amountMinor = 100, memo = "Teen purchase" });
        Assert.True(teenCanRecordOwnSpending.StatusCode == HttpStatusCode.OK,
            $"Teen should be able to spend from their own funded envelope. Status: {teenCanRecordOwnSpending.StatusCode}; body: {await teenCanRecordOwnSpending.Content.ReadAsStringAsync()}");

        var teenCannotSpendFromChildWallet = await teen.PostAsJsonAsync(
            $"/api/finance/envelopes/{childEnvelopeId:D}/expense",
            new { amountMinor = 100, memo = "Other member wallet" });
        Assert.Equal(HttpStatusCode.Forbidden, teenCannotSpendFromChildWallet.StatusCode);

        var childCannotCreatePhysicalAccount = await child.PostAsJsonAsync(
            "/api/finance/accounts",
            new { name = "Unauthorized child account", accountType = "Checking", initialBalanceMinor = 0 });
        Assert.Equal(HttpStatusCode.Forbidden, childCannotCreatePhysicalAccount.StatusCode);

        var memberDirectory = await child.GetAsync("/api/family/members");
        Assert.Equal(HttpStatusCode.OK, memberDirectory.StatusCode);
        var memberDirectoryJson = await memberDirectory.Content.ReadAsStringAsync();
        Assert.DoesNotContain("privacy-child@integration.test", memberDirectoryJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("privacy-owner@integration.test", memberDirectoryJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Household_cannot_read_or_mutate_procurement_items_and_carts_owned_by_another_household()
    {
        using var householdA = _factory.CreateAuthenticatedClient("procurement-user-a");
        using var householdB = _factory.CreateAuthenticatedClient("procurement-user-b");

        var createFamilyA = await householdA.PostAsJsonAsync("/api/family", new
        {
            name = "Procurement Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Procurement A"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyA.StatusCode);

        var createFamilyB = await householdB.PostAsJsonAsync("/api/family", new
        {
            name = "Procurement Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Procurement B"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyB.StatusCode);

        var createCartA = await householdA.PostAsJsonAsync(
            "/api/procurement/carts",
            new { storeName = "Household A Market" });
        Assert.Equal(HttpStatusCode.OK, createCartA.StatusCode);
        using var cartAJson = JsonDocument.Parse(await createCartA.Content.ReadAsStringAsync());
        var cartAId = cartAJson.RootElement.GetProperty("id").GetGuid();

        var createCartB = await householdB.PostAsJsonAsync(
            "/api/procurement/carts",
            new { storeName = "Household B Market" });
        Assert.Equal(HttpStatusCode.OK, createCartB.StatusCode);
        using var cartBJson = JsonDocument.Parse(await createCartB.Content.ReadAsStringAsync());
        var cartBId = cartBJson.RootElement.GetProperty("id").GetGuid();

        var createItemB = await householdB.PostAsJsonAsync(
            "/api/procurement/items",
            new
            {
                name = "Household B private grocery item",
                quantity = 2,
                estimatedPrice = 12.50m,
                preferredStore = "Household B Market"
            });
        Assert.Equal(HttpStatusCode.OK, createItemB.StatusCode);
        using var itemBJson = JsonDocument.Parse(await createItemB.Content.ReadAsStringAsync());
        var itemBId = itemBJson.RootElement.GetProperty("id").GetGuid();

        var queueA = await householdA.GetAsync("/api/procurement/queue");
        Assert.Equal(HttpStatusCode.OK, queueA.StatusCode);
        var queueJson = await queueA.Content.ReadAsStringAsync();
        Assert.DoesNotContain(itemBId.ToString("D"), queueJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Household B private grocery item", queueJson, StringComparison.Ordinal);

        var cartsA = await householdA.GetAsync("/api/procurement/carts");
        Assert.Equal(HttpStatusCode.OK, cartsA.StatusCode);
        var cartsJson = await cartsA.Content.ReadAsStringAsync();
        Assert.DoesNotContain(cartBId.ToString("D"), cartsJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Household B Market", cartsJson, StringComparison.Ordinal);

        var crossHouseholdHold = await householdA.PostAsync(
            $"/api/procurement/items/{itemBId:D}/hold",
            content: null);
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdHold.StatusCode);

        var crossHouseholdAddToCart = await householdA.PostAsJsonAsync(
            $"/api/procurement/items/{itemBId:D}/add-to-cart",
            new { cartId = cartAId });
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdAddToCart.StatusCode);

        var crossHouseholdAbandonCart = await householdA.PostAsync(
            $"/api/procurement/carts/{cartBId:D}/abandon",
            content: null);
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdAbandonCart.StatusCode);

        var householdBQueue = await householdB.GetAsync("/api/procurement/queue");
        Assert.Equal(HttpStatusCode.OK, householdBQueue.StatusCode);
        Assert.Contains(itemBId.ToString("D"), await householdBQueue.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Household_cannot_read_or_mutate_requests_owned_by_another_household()
    {
        using var householdA = _factory.CreateAuthenticatedClient("request-user-a");
        using var householdB = _factory.CreateAuthenticatedClient("request-user-b");

        var createFamilyA = await householdA.PostAsJsonAsync("/api/family", new
        {
            name = "Request Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Request A"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyA.StatusCode);

        var createFamilyB = await householdB.PostAsJsonAsync("/api/family", new
        {
            name = "Request Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Request B"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyB.StatusCode);

        var createRequest = await householdB.PostAsJsonAsync(
            "/api/requests",
            new
            {
                type = 0,
                title = "Household B private request",
                answers = new Dictionary<string, object?>(),
                amount = (decimal?)null,
                neededBy = (DateTime?)null
            });
        Assert.Equal(HttpStatusCode.OK, createRequest.StatusCode);
        using var requestJson = JsonDocument.Parse(await createRequest.Content.ReadAsStringAsync());
        var requestId = requestJson.RootElement.GetProperty("id").GetGuid();

        var crossHouseholdRead = await householdA.GetAsync($"/api/requests/{requestId:D}");
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdRead.StatusCode);

        var crossHouseholdHistory = await householdA.GetAsync($"/api/requests/{requestId:D}/history");
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdHistory.StatusCode);

        var crossHouseholdPolicy = await householdA.GetAsync($"/api/requests/{requestId:D}/policy");
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdPolicy.StatusCode);

        var householdAMine = await householdA.GetAsync("/api/requests/mine");
        Assert.Equal(HttpStatusCode.OK, householdAMine.StatusCode);
        Assert.DoesNotContain(requestId.ToString("D"), await householdAMine.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        var householdAApprovalQueue = await householdA.GetAsync("/api/requests/approval-queue");
        Assert.Equal(HttpStatusCode.OK, householdAApprovalQueue.StatusCode);
        Assert.DoesNotContain(requestId.ToString("D"), await householdAApprovalQueue.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        var crossHouseholdSubmit = await householdA.PostAsync($"/api/requests/{requestId:D}/submit", content: null);
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdSubmit.StatusCode);

        var crossHouseholdApprove = await householdA.PostAsJsonAsync(
            $"/api/requests/{requestId:D}/approve",
            new { conditional = false });
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdApprove.StatusCode);

        var crossHouseholdDraftUpdate = await householdA.PutAsJsonAsync(
            $"/api/requests/{requestId:D}",
            new
            {
                title = "Unauthorized request modification",
                answers = new Dictionary<string, object?> { ["private"] = "changed" },
                amount = (decimal?)null,
                neededBy = (DateTime?)null
            });
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdDraftUpdate.StatusCode);

        var crossHouseholdCancel = await householdA.PostAsJsonAsync(
            $"/api/requests/{requestId:D}/cancel",
            new { reason = "Unauthorized cancellation attempt" });
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdCancel.StatusCode);

        var householdBRead = await householdB.GetAsync($"/api/requests/{requestId:D}");
        Assert.Equal(HttpStatusCode.OK, householdBRead.StatusCode);
        Assert.Contains("Household B private request", await householdBRead.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Household_cannot_read_or_remove_meal_entries_owned_by_another_household()
    {
        using var householdA = _factory.CreateAuthenticatedClient("meal-user-a");
        using var householdB = _factory.CreateAuthenticatedClient("meal-user-b");

        var createFamilyA = await householdA.PostAsJsonAsync("/api/family", new
        {
            name = "Meal Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Meal A"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyA.StatusCode);

        var createFamilyB = await householdB.PostAsJsonAsync("/api/family", new
        {
            name = "Meal Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Meal B"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyB.StatusCode);

        var dayUtc = DateTime.UtcNow.Date.AddDays(2);
        var weekStartUtc = dayUtc.AddDays(-(((int)dayUtc.DayOfWeek + 6) % 7));

        var createForeignRecipe = await householdB.PostAsJsonAsync("/api/recipes", new
        {
            name = "Household B private recipe",
            servings = 4,
            ingredientsCsv = "private recipe ingredient",
            instructions = "Private instructions"
        });
        Assert.Equal(HttpStatusCode.OK, createForeignRecipe.StatusCode);
        using var foreignRecipeJson = JsonDocument.Parse(await createForeignRecipe.Content.ReadAsStringAsync());
        var foreignRecipeId = foreignRecipeJson.RootElement.GetProperty("id").GetGuid();

        var crossHouseholdRecipeAssignment = await householdA.PutAsJsonAsync(
            "/api/meals/entries",
            new
            {
                dayUtc,
                slot = "Dinner",
                dishName = "Unauthorized foreign recipe",
                notes = "Must not reference another household's recipe",
                ingredientsCsv = (string?)null,
                weekStartUtc,
                recipeId = foreignRecipeId,
                entryId = (Guid?)null
            });
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdRecipeAssignment.StatusCode);

        var createMeal = await householdB.PutAsJsonAsync(
            "/api/meals/entries",
            new
            {
                dayUtc,
                slot = "Dinner",
                dishName = "Household B private dinner",
                notes = "Private meal notes",
                ingredientsCsv = "private ingredient",
                weekStartUtc,
                recipeId = (Guid?)null,
                entryId = (Guid?)null
            });
        Assert.Equal(HttpStatusCode.OK, createMeal.StatusCode);
        using var mealJson = JsonDocument.Parse(await createMeal.Content.ReadAsStringAsync());
        var mealEntryId = mealJson.RootElement.GetProperty("id").GetGuid();

        var weekQuery = $"?weekStart={Uri.EscapeDataString(weekStartUtc.ToString("O"))}";
        var householdAWeek = await householdA.GetAsync($"/api/meals/week{weekQuery}");
        Assert.Equal(HttpStatusCode.OK, householdAWeek.StatusCode);
        var householdAWeekJson = await householdAWeek.Content.ReadAsStringAsync();
        Assert.DoesNotContain(mealEntryId.ToString("D"), householdAWeekJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Household B private dinner", householdAWeekJson, StringComparison.Ordinal);

        var crossHouseholdRemove = await householdA.DeleteAsync($"/api/meals/entries/{mealEntryId:D}");
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdRemove.StatusCode);

        var householdBWeek = await householdB.GetAsync($"/api/meals/week{weekQuery}");
        Assert.Equal(HttpStatusCode.OK, householdBWeek.StatusCode);
        var householdBWeekJson = await householdBWeek.Content.ReadAsStringAsync();
        Assert.Contains(mealEntryId.ToString("D"), householdBWeekJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Household B private dinner", householdBWeekJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Member_display_name_updates_are_limited_to_self_or_owner_and_active_members()
    {
        using var owner = _factory.CreateAuthenticatedClient("profile-boundary-owner");
        using var member = _factory.CreateAuthenticatedClient("profile-boundary-member");

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Profile Authorization Boundary",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var memberId = await _factory.CreateFamilyMemberAsync(
            "profile-boundary-owner",
            "profile-boundary-member",
            "profile-boundary-member@integration.test",
            "Member");
        var otherMemberId = await _factory.CreateFamilyMemberAsync(
            "profile-boundary-owner",
            "profile-boundary-other",
            "profile-boundary-other@integration.test",
            "Other Member");

        var renameOther = await member.PutAsJsonAsync(
            $"/api/family/members/{otherMemberId:D}/display-name",
            new { displayName = "Unauthorized rename" });
        Assert.Equal(HttpStatusCode.Forbidden, renameOther.StatusCode);

        var renameSelf = await member.PutAsJsonAsync(
            $"/api/family/members/{memberId:D}/display-name",
            new { displayName = "Updated self" });
        Assert.Equal(HttpStatusCode.OK, renameSelf.StatusCode);

        var ownerRenameOther = await owner.PutAsJsonAsync(
            $"/api/family/members/{otherMemberId:D}/display-name",
            new { displayName = "Owner updated name" });
        Assert.Equal(HttpStatusCode.OK, ownerRenameOther.StatusCode);

        var deactivateOther = await owner.PostAsync(
            $"/api/family/members/{otherMemberId:D}/deactivate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, deactivateOther.StatusCode);

        var renameInactive = await owner.PutAsJsonAsync(
            $"/api/family/members/{otherMemberId:D}/display-name",
            new { displayName = "Must remain inactive" });
        Assert.Equal(HttpStatusCode.NotFound, renameInactive.StatusCode);
    }

    [Fact]
    public async Task Adult_cannot_change_roles_or_deactivate_members()
    {
        using var owner = _factory.CreateAuthenticatedClient("adult-boundary-owner");
        using var adult = _factory.CreateAuthenticatedClient("adult-boundary-member");

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Adult Authorization Boundary",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var memberId = await _factory.CreateFamilyMemberAsync(
            "adult-boundary-owner",
            "adult-boundary-member",
            "adult-boundary-member@integration.test",
            "Adult");

        var promote = await owner.PostAsJsonAsync(
            $"/api/family/members/{memberId:D}/change-role",
            new { role = "Adult" });
        Assert.Equal(HttpStatusCode.OK, promote.StatusCode);

        var unauthorizedRoleChange = await adult.PostAsJsonAsync(
            $"/api/family/members/{memberId:D}/change-role",
            new { role = "Child" });
        Assert.Equal(HttpStatusCode.Forbidden, unauthorizedRoleChange.StatusCode);

        var unauthorizedDeactivation = await adult.PostAsync(
            $"/api/family/members/{memberId:D}/deactivate",
            content: null);
        Assert.Equal(HttpStatusCode.Forbidden, unauthorizedDeactivation.StatusCode);

        var members = await owner.GetAsync("/api/family/members");
        Assert.Equal(HttpStatusCode.OK, members.StatusCode);
        var membersJson = await members.Content.ReadAsStringAsync();
        Assert.Contains("\"role\":\"Adult\"", membersJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(memberId.ToString("D"), membersJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Role_changes_are_enforced_on_the_next_request()
    {
        using var owner = _factory.CreateAuthenticatedClient("role-owner");
        using var teen = _factory.CreateAuthenticatedClient("role-teen");

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Role Lifecycle Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var memberId = await _factory.CreateFamilyMemberAsync(
            "role-owner", "role-teen", "role-teen@integration.test", "Teen");

        var teenInviteAttempt = await teen.PostAsJsonAsync("/api/invites", new { role = "Child" });
        Assert.Equal(HttpStatusCode.Forbidden, teenInviteAttempt.StatusCode);

        var promote = await owner.PostAsJsonAsync(
            $"/api/family/members/{memberId:D}/change-role",
            new { role = "Adult" });
        Assert.Equal(HttpStatusCode.OK, promote.StatusCode);

        var adultInviteAttempt = await teen.PostAsJsonAsync("/api/invites", new { role = "Child" });
        Assert.Equal(HttpStatusCode.OK, adultInviteAttempt.StatusCode);

        var setBirthDate = await owner.PutAsJsonAsync(
            $"/api/family/members/{memberId:D}/date-of-birth",
            new { dateOfBirth = "2015-04-12" });
        Assert.Equal(HttpStatusCode.NoContent, setBirthDate.StatusCode);

        var demote = await owner.PostAsJsonAsync(
            $"/api/family/members/{memberId:D}/change-role",
            new { role = "Child" });
        Assert.Equal(HttpStatusCode.OK, demote.StatusCode);

        var childInviteAttempt = await teen.PostAsJsonAsync("/api/invites", new { role = "Child" });
        Assert.Equal(HttpStatusCode.Forbidden, childInviteAttempt.StatusCode);
    }

    [Fact]
    public async Task Revoked_invites_cannot_be_accepted_or_revoked_by_another_household()
    {
        using var ownerA = _factory.CreateAuthenticatedClient("invite-owner-a");
        using var ownerB = _factory.CreateAuthenticatedClient("invite-owner-b");
        using var invitee = _factory.CreateAuthenticatedClient("invitee-user");

        var createFamilyA = await ownerA.PostAsJsonAsync("/api/family", new
        {
            name = "Invite Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Invite A"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyA.StatusCode);

        var createFamilyB = await ownerB.PostAsJsonAsync("/api/family", new
        {
            name = "Invite Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Invite B"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyB.StatusCode);

        var inviteForHouseholdB = await ownerB.PostAsJsonAsync("/api/invites", new { role = "Teen" });
        Assert.Equal(HttpStatusCode.OK, inviteForHouseholdB.StatusCode);
        using var householdBInviteJson = JsonDocument.Parse(await inviteForHouseholdB.Content.ReadAsStringAsync());
        var householdBInviteCode = householdBInviteJson.RootElement.GetProperty("code").GetString()
            ?? throw new InvalidOperationException("Household B invite code was missing.");

        var wrongHouseholdAccept = await ownerA.PostAsJsonAsync(
            $"/api/invites/{Uri.EscapeDataString(householdBInviteCode)}/accept",
            new { displayName = "Should not switch households" });
        Assert.Equal(HttpStatusCode.Conflict, wrongHouseholdAccept.StatusCode);

        var ownerAAfterWrongInvite = await ownerA.GetAsync("/api/family");
        Assert.Equal(HttpStatusCode.OK, ownerAAfterWrongInvite.StatusCode);
        var ownerAAfterWrongInviteJson = await ownerAAfterWrongInvite.Content.ReadAsStringAsync();
        Assert.Contains("Invite Household A", ownerAAfterWrongInviteJson, StringComparison.Ordinal);
        Assert.DoesNotContain("Invite Household B", ownerAAfterWrongInviteJson, StringComparison.Ordinal);

        var createInvite = await ownerA.PostAsJsonAsync("/api/invites", new { role = "Teen" });
        Assert.Equal(HttpStatusCode.OK, createInvite.StatusCode);
        using var inviteJson = JsonDocument.Parse(await createInvite.Content.ReadAsStringAsync());
        var inviteId = inviteJson.RootElement.GetProperty("id").GetGuid();
        var inviteCode = inviteJson.RootElement.GetProperty("code").GetString()
            ?? throw new InvalidOperationException("Invite code was missing.");

        var crossHouseholdRevoke = await ownerB.PostAsync(
            $"/api/invites/{inviteId:D}/revoke",
            content: null);
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdRevoke.StatusCode);

        var revoke = await ownerA.PostAsync($"/api/invites/{inviteId:D}/revoke", content: null);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);

        var preview = await invitee.GetAsync($"/api/invites/{Uri.EscapeDataString(inviteCode)}");
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        using var previewJson = JsonDocument.Parse(await preview.Content.ReadAsStringAsync());
        Assert.False(previewJson.RootElement.GetProperty("isOpen").GetBoolean());

        var acceptRevoked = await invitee.PostAsJsonAsync(
            $"/api/invites/{Uri.EscapeDataString(inviteCode)}/accept",
            new { displayName = "Invitee" });
        Assert.Equal(HttpStatusCode.Conflict, acceptRevoked.StatusCode);
    }

    [Fact]
    public async Task Check_ins_are_isolated_by_household_and_target_member()
    {
        using var householdA = _factory.CreateAuthenticatedClient("checkin-owner-a");
        using var householdBOwner = _factory.CreateAuthenticatedClient("checkin-owner-b");
        using var householdBTarget = _factory.CreateAuthenticatedClient("checkin-target-b");

        var createFamilyA = await householdA.PostAsJsonAsync("/api/family", new
        {
            name = "Check-in Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Check-in A"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyA.StatusCode);

        var createFamilyB = await householdBOwner.PostAsJsonAsync("/api/family", new
        {
            name = "Check-in Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Check-in B"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyB.StatusCode);

        var targetMemberId = await _factory.CreateFamilyMemberAsync(
            "checkin-owner-b",
            "checkin-target-b",
            "checkin-target-b@integration.test",
            "Check-in Target");

        var createCheckIn = await householdBOwner.PostAsJsonAsync("/api/checkins", new
        {
            targetMemberId,
            dueAtUtc = DateTimeOffset.UtcNow.AddHours(2)
        });
        Assert.Equal(HttpStatusCode.Created, createCheckIn.StatusCode);
        using var checkInJson = JsonDocument.Parse(await createCheckIn.Content.ReadAsStringAsync());
        var checkInId = checkInJson.RootElement.GetProperty("id").GetGuid();

        var householdAList = await householdA.GetAsync("/api/checkins");
        Assert.Equal(HttpStatusCode.OK, householdAList.StatusCode);
        Assert.DoesNotContain(checkInId.ToString("D"), await householdAList.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        var targetList = await householdBTarget.GetAsync("/api/checkins");
        Assert.Equal(HttpStatusCode.OK, targetList.StatusCode);
        Assert.Contains(checkInId.ToString("D"), await targetList.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        var crossHouseholdRespond = await householdA.PostAsJsonAsync(
            $"/api/checkins/{checkInId:D}/respond",
            new { message = "Unauthorized response" });
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdRespond.StatusCode);

        var crossHouseholdCancel = await householdA.PostAsync(
            $"/api/checkins/{checkInId:D}/cancel",
            content: null);
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdCancel.StatusCode);

        var crossHouseholdTarget = await householdA.PostAsJsonAsync("/api/checkins", new
        {
            targetMemberId,
            dueAtUtc = DateTimeOffset.UtcNow.AddHours(2)
        });
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdTarget.StatusCode);
    }

    [Fact]
    public async Task Location_sharing_cannot_be_granted_across_households()
    {
        using var householdA = _factory.CreateAuthenticatedClient("location-owner-a");
        using var householdBOwner = _factory.CreateAuthenticatedClient("location-owner-b");
        using var householdBMember = _factory.CreateAuthenticatedClient("location-member-b");

        var createFamilyA = await householdA.PostAsJsonAsync("/api/family", new
        {
            name = "Location Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Location A"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyA.StatusCode);
        using var familyAJson = JsonDocument.Parse(await createFamilyA.Content.ReadAsStringAsync());
        var ownerAMemberId = familyAJson.RootElement.GetProperty("members")[0].GetProperty("id").GetGuid();

        var createFamilyB = await householdBOwner.PostAsJsonAsync("/api/family", new
        {
            name = "Location Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Location B"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyB.StatusCode);

        var memberBId = await _factory.CreateFamilyMemberAsync(
            "location-owner-b",
            "location-member-b",
            "location-member-b@integration.test",
            "Location Member");

        var enableLocationSharing = await householdBMember.PutAsJsonAsync(
            "/api/location/consent",
            new { enabled = true });
        Assert.Equal(HttpStatusCode.OK, enableLocationSharing.StatusCode);

        var crossHouseholdGrant = await householdBMember.PutAsJsonAsync(
            $"/api/location/viewers/{ownerAMemberId:D}",
            new { enabled = true });
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdGrant.StatusCode);

        var crossHouseholdHistory = await householdA.GetAsync(
            $"/api/location/history/{memberBId:D}");
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdHistory.StatusCode);

        var crossHouseholdTrips = await householdA.GetAsync(
            $"/api/location/trips/{memberBId:D}");
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdTrips.StatusCode);

        var householdALocations = await householdA.GetAsync("/api/location/family");
        Assert.Equal(HttpStatusCode.OK, householdALocations.StatusCode);
        Assert.DoesNotContain(memberBId.ToString("D"),
            await householdALocations.Content.ReadAsStringAsync(),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Revoking_location_consent_removes_viewer_access_and_erases_history()
    {
        using var owner = _factory.CreateAuthenticatedClient("location-revoke-owner");
        using var viewer = _factory.CreateAuthenticatedClient("location-revoke-viewer");

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Location Consent Revocation Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Location Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);
        using var familyJson = JsonDocument.Parse(await createFamily.Content.ReadAsStringAsync());
        var ownerMemberId = familyJson.RootElement.GetProperty("members")[0].GetProperty("id").GetGuid();

        var viewerMemberId = await _factory.CreateFamilyMemberAsync(
            "location-revoke-owner",
            "location-revoke-viewer",
            "location-revoke-viewer@integration.test",
            "Location Viewer");

        var enableSharing = await owner.PutAsJsonAsync("/api/location/consent", new { enabled = true });
        Assert.Equal(HttpStatusCode.OK, enableSharing.StatusCode);

        var grantViewer = await owner.PutAsJsonAsync(
            $"/api/location/viewers/{viewerMemberId:D}",
            new { enabled = true });
        Assert.Equal(HttpStatusCode.NoContent, grantViewer.StatusCode);

        var enableHistory = await owner.PutAsJsonAsync(
            "/api/location/history/consent",
            new { enabled = true });
        Assert.Equal(HttpStatusCode.OK, enableHistory.StatusCode);

        var uploadLocation = await owner.PostAsJsonAsync("/api/location/current", new
        {
            latitude = 40.123456,
            longitude = -89.654321,
            accuracyMeters = 5,
            measuredAtUtc = DateTimeOffset.UtcNow
        });
        Assert.Equal(HttpStatusCode.NoContent, uploadLocation.StatusCode);

        var visibleHistory = await viewer.GetAsync($"/api/location/history/{ownerMemberId:D}");
        Assert.Equal(HttpStatusCode.OK, visibleHistory.StatusCode);
        using (var historyJson = JsonDocument.Parse(await visibleHistory.Content.ReadAsStringAsync()))
        {
            var point = Assert.Single(historyJson.RootElement.EnumerateArray().ToArray());
            Assert.Equal(40.123456, point.GetProperty("latitude").GetDouble(), precision: 5);
            Assert.Equal(-89.654321, point.GetProperty("longitude").GetDouble(), precision: 5);
        }

        var revokeConsent = await owner.PutAsJsonAsync("/api/location/consent", new { enabled = false });
        Assert.Equal(HttpStatusCode.OK, revokeConsent.StatusCode);

        var hiddenHistory = await viewer.GetAsync($"/api/location/history/{ownerMemberId:D}");
        Assert.Equal(HttpStatusCode.NotFound, hiddenHistory.StatusCode);

        var viewerGrants = await owner.GetAsync("/api/location/viewers");
        Assert.Equal(HttpStatusCode.OK, viewerGrants.StatusCode);
        using var grantsJson = JsonDocument.Parse(await viewerGrants.Content.ReadAsStringAsync());
        var viewerGrant = grantsJson.RootElement.EnumerateArray()
            .Single(x => x.GetProperty("memberId").GetGuid() == viewerMemberId);
        Assert.False(viewerGrant.GetProperty("canView").GetBoolean());

        var consent = await owner.GetFromJsonAsync<JsonElement>("/api/location/consent");
        Assert.False(consent.GetProperty("sharingEnabled").GetBoolean());

        var uploadAfterRevocation = await owner.PostAsJsonAsync("/api/location/current", new
        {
            latitude = 40.123456,
            longitude = -89.654321,
            accuracyMeters = 5,
            measuredAtUtc = DateTimeOffset.UtcNow
        });
        Assert.Equal(HttpStatusCode.Conflict, uploadAfterRevocation.StatusCode);
    }

    [Fact]
    public async Task Notifications_are_isolated_by_household_and_recipient_member()
    {
        using var householdA = _factory.CreateAuthenticatedClient("notification-owner-a");
        using var householdBOwner = _factory.CreateAuthenticatedClient("notification-owner-b");
        using var householdBMember = _factory.CreateAuthenticatedClient("notification-member-b");

        var createFamilyA = await householdA.PostAsJsonAsync("/api/family", new
        {
            name = "Notification Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Notification A"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyA.StatusCode);

        var createFamilyB = await householdBOwner.PostAsJsonAsync("/api/family", new
        {
            name = "Notification Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Notification B"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyB.StatusCode);

        var recipientMemberId = await _factory.CreateFamilyMemberAsync(
            "notification-owner-b",
            "notification-member-b",
            "notification-member-b@integration.test",
            "Notification Recipient");
        const string privateTitle = "Private recipient-only notification";
        var notificationId = await _factory.CreateNotificationAsync(
            "notification-owner-b",
            recipientMemberId,
            privateTitle);

        var householdANotifications = await householdA.GetAsync("/api/notifications");
        Assert.Equal(HttpStatusCode.OK, householdANotifications.StatusCode);
        Assert.DoesNotContain(privateTitle, await householdANotifications.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var householdBOwnerNotifications = await householdBOwner.GetAsync("/api/notifications");
        Assert.Equal(HttpStatusCode.OK, householdBOwnerNotifications.StatusCode);
        Assert.DoesNotContain(privateTitle, await householdBOwnerNotifications.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var unauthorizedRead = await householdA.PostAsync(
            $"/api/notifications/{notificationId:D}/read",
            content: null);
        Assert.Equal(HttpStatusCode.NotFound, unauthorizedRead.StatusCode);

        var ownerCannotMarkRecipientRead = await householdBOwner.PostAsync(
            $"/api/notifications/{notificationId:D}/read",
            content: null);
        Assert.Equal(HttpStatusCode.NotFound, ownerCannotMarkRecipientRead.StatusCode);

        var recipientNotifications = await householdBMember.GetAsync("/api/notifications");
        Assert.Equal(HttpStatusCode.OK, recipientNotifications.StatusCode);
        Assert.Contains(privateTitle, await recipientNotifications.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var recipientCanMarkRead = await householdBMember.PostAsync(
            $"/api/notifications/{notificationId:D}/read",
            content: null);
        Assert.Equal(HttpStatusCode.OK, recipientCanMarkRead.StatusCode);
    }

    [Fact]
    public async Task Anonymous_requests_cannot_access_family_task_routes()
    {
        using var anonymous = _factory.CreateClient();

        var response = await anonymous.GetAsync("/api/tasks");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Deactivated_member_loses_family_authorization_immediately()
    {
        using var owner = _factory.CreateAuthenticatedClient("membership-owner");
        using var member = _factory.CreateAuthenticatedClient("membership-member");

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Membership Isolation Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var memberId = await _factory.CreateFamilyMemberAsync(
            "membership-owner",
            "membership-member",
            "membership-member@integration.test",
            "Member");

        var beforeDeactivation = await member.GetAsync("/api/family/members");
        Assert.Equal(HttpStatusCode.OK, beforeDeactivation.StatusCode);
        Assert.Contains(memberId.ToString("D"), await beforeDeactivation.Content.ReadAsStringAsync(),
            StringComparison.OrdinalIgnoreCase);

        var chatBeforeDeactivation = await member.PostAsJsonAsync(
            "/api/chat/messages",
            new { body = "Member is active and may chat." });
        Assert.True(
            chatBeforeDeactivation.StatusCode == HttpStatusCode.OK,
            $"Active member chat failed ({(int)chatBeforeDeactivation.StatusCode}): {await chatBeforeDeactivation.Content.ReadAsStringAsync()}");

        var registerDevice = await member.PostAsJsonAsync(
            "/api/me/devices",
            new { token = "ExponentPushToken[membership-member-device]", platform = "android", deviceName = "Test device" });
        Assert.True(
            registerDevice.StatusCode == HttpStatusCode.OK,
            $"Active member device registration failed ({(int)registerDevice.StatusCode}): {await registerDevice.Content.ReadAsStringAsync()}");
        Assert.Equal(1, await _factory.GetActiveDeviceCountAsync(memberId));

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var user = await db.Users.SingleAsync(x => x.ExternalIdentityId == "membership-member");
            Assert.NotNull(user.FamilyId);
            db.GoogleCalendarConnections.Add(GoogleCalendarConnection.Create(
                user.FamilyId.Value,
                memberId,
                "membership-member@integration.test",
                "access-token-to-revoke",
                "refresh-token-to-revoke",
                DateTime.UtcNow.AddHours(1)));
            await db.SaveChangesAsync();
        }

        var deactivate = await owner.PostAsync($"/api/family/members/{memberId:D}/deactivate", content: null);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        Assert.Equal(0, await _factory.GetActiveDeviceCountAsync(memberId));

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var connection = await db.GoogleCalendarConnections.SingleAsync(x => x.MemberId == memberId);
            Assert.False(connection.IsActive);
            Assert.Empty(connection.AccessToken);
            Assert.Empty(connection.RefreshToken);
        }

        var afterDeactivation = await member.GetAsync("/api/family/members");
        Assert.True(
            afterDeactivation.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized,
            $"Deactivated member retained family access ({(int)afterDeactivation.StatusCode}): {await afterDeactivation.Content.ReadAsStringAsync()}");

        var profileAfterDeactivation = await member.GetAsync("/api/me/profile");
        Assert.True(
            profileAfterDeactivation.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized,
            $"Deactivated member retained profile access ({(int)profileAfterDeactivation.StatusCode}): {await profileAfterDeactivation.Content.ReadAsStringAsync()}");

        var chatAfterDeactivation = await member.PostAsJsonAsync(
            "/api/chat/messages",
            new { body = "This message must be rejected." });
        Assert.True(
            chatAfterDeactivation.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized,
            $"Deactivated member retained chat access ({(int)chatAfterDeactivation.StatusCode}): {await chatAfterDeactivation.Content.ReadAsStringAsync()}");
    }
}
