using System.Text;
using System.Text.Json;
using FamilyOS.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using Prometheus;

namespace FamilyOS.Api.Billing;

/// <summary>What the push endpoint should answer, so Pub/Sub acknowledges or redelivers.</summary>
public enum GooglePlayNotificationOutcome
{
    /// <summary>Processed, or safely ignored (test, one-time product, unknown purchase). Acknowledge.</summary>
    Acknowledged,
    /// <summary>Malformed or for another app. Acknowledge (redelivery cannot fix it) but record it.</summary>
    Rejected,
    /// <summary>Google or billing configuration unavailable. Return a 5xx so Pub/Sub retries.</summary>
    RetryLater
}

public sealed record GooglePlayNotificationResult(GooglePlayNotificationOutcome Outcome, string Detail);

/// <summary>
/// A decoded Google Play Real-time Developer Notification. Only the fields FamilyOS acts on
/// are kept; the purchase token is never logged or persisted in clear text.
/// </summary>
public sealed record GooglePlayDeveloperNotification(
    string? PackageName,
    string Kind,
    int? NotificationType,
    string? PurchaseToken,
    string? SubscriptionId);

public static class GooglePlayNotificationKinds
{
    public const string Subscription = "subscription";
    public const string VoidedPurchase = "voided_purchase";
    public const string OneTimeProduct = "one_time_product";
    public const string Test = "test";
    public const string Unknown = "unknown";
}

/// <summary>Parses the Pub/Sub push envelope and the base64 RTDN payload it carries.</summary>
public static class GooglePlayNotificationParser
{
    public const int MaximumEnvelopeBytes = 64 * 1024;

    public static bool TryParse(string? envelopeJson, out GooglePlayDeveloperNotification? notification)
    {
        notification = null;
        if (string.IsNullOrWhiteSpace(envelopeJson) || Encoding.UTF8.GetByteCount(envelopeJson) > MaximumEnvelopeBytes)
            return false;

        try
        {
            using var envelope = JsonDocument.Parse(envelopeJson);
            if (!envelope.RootElement.TryGetProperty("message", out var message)
                || message.ValueKind != JsonValueKind.Object
                || !message.TryGetProperty("data", out var data)
                || data.ValueKind != JsonValueKind.String)
                return false;

            var payload = Encoding.UTF8.GetString(Convert.FromBase64String(data.GetString()!));
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return false;

            var packageName = GetString(root, "packageName");
            if (root.TryGetProperty("subscriptionNotification", out var subscription) && subscription.ValueKind == JsonValueKind.Object)
            {
                notification = new(packageName, GooglePlayNotificationKinds.Subscription,
                    subscription.TryGetProperty("notificationType", out var type) && type.TryGetInt32(out var value) ? value : null,
                    GetString(subscription, "purchaseToken"),
                    GetString(subscription, "subscriptionId"));
                return true;
            }

            if (root.TryGetProperty("voidedPurchaseNotification", out var voided) && voided.ValueKind == JsonValueKind.Object)
            {
                notification = new(packageName, GooglePlayNotificationKinds.VoidedPurchase,
                    voided.TryGetProperty("productType", out var productType) && productType.TryGetInt32(out var productValue) ? productValue : null,
                    GetString(voided, "purchaseToken"),
                    null);
                return true;
            }

            var kind = root.TryGetProperty("oneTimeProductNotification", out _) ? GooglePlayNotificationKinds.OneTimeProduct
                : root.TryGetProperty("testNotification", out _) ? GooglePlayNotificationKinds.Test
                : GooglePlayNotificationKinds.Unknown;
            notification = new(packageName, kind, null, null, null);
            return true;
        }
        catch (Exception exception) when (exception is JsonException or FormatException or InvalidOperationException)
        {
            return false;
        }
    }

