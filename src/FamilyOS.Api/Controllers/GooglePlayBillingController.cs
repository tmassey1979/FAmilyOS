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
    private static readonly HashSet<string> GrantingStates = new(StringComparer.Ordinal)
    {
        "SUBSCRIPTION_STATE_ACTIVE",
        "SUBSCRIPTION_STATE_IN_GRACE_PERIOD",
        "SUBSCRIPTION_STATE_CANCELED"
    };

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

        if (!GrantingStates.Contains(purchase.SubscriptionState)
            || purchase.LineItems.Count != 1
            || purchase.LineItems[0].ExpiresAtUtc is not { } expiry
            || expiry <= DateTimeOffset.UtcNow)
            return UnprocessableEntity(new { code = "purchase_not_active" });

        var lineItem = purchase.LineItems[0];
        var productSetting = _configuration.GetSection("Billing:GooglePlay:Products")
            .GetChildren()
            .FirstOrDefault(x => string.Equals(x.Key, lineItem.ProductId, StringComparison.Ordinal));
        var entitlementKeys = SplitSetting(productSetting?["Entitlements"]);
        var allowedBasePlans = SplitSetting(productSetting?["BasePlans"]);
        var allowedOffers = SplitSetting(productSetting?["Offers"]);
        if (entitlementKeys.Length == 0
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

    public static string ComputeObfuscatedAccountId(Guid userId)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("A valid user ID is required.", nameof(userId));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(userId.ToString("N")));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string[] SplitSetting(string? value)
        => value?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.Ordinal)
            .ToArray() ?? [];

    private static bool IsSafeEntitlementKey(string value)
        => value.Length > 0 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
}

public sealed record VerifyGooglePlayPurchaseBody(string PurchaseToken);
