using System.Net;
using System.Net.Http.Json;
using FamilyOS.Api.Security;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

/// <summary>When the reset is switched off, the endpoint behaves as if it does not exist and deletes nothing.</summary>
public sealed class FamilyResetAvailabilityTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public FamilyResetAvailabilityTests(FamilyOsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Disabled_reset_returns_not_found_and_keeps_household_data()
    {
        const string identity = "family-reset-disabled-owner";
        using var owner = _factory.CreateAuthenticatedClient(identity);
        using var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Reset Disabled Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Reset Disabled Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        using var disabled = _factory.WithWebHostBuilder(builder =>
            builder.UseSetting(FamilyResetPolicy.EnabledSetting, "false"));
        using var client = disabled.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.IdentityHeader, identity);

        using var reset = await client.PostAsJsonAsync("/api/family/reset", new { confirmation = "RESET FAMILY" });
        Assert.Equal(HttpStatusCode.NotFound, reset.StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var user = await db.Users.SingleAsync(x => x.ExternalIdentityId == identity);
        Assert.NotNull(user.FamilyId);
        Assert.True(await db.FamilyMembers.IgnoreQueryFilters().AnyAsync(x => x.UserId == user.Id && x.FamilyId == user.FamilyId));
    }
}
