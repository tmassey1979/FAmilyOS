using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FamilyOS.Api.Billing;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Billing;
using FamilyOS.Domain.Common;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Api.Controllers;

[ApiController]
[Route("api/billing")]
public sealed class GooglePlayBillingController : ControllerBase
{
    private readonly FamilyOsDbContext _db;
    private readonly ICurrentUserService _current;
    private readonly IGooglePlayDeveloperApiClient _googlePlay;
    private readonly IGooglePlayPurchaseTokenProtector? _tokenProtector;
    private readonly IConfiguration _configuration;
    private readonly ILogger<GooglePlayBillingController> _logger;

    public GooglePlayBillingController(
        FamilyOsDbContext db,
        ICurrentUserService current,
        IGooglePlayDeveloperApiClient googlePlay,
        IConfiguration configuration,
        ILogger<GooglePlayBillingController> logger,
        IGooglePlayPurchaseTokenProtector? tokenProtector = null)
    {
        _db = db;
        _current = current;
        _googlePlay = googlePlay;
        _configuration = configuration;
        _logger = logger;
        _tokenProtector = tokenProtector;
    }

    /// <summary>
    /// Returns the non-secret product catalog needed by the authenticated household owner
    /// to query localized Play prices and choose the configured base plan/offer.
    /// </summary>
    [HttpGet("google-play/catalog")]
    [Authorize]
    public async Task<IActionResult> GetGooglePlayCatalog(CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        if (!_current.IsAuthenticated || !_current.UserId.HasValue
            || !_current.FamilyId.HasValue || _current.Role != FamilyRole.Owner)
            return Forbid();

        if (!IsBillingVerificationConfigured())
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { code = "billing_not_configured" });

