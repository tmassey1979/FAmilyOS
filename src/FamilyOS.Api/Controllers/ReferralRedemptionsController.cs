using FamilyOS.Domain.Common;
using System.Security.Cryptography;
using System.Text;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Billing;
using FamilyOS.Domain.Family;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace FamilyOS.Api.Controllers;

[ApiController]
[Route("api/billing/referrals")]
[Authorize]
public sealed class ReferralRedemptionsController : ControllerBase
{
    private static readonly string[] FullMembershipEntitlements = ["core", "location", "finance"];
    private readonly FamilyOsDbContext _db;
    private readonly ICurrentUserService _current;
    private readonly IConfiguration _configuration;

    public ReferralRedemptionsController(
        FamilyOsDbContext db,
        ICurrentUserService current,
        IConfiguration configuration)
    {
        _db = db;
        _current = current;
        _configuration = configuration;
    }

    [HttpPost("redeem")]
    public async Task<IActionResult> Redeem(
        [FromBody] ReferralRedemptionRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Code) || request.Code.Length > 64)
            return BadRequest(new { code = "invalid_referral_code" });

        var configuredCode = _configuration["Billing:ReferralCodes:AlphaTesting:Code"];
        if (string.IsNullOrWhiteSpace(configuredCode))
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { code = "referral_codes_not_configured" });

        var suppliedCode = NormalizeCode(request.Code);
        var expectedCode = NormalizeCode(configuredCode);
        var suppliedHash = SHA256.HashData(Encoding.UTF8.GetBytes(suppliedCode));
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expectedCode));
        if (!CryptographicOperations.FixedTimeEquals(suppliedHash, expectedHash))
            return BadRequest(new { code = "invalid_referral_code" });

        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        if (role != FamilyRole.Owner)
            return Forbid();
        if (!_current.UserId.HasValue)
            return Unauthorized();

        var codeHash = Convert.ToHexString(expectedHash);
        var existing = await _db.FamilyReferralRedemptions
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.FamilyId == familyId && x.CodeHash == codeHash, ct);

        if (existing is not null)
        {
            await EnsureFullMembershipEntitlementsAsync(familyId, ct);
            await _db.SaveChangesAsync(ct);
            return Ok(ToResponse(existing));
        }

        var now = DateTime.UtcNow;
        var redemption = new FamilyReferralRedemption
        {
            FamilyId = familyId,
            UserId = _current.UserId.Value,
            CodeHash = codeHash,
            CodeName = "AlphaTesting",
            RedeemedAtUtc = now
        };

        _db.FamilyReferralRedemptions.Add(redemption);
        await GrantFullMembershipEntitlementsAsync(familyId, now, ct);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            var concurrent = await _db.FamilyReferralRedemptions
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.FamilyId == familyId && x.CodeHash == codeHash, ct);
            if (concurrent is null)
                throw;
            return Ok(ToResponse(concurrent));
        }

        return Ok(ToResponse(redemption));
    }

    private async Task EnsureFullMembershipEntitlementsAsync(Guid familyId, CancellationToken ct)
        => await GrantFullMembershipEntitlementsAsync(familyId, DateTime.UtcNow, ct);

    private async Task GrantFullMembershipEntitlementsAsync(Guid familyId, DateTime now, CancellationToken ct)
    {
        foreach (var key in FullMembershipEntitlements)
        {
            var entitlement = await _db.FamilyEntitlements
                .SingleOrDefaultAsync(x => x.FamilyId == familyId && x.EntitlementKey == key, ct);
            if (entitlement is null)
            {
                entitlement = new FamilyEntitlement { FamilyId = familyId, EntitlementKey = key };
                _db.FamilyEntitlements.Add(entitlement);
            }

            entitlement.Status = "Active";
            entitlement.ValidFromUtc = now;
            entitlement.ValidUntilUtc = null;
            entitlement.SourcePurchaseId = null;
            entitlement.UpdatedAtUtc = now;
        }
    }

    private static string NormalizeCode(string value)
        => value.Trim().ToUpperInvariant();

    private static ReferralRedemptionResponse ToResponse(FamilyReferralRedemption redemption)
        => new(true, redemption.CodeName, true, redemption.RedeemedAtUtc);
}

public sealed record ReferralRedemptionRequest(string Code);
public sealed record ReferralRedemptionResponse(
    bool Redeemed,
    string CodeName,
    bool LifetimeFullAccess,
    DateTime RedeemedAtUtc);
