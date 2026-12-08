using FamilyOS.Domain.Common;
using FamilyOS.Api.Controllers;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Family;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Api.Tests.Legal;

public sealed class LegalAgreementsControllerTests
{
    [Fact]
    public async Task Acceptance_is_persisted_with_server_owned_versions_and_is_idempotent()
    {
        var options = new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        await using var db = new FamilyOsDbContext(options);
        var userId = Guid.NewGuid();
        var controller = new LegalAgreementsController(db, new TestCurrentUserService(userId));

        var beforeAcceptance = Assert.IsType<OkObjectResult>(
            await controller.GetAcceptanceStatus(CancellationToken.None));
        Assert.False(Assert.IsType<LegalAgreementAcceptanceStatus>(beforeAcceptance.Value).IsAccepted);

        var first = await controller.RecordAcceptance(
            new LegalAgreementAcceptanceRequest(true, "0.1.0"),
            CancellationToken.None);
        var second = await controller.RecordAcceptance(
            new LegalAgreementAcceptanceRequest(true, "0.1.0"),
            CancellationToken.None);

        var firstResponse = Assert.IsType<LegalAgreementAcceptanceResponse>(Assert.IsType<OkObjectResult>(first).Value);
        var secondResponse = Assert.IsType<LegalAgreementAcceptanceResponse>(Assert.IsType<OkObjectResult>(second).Value);
        Assert.Equal(firstResponse.AcceptedAtUtc, secondResponse.AcceptedAtUtc);
        Assert.StartsWith("draft-", firstResponse.TermsVersion);
        Assert.StartsWith("draft-", firstResponse.PrivacyPolicyVersion);
        Assert.StartsWith("draft-", firstResponse.EndUserLicenseAgreementVersion);
        Assert.StartsWith("draft-", firstResponse.SubscriptionBillingTermsVersion);
        Assert.StartsWith("draft-", firstResponse.AcceptableUsePolicyVersion);
        Assert.Equal(1, await db.LegalAgreementAcceptances.CountAsync());
        var afterAcceptance = Assert.IsType<OkObjectResult>(
            await controller.GetAcceptanceStatus(CancellationToken.None));
        Assert.True(Assert.IsType<LegalAgreementAcceptanceStatus>(afterAcceptance.Value).IsAccepted);
        var saved = await db.LegalAgreementAcceptances.SingleAsync();
        Assert.Equal(userId, saved.UserId);
        Assert.Equal("0.1.0", saved.AppVersion);
        Assert.Equal("OnboardingCheckbox", saved.AcceptanceMethod);
    }

    [Fact]
    public async Task Unchecked_acceptance_is_rejected_without_persisting()
    {
        var options = new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        await using var db = new FamilyOsDbContext(options);
        var controller = new LegalAgreementsController(db, new TestCurrentUserService(Guid.NewGuid()));

        var result = await controller.RecordAcceptance(
            new LegalAgreementAcceptanceRequest(false, "0.1.0"),
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(await db.LegalAgreementAcceptances.ToListAsync());
    }

    private sealed class TestCurrentUserService(Guid userId) : ICurrentUserService
    {
        public string? ExternalIdentityId => "legal-test-user";
        public Guid? UserId => userId;
        public Guid? FamilyId => null;
        public Guid? MemberId => null;
        public FamilyRole? Role => null;
        public bool IsAuthenticated => true;
        public Task EnsureLoadedAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<(Guid FamilyId, Guid MemberId, FamilyRole Role)> RequireFamilyAsync(CancellationToken ct = default)
            => throw new NotImplementedException();
    }
}
