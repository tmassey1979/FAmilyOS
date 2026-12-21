using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Billing;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Api.Billing;

/// <summary>
/// Non-sensitive reasons for the server's core-membership decision. These values may be
/// logged and returned to the authenticated household; they never contain purchase tokens,
/// order IDs or other billing identifiers.
/// </summary>
public static class EntitlementDecisionReasons
{
    public const string NoHousehold = "no_household";
    public const string ActiveEntitlement = "active_entitlement";
    public const string RenewedFromGooglePlay = "renewed_from_google_play";
    public const string NoPurchaseOnRecord = "no_purchase_on_record";
    public const string ReferralAccessInactive = "referral_access_inactive";
    public const string RecentlyVerifiedInactive = "recently_verified_inactive";
    public const string PurchaseNotActive = "purchase_not_active";
    public const string PurchaseAccountMismatch = "purchase_account_mismatch";
    public const string UnrecognizedProduct = "unrecognized_product";
    public const string VerificationUnavailable = "verification_unavailable";
    public const string BillingNotConfigured = "billing_not_configured";
    public const string PurchaseNotFound = "purchase_not_found";
    public const string ReferralAccess = "referral_access";
}

public sealed record EntitlementReconciliationResult(bool HasActiveCoreEntitlement, string Reason);

public interface IGooglePlayEntitlementReconciler
{
    /// <summary>
    /// Ensures the household's stored entitlement reflects Google Play's current state for
    /// a previously verified purchase. Fails closed: an unverifiable purchase never unlocks access.
    /// </summary>
    Task<EntitlementReconciliationResult> ReconcileAsync(Guid familyId, CancellationToken ct);

    /// <summary>
    /// Re-verifies one stored purchase with Google Play now, whatever the household's current
    /// entitlement, and applies the result. Used for Real-time Developer Notifications so
    /// cancellations, holds, refunds and revocations close access before the stored expiry.
    /// Idempotent: the outcome depends only on Google's current state.
    /// </summary>
    Task<EntitlementReconciliationResult> ReconcilePurchaseAsync(Guid purchaseRecordId, CancellationToken ct);
}

/// <summary>
/// Re-verifies a household's stored Google Play purchase when its persisted core entitlement
/// has lapsed. Entitlement rows are written with the paid-through expiry that Google reported
/// at verification time, so without this step every renewal (and every trial converting to a
/// paid period) leaves an active subscriber looking expired and routed back to checkout.
/// </summary>
public sealed class GooglePlayEntitlementReconciler : IGooglePlayEntitlementReconciler
{
    /// <summary>
    /// Minimum time between Google lookups for an inactive household, so repeated
    /// <c>/api/me</c> calls from an expired household do not hammer the Publisher API.
    /// </summary>
    public static readonly TimeSpan InactiveRecheckInterval = TimeSpan.FromMinutes(5);

    private static readonly string[] FullMembershipEntitlements = ["core", "location", "finance"];

    private readonly IFamilyOsDbContext _db;
    private readonly IGooglePlayDeveloperApiClient _googlePlay;
    private readonly IConfiguration _configuration;
    private readonly ILogger<GooglePlayEntitlementReconciler> _logger;
    private readonly IGooglePlayPurchaseTokenProtector? _tokenProtector;
    private readonly TimeProvider _time;

    public GooglePlayEntitlementReconciler(
        IFamilyOsDbContext db,
        IGooglePlayDeveloperApiClient googlePlay,
        IConfiguration configuration,
        ILogger<GooglePlayEntitlementReconciler> logger,
        IGooglePlayPurchaseTokenProtector? tokenProtector = null,
        TimeProvider? time = null)
    {
        _db = db;
        _googlePlay = googlePlay;
        _configuration = configuration;
        _logger = logger;
        _tokenProtector = tokenProtector;
        _time = time ?? TimeProvider.System;
    }

    public async Task<EntitlementReconciliationResult> ReconcileAsync(Guid familyId, CancellationToken ct)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        if (await HasActiveCoreAsync(familyId, now, ct))
            return new(true, EntitlementDecisionReasons.ActiveEntitlement);

