using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOS.Domain.Common;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed class ToddlerRoutinesAuthorizationTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public ToddlerRoutinesAuthorizationTests(FamilyOsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Potty_chart_allows_child_self_and_same_family_caregivers_but_rejects_other_roles_and_tenants()
    {
        const string ownerIdentity = "toddler-chart-owner-a";
        const string childIdentity = "toddler-chart-child-a";
        const string teenIdentity = "toddler-chart-teen-a";
        const string otherOwnerIdentity = "toddler-chart-owner-b";
        using var owner = _factory.CreateAuthenticatedClient(ownerIdentity);
        using var child = _factory.CreateAuthenticatedClient(childIdentity);
        using var teen = _factory.CreateAuthenticatedClient(teenIdentity);
        using var otherOwner = _factory.CreateAuthenticatedClient(otherOwnerIdentity);

        var createFamilyA = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Toddler Chart Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Caregiver A"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyA.StatusCode);

        var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(
            DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Chicago")).DateTime);
        var toddlerId = await _factory.CreateFamilyMemberAsync(
            ownerIdentity,
            childIdentity,
            "toddler-child@integration.test",
            "Toddler Child",
            FamilyRole.Child,
            localDate.AddYears(-3));
        var teenId = await _factory.CreateFamilyMemberAsync(
            ownerIdentity,
            teenIdentity,
            "toddler-teen@integration.test",
            "Teen Member",
            FamilyRole.Teen,
            localDate.AddYears(-15));

        var createFamilyB = await otherOwner.PostAsJsonAsync("/api/family", new
        {
            name = "Toddler Chart Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Caregiver B"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyB.StatusCode);
        var otherToddlerId = await _factory.CreateFamilyMemberAsync(
            otherOwnerIdentity,
            "toddler-chart-child-b",
            "other-toddler@integration.test",
            "Other Toddler",
            FamilyRole.Child,
            localDate.AddYears(-2));

        var caregiverRead = await owner.GetAsync(
            $"/api/toddler-routines/potty-chart?memberId={toddlerId:D}");
        Assert.Equal(HttpStatusCode.OK, caregiverRead.StatusCode);

        var caregiverRecord = await owner.PostAsJsonAsync("/api/toddler-routines/potty-chart", new
        {
            kind = "Tried",
            memberId = toddlerId
        });
        Assert.Equal(HttpStatusCode.OK, caregiverRecord.StatusCode);

        var childRead = await child.GetAsync("/api/toddler-routines/potty-chart");
        Assert.Equal(HttpStatusCode.OK, childRead.StatusCode);

        var childRecord = await child.PostAsJsonAsync("/api/toddler-routines/potty-chart", new
        {
            kind = "UsedPotty"
        });
        Assert.Equal(HttpStatusCode.OK, childRecord.StatusCode);

        using var chart = JsonDocument.Parse(await childRead.Content.ReadAsStringAsync());
        Assert.Equal(toddlerId, chart.RootElement.GetProperty("memberId").GetGuid());

        Assert.Equal(HttpStatusCode.NotFound,
            (await teen.GetAsync($"/api/toddler-routines/potty-chart?memberId={toddlerId:D}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await child.GetAsync($"/api/toddler-routines/potty-chart?memberId={teenId:D}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await owner.GetAsync($"/api/toddler-routines/potty-chart?memberId={otherToddlerId:D}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await owner.PostAsJsonAsync("/api/toddler-routines/potty-chart", new
            {
                kind = "Tried",
                memberId = otherToddlerId
            })).StatusCode);

        var invalidNegativeEvent = await owner.PostAsJsonAsync("/api/toddler-routines/potty-chart", new
        {
            kind = "Accident",
            memberId = toddlerId
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidNegativeEvent.StatusCode);
    }

    [Fact]
    public async Task Toddler_request_endpoint_accepts_only_the_fixed_picture_choices()
    {
        const string ownerIdentity = "toddler-request-owner";
        const string toddlerIdentity = "toddler-request-child";
        using var owner = _factory.CreateAuthenticatedClient(ownerIdentity);
        using var toddler = _factory.CreateAuthenticatedClient(toddlerIdentity);

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Toddler Request Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Caregiver"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(
            DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Chicago")).DateTime);
        await _factory.CreateFamilyMemberAsync(
            ownerIdentity,
            toddlerIdentity,
            "toddler-request-child@integration.test",
            "Toddler Requester",
            FamilyRole.Child,
            localDate.AddYears(-2));

        var arbitraryRequest = await toddler.PostAsJsonAsync("/api/requests", new
        {
            type = "General",
            title = "Can I have a new toy?",
            answers = new Dictionary<string, object?> { ["details"] = "A free-form request" },
            amount = (decimal?)null,
            neededBy = (DateTime?)null
        });
        Assert.Equal(HttpStatusCode.Forbidden, arbitraryRequest.StatusCode);

        var presetRequest = await toddler.PostAsJsonAsync("/api/requests", new
        {
            type = "General",
            title = "I need help",
            answers = new Dictionary<string, object?> { ["presetCode"] = "help" },
            amount = (decimal?)null,
            neededBy = (DateTime?)null
        });
        Assert.Equal(HttpStatusCode.OK, presetRequest.StatusCode);
    }
}
