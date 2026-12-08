using FamilyOS.Domain.Common;
using FamilyOS.Api.Controllers;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Billing;
using FamilyOS.Domain.Family;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace FamilyOS.Api.Tests.Billing;

public sealed class ReferralRedemptionsControllerTests
{
    [Fact]
    public async Task Alpha_testing_code_grants_lifetime_full_access_and_is_idempotent()
    {
        var options = new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        await using var db = new FamilyOsDbContext(options);
        var userId = Guid.NewGuid();
        var familyId = Guid.NewGuid();
        var controller = CreateController(db, userId, familyId, FamilyRole.Owner);

        var first = await controller.Redeem(new ReferralRedemptionRequest("  AlphaTesting  "), CancellationToken.None);
        var second = await controller.Redeem(new ReferralRedemptionRequest("alphatesting"), CancellationToken.None);

        var response = Assert.IsType<ReferralRedemptionResponse>(Assert.IsType<OkObjectResult>(first).Value);
        Assert.True(response.Redeemed);
        Assert.Equal("AlphaTesting", response.CodeName);
        Assert.True(response.LifetimeFullAccess);
        Assert.Equal(1, await db.FamilyReferralRedemptions.CountAsync());

        var entitlements = await db.FamilyEntitlements.Where(x => x.FamilyId == familyId).ToListAsync();
        Assert.Equal(3, entitlements.Count);
        Assert.Equal(new[] { "core", "finance", "location" }, entitlements.Select(x => x.EntitlementKey).Order().ToArray());
        Assert.All(entitlements, entitlement =>
        {
            Assert.Equal("Active", entitlement.Status);
            Assert.Null(entitlement.ValidUntilUtc);
            Assert.Null(entitlement.SourcePurchaseId);
        });
        Assert.IsType<OkObjectResult>(second);
    }

    [Fact]
    public async Task Invalid_code_does_not_grant_any_entitlements()
    {
        var options = new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        await using var db = new FamilyOsDbContext(options);
        var controller = CreateController(db, Guid.NewGuid(), Guid.NewGuid(), FamilyRole.Owner);

        var result = await controller.Redeem(new ReferralRedemptionRequest("not-a-real-code"), CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(await db.FamilyReferralRedemptions.ToListAsync());
        Assert.Empty(await db.FamilyEntitlements.ToListAsync());
    }

    [Fact]
    public async Task Non_owner_cannot_redeem_household_referral()
    {
        var options = new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        await using var db = new FamilyOsDbContext(options);
        var controller = CreateController(db, Guid.NewGuid(), Guid.NewGuid(), FamilyRole.Adult);

        var result = await controller.Redeem(new ReferralRedemptionRequest("alphatesting"), CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
        Assert.Empty(await db.FamilyReferralRedemptions.ToListAsync());
    }

    private static ReferralRedemptionsController CreateController(
        FamilyOsDbContext db,
        Guid userId,
        Guid familyId,
        FamilyRole role)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Billing:ReferralCodes:AlphaTesting:Code"] = "alphatesting"
            })
            .Build();
        return new ReferralRedemptionsController(db, new TestCurrentUserService(userId, familyId, role), configuration);
    }

    private sealed class TestCurrentUserService(Guid userId, Guid familyId, FamilyRole role) : ICurrentUserService
    {
        public string? ExternalIdentityId => "referral-test-user";
        public Guid? UserId => userId;
        public Guid? FamilyId => familyId;
        public Guid? MemberId => null;
        public FamilyRole? Role => role;
        public bool IsAuthenticated => true;
        public Task EnsureLoadedAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<(Guid FamilyId, Guid MemberId, FamilyRole Role)> RequireFamilyAsync(CancellationToken ct = default)
            => Task.FromResult((familyId, Guid.Empty, role));
    }
}