    private static string? GetString(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

public interface IGooglePlayNotificationProcessor
{
    Task<GooglePlayNotificationResult> ProcessAsync(GooglePlayDeveloperNotification notification, CancellationToken ct);
}

/// <summary>
/// Applies RTDN events by re-verifying the referenced purchase with Google Play
/// (<see cref="IGooglePlayEntitlementReconciler.ReconcilePurchaseAsync"/>). The notification
/// type is only a hint: access always follows Google's current state, so duplicate,
/// out-of-order and replayed notifications converge on the same result.
/// </summary>
public sealed class GooglePlayNotificationProcessor : IGooglePlayNotificationProcessor
{
    /// <summary>voidedPurchaseNotification.productType value for subscriptions.</summary>
    public const int VoidedSubscriptionProductType = 1;

    private static readonly Counter Notifications = Metrics.CreateCounter(
        "familyos_google_play_notifications_total",
        "Google Play Real-time Developer Notifications by kind and outcome.",
        new CounterConfiguration { LabelNames = ["kind", "outcome"] });

    private readonly IFamilyOsDbContext _db;
    private readonly IGooglePlayEntitlementReconciler _reconciler;
    private readonly IGooglePlayPurchaseTokenProtector? _tokenProtector;
    private readonly IConfiguration _configuration;
    private readonly ILogger<GooglePlayNotificationProcessor> _logger;

    public GooglePlayNotificationProcessor(
        IFamilyOsDbContext db,
        IGooglePlayEntitlementReconciler reconciler,
        IConfiguration configuration,
        ILogger<GooglePlayNotificationProcessor> logger,
        IGooglePlayPurchaseTokenProtector? tokenProtector = null)
    {
        _db = db;
        _reconciler = reconciler;
        _configuration = configuration;
        _logger = logger;
        _tokenProtector = tokenProtector;
    }

    public async Task<GooglePlayNotificationResult> ProcessAsync(GooglePlayDeveloperNotification notification, CancellationToken ct)
    {
        var result = await ProcessCoreAsync(notification, ct);
        Notifications.WithLabels(notification.Kind, result.Outcome.ToString()).Inc();
        _logger.LogInformation(
            "Google Play notification processed: kind={Kind}; type={NotificationType}; outcome={Outcome}; detail={Detail}.",
            notification.Kind, notification.NotificationType, result.Outcome, result.Detail);
        return result;
    }

    private async Task<GooglePlayNotificationResult> ProcessCoreAsync(GooglePlayDeveloperNotification notification, CancellationToken ct)
    {
        var expectedPackage = _configuration["Billing:GooglePlay:PackageName"];
        if (string.IsNullOrWhiteSpace(expectedPackage))
            return new(GooglePlayNotificationOutcome.RetryLater, EntitlementDecisionReasons.BillingNotConfigured);
        if (!string.Equals(notification.PackageName, expectedPackage, StringComparison.Ordinal))
            return new(GooglePlayNotificationOutcome.Rejected, "package_mismatch");

        switch (notification.Kind)
        {
            case GooglePlayNotificationKinds.Test:
                return new(GooglePlayNotificationOutcome.Acknowledged, "test_notification");
            case GooglePlayNotificationKinds.Subscription:
                break;
            case GooglePlayNotificationKinds.VoidedPurchase when notification.NotificationType == VoidedSubscriptionProductType:
                break;
            case GooglePlayNotificationKinds.VoidedPurchase:
            case GooglePlayNotificationKinds.OneTimeProduct:
                return new(GooglePlayNotificationOutcome.Acknowledged, "not_a_subscription");
            default:
                return new(GooglePlayNotificationOutcome.Rejected, "unknown_notification");
        }

        if (string.IsNullOrWhiteSpace(notification.PurchaseToken))
            return new(GooglePlayNotificationOutcome.Rejected, "missing_purchase_token");
        if (_tokenProtector is null)
            return new(GooglePlayNotificationOutcome.RetryLater, EntitlementDecisionReasons.BillingNotConfigured);

        var tokenHash = _tokenProtector.ComputeTokenHash(notification.PurchaseToken);
        var recordId = await _db.GooglePlayPurchaseRecords
            .AsNoTracking()
            .Where(x => x.PurchaseTokenHash == tokenHash)
            .Select(x => (Guid?)x.Id)
            .SingleOrDefaultAsync(ct);
        if (recordId is null)
        {
            // Purchases are claimed by the app's verify call; a notification can arrive first.
            // Verification reads Google's live state, so nothing is lost by acknowledging.
            return new(GooglePlayNotificationOutcome.Acknowledged, "purchase_not_claimed");
        }

        var reconciliation = await _reconciler.ReconcilePurchaseAsync(recordId.Value, ct);
        return reconciliation.Reason is EntitlementDecisionReasons.VerificationUnavailable or EntitlementDecisionReasons.BillingNotConfigured
            ? new(GooglePlayNotificationOutcome.RetryLater, reconciliation.Reason)
            : new(GooglePlayNotificationOutcome.Acknowledged, reconciliation.Reason);
    }
}
