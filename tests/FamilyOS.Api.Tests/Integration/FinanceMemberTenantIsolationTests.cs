using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Finance_member_references_cannot_cross_household_boundaries()
    {
        using var firstOwner = _factory.CreateAuthenticatedClient("finance-tenant-owner-one");
        using var secondOwner = _factory.CreateAuthenticatedClient("finance-tenant-owner-two");

        var firstFamilyResponse = await firstOwner.PostAsJsonAsync("/api/family", new
        {
            name = "Finance Tenant One",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "First Owner"
        });
        Assert.Equal(HttpStatusCode.OK, firstFamilyResponse.StatusCode);
        using var firstFamilyJson = JsonDocument.Parse(await firstFamilyResponse.Content.ReadAsStringAsync());
        var firstFamilyId = firstFamilyJson.RootElement.GetProperty("id").GetGuid();

        var secondFamilyResponse = await secondOwner.PostAsJsonAsync("/api/family", new
        {
            name = "Finance Tenant Two",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Second Owner"
        });
        Assert.Equal(HttpStatusCode.OK, secondFamilyResponse.StatusCode);
        using var secondFamilyJson = JsonDocument.Parse(await secondFamilyResponse.Content.ReadAsStringAsync());
        var secondFamilyId = secondFamilyJson.RootElement.GetProperty("id").GetGuid();

        Guid foreignMemberId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            foreignMemberId = await db.FamilyMembers
                .Where(member => member.FamilyId == secondFamilyId && member.IsActive)
                .Select(member => member.Id)
                .SingleAsync();
        }

        var crossHouseholdEnvelope = await firstOwner.PostAsJsonAsync("/api/finance/envelopes", new
        {
            name = "Invalid foreign-owned envelope",
            ownerMemberId = foreignMemberId,
            initialFundMinor = 0,
            backingKind = "Cash"
        });
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdEnvelope.StatusCode);

        var localEnvelope = await firstOwner.PostAsJsonAsync("/api/finance/envelopes", new
        {
            name = "Local allowance target",
            initialFundMinor = 0,
            backingKind = "Cash"
        });
        Assert.Equal(HttpStatusCode.OK, localEnvelope.StatusCode);
        using var envelopeJson = JsonDocument.Parse(await localEnvelope.Content.ReadAsStringAsync());
        var localEnvelopeId = envelopeJson.RootElement.GetProperty("id").GetGuid();

        var crossHouseholdAllowance = await firstOwner.PostAsJsonAsync("/api/finance/allowances", new
        {
            name = "Invalid foreign beneficiary",
            beneficiaryMemberId = foreignMemberId,
            targetEnvelopeId = localEnvelopeId,
            amountMinor = 100,
            cadence = "Weekly"
        });
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdAllowance.StatusCode);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            Assert.Empty(await db.Allowances.Where(item => item.FamilyId == firstFamilyId).ToListAsync());
        }
    }
}