        var packageName = _configuration["Billing:GooglePlay:PackageName"];
        if (string.IsNullOrWhiteSpace(packageName))
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { code = "billing_not_configured" });

        var productSections = _configuration.GetSection("Billing:GooglePlay:Products")
            .GetChildren()
            .ToArray();
        var coreTrialOfferIds = productSections
            .Where(section => SplitSetting(section["Entitlements"]).Contains("core", StringComparer.Ordinal))
            .Select(section => section["TrialOfferId"])
            .Where(offerId => !string.IsNullOrWhiteSpace(offerId))
            .Select(offerId => offerId!)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var hasUsedCoreTrial = coreTrialOfferIds.Count > 0
            && await _db.GooglePlayPurchaseRecords
                .AsNoTracking()
                .AnyAsync(x => (x.UserId == _current.UserId || x.FamilyId == _current.FamilyId)
                    && x.OfferId != null
                    && coreTrialOfferIds.Contains(x.OfferId), ct);

        var products = productSections
            .Select(section =>
            {
                var monthlyBasePlanId = section["MonthlyBasePlanId"];
                var annualBasePlanId = section["AnnualBasePlanId"];
                var entitlements = SplitSetting(section["Entitlements"]);
                var basePlans = SplitSetting(section["BasePlans"])
                    .Concat(new[] { monthlyBasePlanId, annualBasePlanId }.OfType<string>())
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                var trialOfferId = entitlements.Contains("core", StringComparer.Ordinal) && !hasUsedCoreTrial
                    ? section["TrialOfferId"]
                    : null;
                var serverAllowedOffers = SplitSetting(section["Offers"]);
                var offers = SplitSetting(section["PublicOffers"])
                    .Where(offerId => serverAllowedOffers.Contains(offerId, StringComparer.Ordinal)
                        && (!hasUsedCoreTrial || !coreTrialOfferIds.Contains(offerId, StringComparer.Ordinal)))
                    .ToArray();
                if (!string.IsNullOrWhiteSpace(trialOfferId))
                    offers = offers.Append(trialOfferId).Distinct(StringComparer.Ordinal).ToArray();
                return new GooglePlayCatalogProduct(
                    section.Key,
                    entitlements,
                    monthlyBasePlanId,
                    annualBasePlanId,
                    basePlans,
                    offers,
                    trialOfferId);
            })
            .Where(x => !string.IsNullOrWhiteSpace(x.ProductId)
                && x.Entitlements.ToHashSet(StringComparer.Ordinal).SetEquals(["core", "location", "finance"])
                && x.BasePlanIds.Length > 0
                && x.Entitlements.All(IsSafeEntitlementKey))
            .OrderBy(x => x.ProductId, StringComparer.Ordinal)
            .ToArray();

        if (products.Length != 1)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { code = "single_membership_catalog_not_configured" });

        return Ok(new GooglePlayBillingCatalog(packageName, products));
    }

    /// <summary>
    /// Verifies a purchase directly with Google before persisting any entitlement.
    /// Only the household owner can claim a token; the token is never returned or logged.
    /// </summary>
    [HttpPost("google-play/verify")]
    [Authorize]
    public async Task<IActionResult> VerifyGooglePlayPurchase(
        [FromBody] VerifyGooglePlayPurchaseBody body,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.PurchaseToken) || body.PurchaseToken.Length > 8192)
            return BadRequest(new { code = "invalid_purchase_token" });

        await _current.EnsureLoadedAsync(ct);
        if (!_current.IsAuthenticated || !_current.UserId.HasValue
            || !_current.FamilyId.HasValue || _current.Role != FamilyRole.Owner)
            return Forbid();

        if (!_googlePlay.IsConfigured || _tokenProtector is null
            || !string.Equals(_configuration["Billing:DataProtection:Enabled"], "true", StringComparison.OrdinalIgnoreCase))
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { code = "billing_not_configured" });

        GooglePlaySubscriptionSnapshot purchase;
        try
        {
            purchase = await _googlePlay.GetSubscriptionAsync(body.PurchaseToken, ct);
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { code = "google_play_unavailable" });
        }
        catch (InvalidOperationException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { code = "billing_not_configured" });
        }
        catch (Exception exception) when (exception is JsonException or CryptographicException or ArgumentException)
        {
            // Configuration/credential parsing failures are deliberately opaque to clients.
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { code = "billing_not_configured" });
        }

        if (purchase.LineItems.Count != 1)
            return UnprocessableEntity(new { code = "purchase_not_active" });

        var lineItem = purchase.LineItems[0];
        if (!GooglePlaySubscriptionStatePolicy.GrantsAccess(
            purchase.SubscriptionState, lineItem.ExpiresAtUtc, DateTimeOffset.UtcNow))
            return UnprocessableEntity(new { code = "purchase_not_active" });

        var expiry = lineItem.ExpiresAtUtc!.Value;
        var productSetting = _configuration.GetSection("Billing:GooglePlay:Products")
            .GetChildren()
            .FirstOrDefault(x => string.Equals(x.Key, lineItem.ProductId, StringComparison.Ordinal));
        var entitlementKeys = SplitSetting(productSetting?["Entitlements"]);
        var allowedBasePlans = SplitSetting(productSetting?["BasePlans"])
            .Concat(new[] { productSetting?["MonthlyBasePlanId"], productSetting?["AnnualBasePlanId"] }.OfType<string>())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var allowedOffers = SplitSetting(productSetting?["Offers"]);
        var trialOfferId = entitlementKeys.Contains("core", StringComparer.Ordinal)
            ? productSetting?["TrialOfferId"]
            : null;
        if (!string.IsNullOrWhiteSpace(trialOfferId))
            allowedOffers = allowedOffers.Append(trialOfferId).Distinct(StringComparer.Ordinal).ToArray();
        if (!entitlementKeys.ToHashSet(StringComparer.Ordinal).SetEquals(["core", "location", "finance"])
            || entitlementKeys.Any(x => x.Length > 100 || !IsSafeEntitlementKey(x))
            || string.IsNullOrWhiteSpace(lineItem.BasePlanId)
            || !allowedBasePlans.Contains(lineItem.BasePlanId, StringComparer.Ordinal)
            || (!string.IsNullOrWhiteSpace(lineItem.OfferId)
                && !allowedOffers.Contains(lineItem.OfferId, StringComparer.Ordinal)))
            return UnprocessableEntity(new { code = "unrecognized_product_or_offer" });

        // The Android BillingClient must set obfuscatedAccountId to this stable,
        // non-reversible account binding when launching the purchase flow.
        var expectedAccountId = ComputeObfuscatedAccountId(_current.UserId.Value);
        if (string.IsNullOrWhiteSpace(purchase.ObfuscatedExternalAccountId)
            || !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expectedAccountId),
                Encoding.UTF8.GetBytes(purchase.ObfuscatedExternalAccountId)))
            return UnprocessableEntity(new { code = "purchase_account_mismatch" });

        var tokenHash = _tokenProtector.ComputeTokenHash(body.PurchaseToken);
        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        var record = await _db.GooglePlayPurchaseRecords
            .SingleOrDefaultAsync(x => x.PurchaseTokenHash == tokenHash, ct);
        if (record is not null && (record.UserId != _current.UserId.Value
            || record.FamilyId != _current.FamilyId.Value))
            return Conflict(new { code = "purchase_already_claimed" });

        if (record is null
            && entitlementKeys.Contains("core", StringComparer.Ordinal)
            && !string.IsNullOrWhiteSpace(lineItem.OfferId))
        {
            var coreTrialOfferIds = _configuration.GetSection("Billing:GooglePlay:Products")
                .GetChildren()
                .Where(section => SplitSetting(section["Entitlements"]).Contains("core", StringComparer.Ordinal))
                .Select(section => section["TrialOfferId"])
                .Where(offerId => !string.IsNullOrWhiteSpace(offerId))
                .Select(offerId => offerId!)
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            if (coreTrialOfferIds.Contains(lineItem.OfferId, StringComparer.Ordinal))
            {
                var previouslyUsedOfferIds = await _db.GooglePlayPurchaseRecords
                    .AsNoTracking()
                    .Where(x => (x.UserId == _current.UserId.Value || x.FamilyId == _current.FamilyId.Value)
                        && x.OfferId != null)
                    .Select(x => x.OfferId)
                    .ToListAsync(ct);

                if (GooglePlayTrialEligibilityPolicy.HasAlreadyUsedCoreTrial(
                    lineItem.OfferId,
                    coreTrialOfferIds,
                    previouslyUsedOfferIds))
                    return Conflict(new { code = "core_trial_already_used" });
            }
        }

        var now = DateTime.UtcNow;
        if (record is null)
        {
            record = new GooglePlayPurchaseRecord
            {
                FamilyId = _current.FamilyId.Value,
                UserId = _current.UserId.Value,
                PurchaseTokenHash = tokenHash,
                EncryptedPurchaseToken = _tokenProtector.Protect(body.PurchaseToken),
                ProductId = lineItem.ProductId,
                BasePlanId = lineItem.BasePlanId,
                OfferId = lineItem.OfferId,
                OrderId = purchase.LatestOrderId,
                PurchaseState = purchase.SubscriptionState,
                PurchasedAtUtc = purchase.StartTimeUtc?.UtcDateTime,
                ExpiresAtUtc = expiry.UtcDateTime,
                LastVerifiedAtUtc = now,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            _db.GooglePlayPurchaseRecords.Add(record);
        }
        else
        {
            record.ProductId = lineItem.ProductId;
            record.BasePlanId = lineItem.BasePlanId;
            record.OfferId = lineItem.OfferId;
            record.OrderId = purchase.LatestOrderId;
            record.PurchaseState = purchase.SubscriptionState;
            record.PurchasedAtUtc = purchase.StartTimeUtc?.UtcDateTime;
            record.ExpiresAtUtc = expiry.UtcDateTime;
            record.LastVerifiedAtUtc = now;
            record.UpdatedAtUtc = now;
        }

        if (!string.Equals(purchase.AcknowledgementState, "ACKNOWLEDGEMENT_STATE_PENDING", StringComparison.Ordinal)
            && !string.Equals(purchase.AcknowledgementState, "ACKNOWLEDGEMENT_STATE_ACKNOWLEDGED", StringComparison.Ordinal))
            return UnprocessableEntity(new { code = "purchase_acknowledgement_state_invalid" });

        if (string.Equals(purchase.AcknowledgementState, "ACKNOWLEDGEMENT_STATE_PENDING", StringComparison.Ordinal))
        {
            try
            {
                await _googlePlay.AcknowledgeSubscriptionAsync(lineItem.ProductId, body.PurchaseToken, ct);
            }
            catch (HttpRequestException)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { code = "google_play_acknowledgement_failed" });
            }
        }

        var hasLifetimeReferral = await _db.FamilyReferralRedemptions
            .AsNoTracking()
            .AnyAsync(x => x.FamilyId == _current.FamilyId.Value, ct);

        if (!hasLifetimeReferral)
        {
            foreach (var entitlementKey in entitlementKeys)
            {
                var entitlement = await _db.FamilyEntitlements
                    .SingleOrDefaultAsync(x => x.FamilyId == _current.FamilyId.Value
                        && x.EntitlementKey == entitlementKey, ct);
                if (entitlement is null)
                {
                    entitlement = new FamilyEntitlement
                    {
                        FamilyId = _current.FamilyId.Value,
                        EntitlementKey = entitlementKey
                    };
                    _db.FamilyEntitlements.Add(entitlement);
                }

                entitlement.Status = "Active";
                entitlement.ValidFromUtc = purchase.StartTimeUtc?.UtcDateTime;
                entitlement.ValidUntilUtc = expiry.UtcDateTime;
                entitlement.SourcePurchaseId = record.Id;
                entitlement.UpdatedAtUtc = now;
            }
        }
        try
        {
            await _db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException exception)
        {
            _logger.LogWarning(exception, "Google Play purchase persistence conflict for user {UserId}.", _current.UserId);
            return Conflict(new { code = "purchase_claim_conflict" });
        }

        return Ok(new
        {
            verified = true,
            subscriptionState = purchase.SubscriptionState,
            productId = lineItem.ProductId,
            expiresAtUtc = expiry,
            entitlements = entitlementKeys
        });
    }

    private bool IsBillingVerificationConfigured()
        => _googlePlay.IsConfigured
            && _tokenProtector is not null
            && string.Equals(_configuration["Billing:DataProtection:Enabled"], "true", StringComparison.OrdinalIgnoreCase);

    public static string ComputeObfuscatedAccountId(Guid userId)
        => GooglePlayAccountBinding.ComputeObfuscatedAccountId(userId);

    private static string[] SplitSetting(string? value)
        => value?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.Ordinal)
            .ToArray() ?? [];

    private static bool IsSafeEntitlementKey(string value)
        => value is "core" or "location" or "finance";
}

public sealed record VerifyGooglePlayPurchaseBody(string PurchaseToken);
public sealed record GooglePlayBillingCatalog(string PackageName, IReadOnlyList<GooglePlayCatalogProduct> Products);
public sealed record GooglePlayCatalogProduct(
    string ProductId,
    string[] Entitlements,
    string? MonthlyBasePlanId,
    string? AnnualBasePlanId,
    string[] BasePlanIds,
    string[] PublicOfferIds,
    string? TrialOfferId);
