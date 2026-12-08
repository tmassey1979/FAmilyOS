using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Legal;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Api.Controllers;

[ApiController]
[Route("api/legal")]
public sealed class LegalAgreementsController : ControllerBase
{
    public const string TermsVersion = "draft-2026-12-08.1";
    public const string PrivacyPolicyVersion = "draft-2026-12-08.1";
    public const string EndUserLicenseAgreementVersion = "draft-2026-12-08.1";
    public const string SubscriptionBillingTermsVersion = "draft-2026-12-08.1";
    public const string AcceptableUsePolicyVersion = "draft-2026-12-08.1";

    private readonly FamilyOsDbContext _db;
    private readonly ICurrentUserService _current;

    public LegalAgreementsController(FamilyOsDbContext db, ICurrentUserService current)
    {
        _db = db;
        _current = current;
    }

    [HttpGet("acceptance")]
    [Authorize]
    public async Task<IActionResult> GetAcceptanceStatus(CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        if (!_current.IsAuthenticated || !_current.UserId.HasValue)
            return Unauthorized();

        var existing = await _db.LegalAgreementAcceptances
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.UserId == _current.UserId.Value
                && x.TermsVersion == TermsVersion
                && x.PrivacyPolicyVersion == PrivacyPolicyVersion
                && x.EndUserLicenseAgreementVersion == EndUserLicenseAgreementVersion
                && x.SubscriptionBillingTermsVersion == SubscriptionBillingTermsVersion
                && x.AcceptableUsePolicyVersion == AcceptableUsePolicyVersion, ct);

        return Ok(new LegalAgreementAcceptanceStatus(
            existing is not null,
            existing?.AcceptedAtUtc,
            TermsVersion,
            PrivacyPolicyVersion,
            EndUserLicenseAgreementVersion,
            SubscriptionBillingTermsVersion,
            AcceptableUsePolicyVersion));
    }
    [HttpPost("acceptance")]
    [Authorize]
    public async Task<IActionResult> RecordAcceptance(
        [FromBody] LegalAgreementAcceptanceRequest request,
        CancellationToken ct)
    {
        if (!request.Accepted)
            return BadRequest(new { code = "legal_acceptance_required" });

        await _current.EnsureLoadedAsync(ct);
        if (!_current.IsAuthenticated || !_current.UserId.HasValue)
            return Unauthorized();

        var existing = await _db.LegalAgreementAcceptances
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.UserId == _current.UserId.Value
                && x.TermsVersion == TermsVersion
                && x.PrivacyPolicyVersion == PrivacyPolicyVersion
                && x.EndUserLicenseAgreementVersion == EndUserLicenseAgreementVersion
                && x.SubscriptionBillingTermsVersion == SubscriptionBillingTermsVersion
                && x.AcceptableUsePolicyVersion == AcceptableUsePolicyVersion, ct);

        if (existing is not null)
            return Ok(ToResponse(existing));

        var acceptance = new LegalAgreementAcceptance
        {
            UserId = _current.UserId.Value,
            FamilyId = _current.FamilyId,
            TermsVersion = TermsVersion,
            PrivacyPolicyVersion = PrivacyPolicyVersion,
            EndUserLicenseAgreementVersion = EndUserLicenseAgreementVersion,
            SubscriptionBillingTermsVersion = SubscriptionBillingTermsVersion,
            AcceptableUsePolicyVersion = AcceptableUsePolicyVersion,
            AcceptedAtUtc = DateTime.UtcNow,
            AppVersion = string.IsNullOrWhiteSpace(request.AppVersion)
                ? "unknown"
                : request.AppVersion.Trim()[..Math.Min(request.AppVersion.Trim().Length, 40)],
            AcceptanceMethod = "OnboardingCheckbox"
        };

        _db.LegalAgreementAcceptances.Add(acceptance);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A simultaneous retry may have recorded the same version set first.
            var concurrent = await _db.LegalAgreementAcceptances
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.UserId == _current.UserId.Value
                    && x.TermsVersion == TermsVersion
                    && x.PrivacyPolicyVersion == PrivacyPolicyVersion
                    && x.EndUserLicenseAgreementVersion == EndUserLicenseAgreementVersion
                    && x.SubscriptionBillingTermsVersion == SubscriptionBillingTermsVersion
                    && x.AcceptableUsePolicyVersion == AcceptableUsePolicyVersion, ct);
            if (concurrent is null)
                throw;
            return Ok(ToResponse(concurrent));
        }

        return Ok(ToResponse(acceptance));
    }

    private static LegalAgreementAcceptanceResponse ToResponse(LegalAgreementAcceptance value)
        => new(
            value.AcceptedAtUtc,
            value.TermsVersion,
            value.PrivacyPolicyVersion,
            value.EndUserLicenseAgreementVersion,
            value.SubscriptionBillingTermsVersion,
            value.AcceptableUsePolicyVersion);
}

public sealed record LegalAgreementAcceptanceRequest(bool Accepted, string? AppVersion);
public sealed record LegalAgreementAcceptanceResponse(
    DateTime AcceptedAtUtc,
    string TermsVersion,
    string PrivacyPolicyVersion,
    string EndUserLicenseAgreementVersion,
    string SubscriptionBillingTermsVersion,
    string AcceptableUsePolicyVersion);

public sealed record LegalAgreementAcceptanceStatus(
    bool IsAccepted,
    DateTime? AcceptedAtUtc,
    string TermsVersion,
    string PrivacyPolicyVersion,
    string EndUserLicenseAgreementVersion,
    string SubscriptionBillingTermsVersion,
    string AcceptableUsePolicyVersion);
