using System.Text;
using System.Text.Json;
using FamilyOS.Api.Billing;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Billing;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace FamilyOS.Api.Tests.Billing;

public sealed class GooglePlayNotificationParserTests
{
    internal static string Envelope(object payload) => JsonSerializer.Serialize(new
    {
        message = new
        {
            data = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload))),
            messageId = "136969346945"
        },
        subscription = "projects/familyos/subscriptions/play-rtdn"
    });

    [Fact]
    public void Subscription_notification_is_parsed()
    {
        var envelope = Envelope(new
        {
            version = "1.0",
            packageName = "com.familyos.app",
            eventTimeMillis = "1503349566168",
            subscriptionNotification = new { version = "1.0", notificationType = 12, purchaseToken = "token-1", subscriptionId = "core" }
        });

        Assert.True(GooglePlayNotificationParser.TryParse(envelope, out var notification));
        Assert.Equal("com.familyos.app", notification!.PackageName);
        Assert.Equal(GooglePlayNotificationKinds.Subscription, notification.Kind);
        Assert.Equal(12, notification.NotificationType);
        Assert.Equal("token-1", notification.PurchaseToken);
        Assert.Equal("core", notification.SubscriptionId);
    }

    [Fact]
    public void Voided_purchase_notification_is_parsed_with_product_type()
    {
        var envelope = Envelope(new
        {
            packageName = "com.familyos.app",
            voidedPurchaseNotification = new { purchaseToken = "token-2", orderId = "GPA.1", productType = 1, refundType = 1 }
        });

        Assert.True(GooglePlayNotificationParser.TryParse(envelope, out var notification));
        Assert.Equal(GooglePlayNotificationKinds.VoidedPurchase, notification!.Kind);
        Assert.Equal(1, notification.NotificationType);
        Assert.Equal("token-2", notification.PurchaseToken);
    }

    [Theory]
    [InlineData("testNotification", GooglePlayNotificationKinds.Test)]
    [InlineData("oneTimeProductNotification", GooglePlayNotificationKinds.OneTimeProduct)]
    [InlineData("somethingNew", GooglePlayNotificationKinds.Unknown)]
    public void Other_notifications_are_classified(string property, string kind)
    {
        var payload = new Dictionary<string, object> { ["packageName"] = "com.familyos.app", [property] = new { version = "1.0" } };

        Assert.True(GooglePlayNotificationParser.TryParse(Envelope(payload), out var notification));
        Assert.Equal(kind, notification!.Kind);
        Assert.Null(notification.PurchaseToken);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"message\":{}}")]
    [InlineData("{\"message\":{\"data\":\"***not-base64***\"}}")]
    [InlineData("{\"message\":{\"data\":\"bm90IGpzb24=\"}}")]
    [InlineData("{\"message\":{\"data\":\"WzEsMl0=\"}}")]
    public void Malformed_envelopes_are_rejected(string? envelope)
    {
        Assert.False(GooglePlayNotificationParser.TryParse(envelope, out _));
    }

    [Fact]
    public void Oversized_envelopes_are_rejected()
    {
        var envelope = Envelope(new { packageName = new string('x', GooglePlayNotificationParser.MaximumEnvelopeBytes) });

        Assert.False(GooglePlayNotificationParser.TryParse(envelope, out _));
    }
}

public sealed class GooglePlayNotificationProcessorTests
{
    private const string Package = "com.familyos.app";

    [Fact]
    public async Task Subscription_notification_reverifies_the_matching_purchase()
    {
        var (db, record) = await SeedAsync();
        var reconciler = new FakeReconciler(new(false, EntitlementDecisionReasons.PurchaseNotActive));

        var result = await Create(db, reconciler).ProcessAsync(Subscription("token-1", 13), CancellationToken.None);

        Assert.Equal(GooglePlayNotificationOutcome.Acknowledged, result.Outcome);
        Assert.Equal(EntitlementDecisionReasons.PurchaseNotActive, result.Detail);
        Assert.Equal([record.Id], reconciler.Reconciled);
    }

    [Fact]
    public async Task Voided_subscription_reverifies_the_matching_purchase()
    {
        var (db, record) = await SeedAsync();
        var reconciler = new FakeReconciler(new(false, EntitlementDecisionReasons.PurchaseNotActive));
        var voided = new GooglePlayDeveloperNotification(Package, GooglePlayNotificationKinds.VoidedPurchase,
            GooglePlayNotificationProcessor.VoidedSubscriptionProductType, "token-1", null);

        var result = await Create(db, reconciler).ProcessAsync(voided, CancellationToken.None);

        Assert.Equal(GooglePlayNotificationOutcome.Acknowledged, result.Outcome);
        Assert.Equal([record.Id], reconciler.Reconciled);
    }

    [Theory]
    [InlineData(EntitlementDecisionReasons.VerificationUnavailable)]
    [InlineData(EntitlementDecisionReasons.BillingNotConfigured)]
    public async Task Unavailable_verification_asks_pubsub_to_retry(string reason)
    {
        var (db, _) = await SeedAsync();

        var result = await Create(db, new FakeReconciler(new(false, reason)))
            .ProcessAsync(Subscription("token-1", 2), CancellationToken.None);

        Assert.Equal(GooglePlayNotificationOutcome.RetryLater, result.Outcome);
    }