        // Referral lifetime access is granted without expiry and is never replaced by Play state.
        if (await _db.FamilyReferralRedemptions.AsNoTracking().AnyAsync(x => x.FamilyId == familyId, ct))
            return Decide(familyId, false, EntitlementDecisionReasons.ReferralAccessInactive);

        var record = await _db.GooglePlayPurchaseRecords
            .Where(x => x.FamilyId == familyId)
            .OrderByDescending(x => x.ExpiresAtUtc)
            .ThenByDescending(x => x.UpdatedAtUtc)
            .FirstOrDefaultAsync(ct);
        if (record is null)
            return Decide(familyId, false, EntitlementDecisionReasons.NoPurchaseOnRecord);

        if (record.LastVerifiedAtUtc is { } lastVerified && now - lastVerified < InactiveRecheckInterval)
            return Decide(familyId, false, EntitlementDecisionReasons.RecentlyVerifiedInactive);

        return await VerifyAndApplyAsync(record, now, ct);
    }

    public async Task<EntitlementReconciliationResult> ReconcilePurchaseAsync(Guid purchaseRecordId, CancellationToken ct)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var record = await _db.GooglePlayPurchaseRecords.SingleOrDefaultAsync(x => x.Id == purchaseRecordId, ct);
        if (record is null)
            return new(false, EntitlementDecisionReasons.PurchaseNotFound);

        // Referral lifetime access is granted without expiry and is never replaced by Play state.
        if (await _db.FamilyReferralRedemptions.AsNoTracking().AnyAsync(x => x.FamilyId == record.FamilyId, ct))
            return Decide(record.FamilyId, await HasActiveCoreAsync(record.FamilyId, now, ct), EntitlementDecisionReasons.ReferralAccess);

        return await VerifyAndApplyAsync(record, now, ct);
    }

    private async Task<EntitlementReconciliationResult> VerifyAndApplyAsync(
        GooglePlayPurchaseRecord record,
        DateTime now,
        CancellationToken ct)
    {
        var familyId = record.FamilyId;
        if (!_googlePlay.IsConfigured || _tokenProtector is null
            || !string.Equals(_configuration["Billing:DataProtection:Enabled"], "true", StringComparison.OrdinalIgnoreCase))
            return Decide(familyId, false, EntitlementDecisionReasons.BillingNotConfigured);

        GooglePlaySubscriptionSnapshot purchase;
        try
        {
            var token = _tokenProtector.Unprotect(record.EncryptedPurchaseToken);
            purchase = await _googlePlay.GetSubscriptionAsync(token, ct);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException
            or JsonException or CryptographicException or ArgumentException)
        {
            // Do not record LastVerifiedAtUtc: a transient outage should be retried promptly.
            _logger.LogWarning(
                "Google Play entitlement reconciliation could not verify family {FamilyId}: {ErrorType}.",
                familyId, exception.GetType().Name);
            return Decide(familyId, false, EntitlementDecisionReasons.VerificationUnavailable);
        }

        record.PurchaseState = purchase.SubscriptionState;
        record.OrderId = purchase.LatestOrderId ?? record.OrderId;
        record.LastVerifiedAtUtc = now;
        record.UpdatedAtUtc = now;

        var reason = Evaluate(record, purchase, now, out var expiry);
        if (reason is null)
        {
            record.ExpiresAtUtc = expiry!.Value;
            foreach (var key in FullMembershipEntitlements)
            {
                var entitlement = await _db.FamilyEntitlements
                    .SingleOrDefaultAsync(x => x.FamilyId == familyId && x.EntitlementKey == key, ct);
                if (entitlement is null)
                {
                    entitlement = new FamilyEntitlement { FamilyId = familyId, EntitlementKey = key };
                    _db.FamilyEntitlements.Add(entitlement);
                }

                // Never let an older purchase shorten access granted by a newer one.
                if (entitlement.Status == "Active"
                    && entitlement.SourcePurchaseId.HasValue
                    && entitlement.SourcePurchaseId != record.Id
                    && entitlement.ValidUntilUtc > expiry.Value)
                    continue;

                entitlement.Status = "Active";
                entitlement.ValidFromUtc ??= purchase.StartTimeUtc?.UtcDateTime ?? record.PurchasedAtUtc;
                entitlement.ValidUntilUtc = expiry.Value;
                entitlement.SourcePurchaseId = record.Id;
                entitlement.UpdatedAtUtc = now;
            }
        }
        else
        {
            // Close any entitlement still sourced from this purchase so a revoked or refunded
            // subscription cannot keep access until a stale expiry.
            var sourced = await _db.FamilyEntitlements
                .Where(x => x.FamilyId == familyId && x.SourcePurchaseId == record.Id && x.Status == "Active")
                .ToListAsync(ct);
            foreach (var entitlement in sourced)
            {
                entitlement.Status = "Inactive";
                if (!entitlement.ValidUntilUtc.HasValue || entitlement.ValidUntilUtc > now)
                    entitlement.ValidUntilUtc = now;
                entitlement.UpdatedAtUtc = now;
            }
        }

        await _db.SaveChangesAsync(ct);
        return reason is null
            ? Decide(familyId, true, EntitlementDecisionReasons.RenewedFromGooglePlay)
            : Decide(familyId, false, reason);
    }

    private string? Evaluate(
        GooglePlayPurchaseRecord record,
        GooglePlaySubscriptionSnapshot purchase,
        DateTime now,
        out DateTime? expiry)
    {
        expiry = null;
        if (purchase.LineItems.Count != 1)
            return EntitlementDecisionReasons.PurchaseNotActive;

        var lineItem = purchase.LineItems[0];
        if (!GooglePlaySubscriptionStatePolicy.GrantsAccess(
                purchase.SubscriptionState, lineItem.ExpiresAtUtc, new DateTimeOffset(now, TimeSpan.Zero)))
            return EntitlementDecisionReasons.PurchaseNotActive;

        // The purchase must still be bound to the account that originally claimed it.
        var expectedAccountId = GooglePlayAccountBinding.ComputeObfuscatedAccountId(record.UserId);
        if (string.IsNullOrWhiteSpace(purchase.ObfuscatedExternalAccountId)
            || !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expectedAccountId),
                Encoding.UTF8.GetBytes(purchase.ObfuscatedExternalAccountId)))
            return EntitlementDecisionReasons.PurchaseAccountMismatch;

        var productSetting = _configuration.GetSection("Billing:GooglePlay:Products")
            .GetChildren()
            .FirstOrDefault(x => string.Equals(x.Key, lineItem.ProductId, StringComparison.Ordinal));
        var entitlementKeys = Split(productSetting?["Entitlements"]);
        var allowedBasePlans = Split(productSetting?["BasePlans"])
            .Concat(new[] { productSetting?["MonthlyBasePlanId"], productSetting?["AnnualBasePlanId"] }.OfType<string>())
            .ToHashSet(StringComparer.Ordinal);
        if (!string.Equals(lineItem.ProductId, record.ProductId, StringComparison.Ordinal)
            || !entitlementKeys.ToHashSet(StringComparer.Ordinal).SetEquals(FullMembershipEntitlements)
            || string.IsNullOrWhiteSpace(lineItem.BasePlanId)
            || !allowedBasePlans.Contains(lineItem.BasePlanId))
            return EntitlementDecisionReasons.UnrecognizedProduct;

        record.BasePlanId = lineItem.BasePlanId;
        record.OfferId = lineItem.OfferId;
        expiry = lineItem.ExpiresAtUtc!.Value.UtcDateTime;
        return null;
    }

    private Task<bool> HasActiveCoreAsync(Guid familyId, DateTime now, CancellationToken ct)
        => _db.FamilyEntitlements
            .AsNoTracking()
            .AnyAsync(x => x.FamilyId == familyId
                && x.EntitlementKey == "core"
                && x.Status == "Active"
                && (!x.ValidFromUtc.HasValue || x.ValidFromUtc <= now)
                && (!x.ValidUntilUtc.HasValue || x.ValidUntilUtc > now), ct);

    private EntitlementReconciliationResult Decide(Guid familyId, bool active, string reason)
    {
        _logger.LogInformation(
            "Core entitlement decision for family {FamilyId}: active={Active}; reason={Reason}.",
            familyId, active, reason);
        return new(active, reason);
    }

    private static string[] Split(string? value)
        => value?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
}