    [Fact]
    public async Task Unclaimed_purchase_is_acknowledged_without_reconciliation()
    {
        var (db, _) = await SeedAsync();
        var reconciler = new FakeReconciler(new(true, EntitlementDecisionReasons.RenewedFromGooglePlay));

        var result = await Create(db, reconciler).ProcessAsync(Subscription("unknown-token", 4), CancellationToken.None);

        Assert.Equal(GooglePlayNotificationOutcome.Acknowledged, result.Outcome);
        Assert.Equal("purchase_not_claimed", result.Detail);
        Assert.Empty(reconciler.Reconciled);
    }

    [Fact]
    public async Task Notification_for_another_package_is_rejected_without_lookup()
    {
        var (db, _) = await SeedAsync();
        var reconciler = new FakeReconciler(new(true, EntitlementDecisionReasons.RenewedFromGooglePlay));
        var notification = Subscription("token-1", 2) with { PackageName = "com.attacker.app" };

        var result = await Create(db, reconciler).ProcessAsync(notification, CancellationToken.None);

        Assert.Equal(GooglePlayNotificationOutcome.Rejected, result.Outcome);
        Assert.Empty(reconciler.Reconciled);
    }

    [Theory]
    [InlineData(GooglePlayNotificationKinds.Test, GooglePlayNotificationOutcome.Acknowledged)]
    [InlineData(GooglePlayNotificationKinds.OneTimeProduct, GooglePlayNotificationOutcome.Acknowledged)]
    [InlineData(GooglePlayNotificationKinds.Unknown, GooglePlayNotificationOutcome.Rejected)]
    public async Task Non_subscription_notifications_do_not_touch_entitlements(string kind, GooglePlayNotificationOutcome outcome)
    {
        var (db, _) = await SeedAsync();
        var reconciler = new FakeReconciler(new(true, EntitlementDecisionReasons.RenewedFromGooglePlay));

        var result = await Create(db, reconciler).ProcessAsync(
            new GooglePlayDeveloperNotification(Package, kind, null, "token-1", null), CancellationToken.None);

        Assert.Equal(outcome, result.Outcome);
        Assert.Empty(reconciler.Reconciled);
    }

    [Fact]
    public async Task Voided_one_time_product_is_ignored()
    {
        var (db, _) = await SeedAsync();
        var reconciler = new FakeReconciler(new(true, EntitlementDecisionReasons.RenewedFromGooglePlay));

        var result = await Create(db, reconciler).ProcessAsync(
            new GooglePlayDeveloperNotification(Package, GooglePlayNotificationKinds.VoidedPurchase, 2, "token-1", null),
            CancellationToken.None);

        Assert.Equal(GooglePlayNotificationOutcome.Acknowledged, result.Outcome);
        Assert.Empty(reconciler.Reconciled);
    }

    [Fact]
    public async Task Missing_purchase_token_is_rejected()
    {
        var (db, _) = await SeedAsync();

        var result = await Create(db, new FakeReconciler(new(true, "x")))
            .ProcessAsync(Subscription(null, 2), CancellationToken.None);

        Assert.Equal(GooglePlayNotificationOutcome.Rejected, result.Outcome);
    }

    [Fact]
    public async Task Missing_package_configuration_asks_for_retry()
    {
        var (db, _) = await SeedAsync();
        var reconciler = new FakeReconciler(new(true, "x"));
        var processor = new GooglePlayNotificationProcessor(db, reconciler,
            new ConfigurationBuilder().Build(), NullLogger<GooglePlayNotificationProcessor>.Instance, new HashingProtector());

        var result = await processor.ProcessAsync(Subscription("token-1", 2), CancellationToken.None);

        Assert.Equal(GooglePlayNotificationOutcome.RetryLater, result.Outcome);
        Assert.Empty(reconciler.Reconciled);
    }

    private static GooglePlayDeveloperNotification Subscription(string? token, int type)
        => new(Package, GooglePlayNotificationKinds.Subscription, type, token, "core");

    private static GooglePlayNotificationProcessor Create(FamilyOsDbContext db, IGooglePlayEntitlementReconciler reconciler)
        => new(db, reconciler,
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Billing:GooglePlay:PackageName"] = Package
            }).Build(),
            NullLogger<GooglePlayNotificationProcessor>.Instance,
            new HashingProtector());

    private static async Task<(FamilyOsDbContext, GooglePlayPurchaseRecord)> SeedAsync()
    {
        var db = new FamilyOsDbContext(new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var record = new GooglePlayPurchaseRecord
        {
            FamilyId = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            PurchaseTokenHash = new HashingProtector().ComputeTokenHash("token-1"),
            EncryptedPurchaseToken = [1],
            ProductId = "core"
        };
        db.GooglePlayPurchaseRecords.Add(record);
        await db.SaveChangesAsync();
        return (db, record);
    }

    private sealed class FakeReconciler(EntitlementReconciliationResult result) : IGooglePlayEntitlementReconciler
    {
        public List<Guid> Reconciled { get; } = new();

        public Task<EntitlementReconciliationResult> ReconcileAsync(Guid familyId, CancellationToken ct)
            => throw new NotSupportedException("Notifications must use the forced, per-purchase path.");

        public Task<EntitlementReconciliationResult> ReconcilePurchaseAsync(Guid purchaseRecordId, CancellationToken ct)
        {
            Reconciled.Add(purchaseRecordId);
            return Task.FromResult(result);
        }
    }

    private sealed class HashingProtector : IGooglePlayPurchaseTokenProtector
    {
        public byte[] Protect(string purchaseToken) => throw new NotSupportedException();
        public string Unprotect(byte[] protectedPurchaseToken) => throw new NotSupportedException();
        public string ComputeTokenHash(string purchaseToken)
            => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(purchaseToken)));
    }
}
