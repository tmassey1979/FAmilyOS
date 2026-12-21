using System.Net;
using FamilyOS.Api.Billing;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Billing;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace FamilyOS.Api.Tests.Billing;

public sealed class GooglePlayEntitlementReconcilerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid FamilyId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [Fact]
    public async Task Renewed_subscription_restores_lapsed_entitlement_for_active_subscriber()
    {
        var (db, record) = await SeedLapsedSubscriberAsync();
        var google = new FakeGooglePlay(Snapshot("SUBSCRIPTION_STATE_ACTIVE", Now.AddDays(30)));
        var reconciler = CreateReconciler(db, google);

        var result = await reconciler.ReconcileAsync(FamilyId, CancellationToken.None);

        Assert.True(result.HasActiveCoreEntitlement);
        Assert.Equal(EntitlementDecisionReasons.RenewedFromGooglePlay, result.Reason);
        Assert.Equal("stored-token", google.LastToken);
        var entitlements = await db.FamilyEntitlements.Where(x => x.FamilyId == FamilyId).ToListAsync();
        Assert.Equal(["core", "finance", "location"], entitlements.Select(x => x.EntitlementKey).Order());
        Assert.All(entitlements, x =>
        {
            Assert.Equal("Active", x.Status);
            Assert.Equal(Now.AddDays(30).UtcDateTime, x.ValidUntilUtc);
            Assert.Equal(record.Id, x.SourcePurchaseId);
        });
        var updated = await db.GooglePlayPurchaseRecords.SingleAsync();
        Assert.Equal(Now.AddDays(30).UtcDateTime, updated.ExpiresAtUtc);
        Assert.Equal(Now.UtcDateTime, updated.LastVerifiedAtUtc);
    }

    [Fact]
    public async Task Active_entitlement_skips_google_lookup()
    {
        var (db, _) = await SeedLapsedSubscriberAsync(entitlementUntil: Now.AddDays(3));
        var google = new FakeGooglePlay(Snapshot("SUBSCRIPTION_STATE_ACTIVE", Now.AddDays(30)));

        var result = await CreateReconciler(db, google).ReconcileAsync(FamilyId, CancellationToken.None);

        Assert.True(result.HasActiveCoreEntitlement);
        Assert.Equal(EntitlementDecisionReasons.ActiveEntitlement, result.Reason);
        Assert.Equal(0, google.Calls);
    }

    [Theory]
    [InlineData("SUBSCRIPTION_STATE_EXPIRED", 30)]
    [InlineData("SUBSCRIPTION_STATE_ON_HOLD", 30)]
    [InlineData("SUBSCRIPTION_STATE_PAUSED", 30)]
    [InlineData("SUBSCRIPTION_STATE_ACTIVE", -1)]
    public async Task Expired_or_revoked_purchase_does_not_unlock_access(string state, int expiryDays)
    {
        var (db, _) = await SeedLapsedSubscriberAsync();
        var google = new FakeGooglePlay(Snapshot(state, Now.AddDays(expiryDays)));

        var result = await CreateReconciler(db, google).ReconcileAsync(FamilyId, CancellationToken.None);

        Assert.False(result.HasActiveCoreEntitlement);
        Assert.Equal(EntitlementDecisionReasons.PurchaseNotActive, result.Reason);
        Assert.DoesNotContain(await db.FamilyEntitlements.ToListAsync(), x => x.Status == "Active");
    }

    [Fact]
    public async Task Purchase_bound_to_another_account_does_not_unlock_access()
    {
        var (db, _) = await SeedLapsedSubscriberAsync();
        var google = new FakeGooglePlay(Snapshot("SUBSCRIPTION_STATE_ACTIVE", Now.AddDays(30),
            accountId: GooglePlayAccountBinding.ComputeObfuscatedAccountId(Guid.NewGuid())));

        var result = await CreateReconciler(db, google).ReconcileAsync(FamilyId, CancellationToken.None);

        Assert.False(result.HasActiveCoreEntitlement);
        Assert.Equal(EntitlementDecisionReasons.PurchaseAccountMismatch, result.Reason);
    }

    [Fact]
    public async Task Unrecognized_product_or_base_plan_does_not_unlock_access()
    {
        var (db, _) = await SeedLapsedSubscriberAsync();
        var google = new FakeGooglePlay(Snapshot("SUBSCRIPTION_STATE_ACTIVE", Now.AddDays(30), basePlanId: "weekly"));

        var result = await CreateReconciler(db, google).ReconcileAsync(FamilyId, CancellationToken.None);

        Assert.False(result.HasActiveCoreEntitlement);
        Assert.Equal(EntitlementDecisionReasons.UnrecognizedProduct, result.Reason);
    }

    [Fact]
    public async Task Google_outage_fails_closed_and_allows_prompt_retry()
    {
        var (db, _) = await SeedLapsedSubscriberAsync();
        var google = new FakeGooglePlay(new HttpRequestException("unavailable", null, HttpStatusCode.ServiceUnavailable));

        var result = await CreateReconciler(db, google).ReconcileAsync(FamilyId, CancellationToken.None);

        Assert.False(result.HasActiveCoreEntitlement);
        Assert.Equal(EntitlementDecisionReasons.VerificationUnavailable, result.Reason);
        Assert.Equal(Now.AddDays(-40).UtcDateTime, (await db.GooglePlayPurchaseRecords.SingleAsync()).LastVerifiedAtUtc);
    }

    [Fact]
    public async Task Missing_billing_configuration_fails_closed()
    {
        var (db, _) = await SeedLapsedSubscriberAsync();
        var google = new FakeGooglePlay(Snapshot("SUBSCRIPTION_STATE_ACTIVE", Now.AddDays(30)));
        var settings = Settings();
        settings["Billing:DataProtection:Enabled"] = "false";

        var result = await CreateReconciler(db, google, settings).ReconcileAsync(FamilyId, CancellationToken.None);

        Assert.False(result.HasActiveCoreEntitlement);
        Assert.Equal(EntitlementDecisionReasons.BillingNotConfigured, result.Reason);
        Assert.Equal(0, google.Calls);
    }

    [Fact]
    public async Task Recently_verified_inactive_purchase_is_not_rechecked()
    {
        var (db, _) = await SeedLapsedSubscriberAsync(lastVerified: Now.AddMinutes(-1));
        var google = new FakeGooglePlay(Snapshot("SUBSCRIPTION_STATE_ACTIVE", Now.AddDays(30)));

        var result = await CreateReconciler(db, google).ReconcileAsync(FamilyId, CancellationToken.None);

        Assert.False(result.HasActiveCoreEntitlement);
        Assert.Equal(EntitlementDecisionReasons.RecentlyVerifiedInactive, result.Reason);
        Assert.Equal(0, google.Calls);
    }

    [Fact]
    public async Task Household_without_purchase_record_is_not_unlocked()
    {
        var db = CreateDb();
        var google = new FakeGooglePlay(Snapshot("SUBSCRIPTION_STATE_ACTIVE", Now.AddDays(30)));

        var result = await CreateReconciler(db, google).ReconcileAsync(FamilyId, CancellationToken.None);

        Assert.False(result.HasActiveCoreEntitlement);
        Assert.Equal(EntitlementDecisionReasons.NoPurchaseOnRecord, result.Reason);
        Assert.Equal(0, google.Calls);
    }

    [Fact]
    public async Task Lifetime_referral_access_is_reported_active_without_google_lookup()
    {
        var db = CreateDb();
        db.FamilyReferralRedemptions.Add(new FamilyReferralRedemption { FamilyId = FamilyId, UserId = UserId, CodeHash = "h", CodeName = "vip" });
        db.FamilyEntitlements.Add(new FamilyEntitlement { FamilyId = FamilyId, EntitlementKey = "core", Status = "Active" });
        await db.SaveChangesAsync();
        var google = new FakeGooglePlay(Snapshot("SUBSCRIPTION_STATE_ACTIVE", Now.AddDays(30)));

        var result = await CreateReconciler(db, google).ReconcileAsync(FamilyId, CancellationToken.None);

        Assert.True(result.HasActiveCoreEntitlement);
        Assert.Equal(0, google.Calls);
    }

    [Theory]
    [InlineData("SUBSCRIPTION_STATE_EXPIRED")]
    [InlineData("SUBSCRIPTION_STATE_ON_HOLD")]
    [InlineData("SUBSCRIPTION_STATE_PAUSED")]
    public async Task Forced_reconciliation_closes_still_active_access_when_google_revokes(string state)
    {
        var (db, record) = await SeedLapsedSubscriberAsync(entitlementUntil: Now.AddDays(20), lastVerified: Now.AddMinutes(-1));
        var google = new FakeGooglePlay(Snapshot(state, Now.AddDays(20)));

        var result = await CreateReconciler(db, google).ReconcilePurchaseAsync(record.Id, CancellationToken.None);

        Assert.False(result.HasActiveCoreEntitlement);
        Assert.Equal(EntitlementDecisionReasons.PurchaseNotActive, result.Reason);
        Assert.Equal(1, google.Calls);
        Assert.All(await db.FamilyEntitlements.ToListAsync(), x =>
        {
            Assert.Equal("Inactive", x.Status);
            Assert.Equal(Now.UtcDateTime, x.ValidUntilUtc);
        });
        Assert.Equal(state, (await db.GooglePlayPurchaseRecords.SingleAsync()).PurchaseState);
    }

    [Fact]
    public async Task Forced_reconciliation_extends_access_on_renewal_and_is_idempotent()
    {
        var (db, record) = await SeedLapsedSubscriberAsync(entitlementUntil: Now.AddDays(2));
        var google = new FakeGooglePlay(Snapshot("SUBSCRIPTION_STATE_ACTIVE", Now.AddDays(32)));
        var reconciler = CreateReconciler(db, google);

        var first = await reconciler.ReconcilePurchaseAsync(record.Id, CancellationToken.None);
        var second = await reconciler.ReconcilePurchaseAsync(record.Id, CancellationToken.None);

        Assert.True(first.HasActiveCoreEntitlement);
        Assert.True(second.HasActiveCoreEntitlement);
        Assert.Equal(2, google.Calls);
        Assert.All(await db.FamilyEntitlements.ToListAsync(), x => Assert.Equal(Now.AddDays(32).UtcDateTime, x.ValidUntilUtc));
    }

    [Fact]
    public async Task Forced_reconciliation_of_an_older_purchase_never_shortens_newer_access()
    {
        var (db, oldRecord) = await SeedLapsedSubscriberAsync();
        var newerPurchaseId = Guid.NewGuid();
        foreach (var entitlement in await db.FamilyEntitlements.ToListAsync())
        {
            entitlement.SourcePurchaseId = newerPurchaseId;
            entitlement.ValidUntilUtc = Now.AddDays(300).UtcDateTime;
        }
        await db.SaveChangesAsync();
        var google = new FakeGooglePlay(Snapshot("SUBSCRIPTION_STATE_ACTIVE", Now.AddDays(5)));

        await CreateReconciler(db, google).ReconcilePurchaseAsync(oldRecord.Id, CancellationToken.None);

        Assert.All(await db.FamilyEntitlements.ToListAsync(), x =>
        {
            Assert.Equal("Active", x.Status);
            Assert.Equal(newerPurchaseId, x.SourcePurchaseId);
            Assert.Equal(Now.AddDays(300).UtcDateTime, x.ValidUntilUtc);
        });
    }

    [Fact]
    public async Task Forced_reconciliation_of_older_revoked_purchase_leaves_newer_access()
    {
        var (db, oldRecord) = await SeedLapsedSubscriberAsync(entitlementUntil: Now.AddDays(300));
        var newerPurchaseId = Guid.NewGuid();
        foreach (var entitlement in await db.FamilyEntitlements.ToListAsync())
            entitlement.SourcePurchaseId = newerPurchaseId;
        await db.SaveChangesAsync();
        var google = new FakeGooglePlay(Snapshot("SUBSCRIPTION_STATE_EXPIRED", Now.AddDays(-1)));

        await CreateReconciler(db, google).ReconcilePurchaseAsync(oldRecord.Id, CancellationToken.None);

        Assert.All(await db.FamilyEntitlements.ToListAsync(), x => Assert.Equal("Active", x.Status));
    }

    [Fact]
    public async Task Forced_reconciliation_of_unknown_purchase_makes_no_google_call()
    {
        var db = CreateDb();
        var google = new FakeGooglePlay(Snapshot("SUBSCRIPTION_STATE_ACTIVE", Now.AddDays(30)));

        var result = await CreateReconciler(db, google).ReconcilePurchaseAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(EntitlementDecisionReasons.PurchaseNotFound, result.Reason);
        Assert.Equal(0, google.Calls);
    }

    [Fact]
    public async Task Forced_reconciliation_reports_google_outage_for_retry()
    {
        var (db, record) = await SeedLapsedSubscriberAsync(entitlementUntil: Now.AddDays(20));
        var google = new FakeGooglePlay(new HttpRequestException("unavailable", null, HttpStatusCode.ServiceUnavailable));

        var result = await CreateReconciler(db, google).ReconcilePurchaseAsync(record.Id, CancellationToken.None);

        Assert.Equal(EntitlementDecisionReasons.VerificationUnavailable, result.Reason);
        Assert.All(await db.FamilyEntitlements.ToListAsync(), x => Assert.Equal("Active", x.Status));
    }

    private static async Task<(FamilyOsDbContext Db, GooglePlayPurchaseRecord Record)> SeedLapsedSubscriberAsync(
        DateTimeOffset? entitlementUntil = null,
        DateTimeOffset? lastVerified = null)
    {
        var db = CreateDb();
        var record = new GooglePlayPurchaseRecord
        {
            FamilyId = FamilyId,
            UserId = UserId,
            PurchaseTokenHash = "hash",
            EncryptedPurchaseToken = [1, 2, 3],
            ProductId = "test_core_product",
            BasePlanId = "monthly",
            PurchaseState = "SUBSCRIPTION_STATE_ACTIVE",
            PurchasedAtUtc = Now.AddDays(-40).UtcDateTime,
            ExpiresAtUtc = Now.AddDays(-10).UtcDateTime,
            LastVerifiedAtUtc = (lastVerified ?? Now.AddDays(-40)).UtcDateTime
        };
        db.GooglePlayPurchaseRecords.Add(record);
        foreach (var key in new[] { "core", "location", "finance" })
        {
            db.FamilyEntitlements.Add(new FamilyEntitlement
            {
                FamilyId = FamilyId,
                EntitlementKey = key,
                Status = "Active",
                ValidFromUtc = Now.AddDays(-40).UtcDateTime,
                ValidUntilUtc = (entitlementUntil ?? Now.AddDays(-10)).UtcDateTime,
                SourcePurchaseId = record.Id
            });
        }
        await db.SaveChangesAsync();
        return (db, record);
    }

    private static FamilyOsDbContext CreateDb() => new(
        new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static GooglePlayEntitlementReconciler CreateReconciler(
        FamilyOsDbContext db,
        IGooglePlayDeveloperApiClient google,
        Dictionary<string, string?>? settings = null)
        => new(
            db,
            google,
            new ConfigurationBuilder().AddInMemoryCollection(settings ?? Settings()).Build(),
            NullLogger<GooglePlayEntitlementReconciler>.Instance,
            new FakeProtector(),
            new FixedTimeProvider(Now));

    private static Dictionary<string, string?> Settings() => new()
    {
        ["Billing:DataProtection:Enabled"] = "true",
        ["Billing:GooglePlay:Products:test_core_product:Entitlements"] = "core,location,finance",
        ["Billing:GooglePlay:Products:test_core_product:MonthlyBasePlanId"] = "monthly",
        ["Billing:GooglePlay:Products:test_core_product:AnnualBasePlanId"] = "annual"
    };

    private static GooglePlaySubscriptionSnapshot Snapshot(
        string state,
        DateTimeOffset expiry,
        string basePlanId = "monthly",
        string? accountId = null)
        => new(
            state,
            "ACKNOWLEDGEMENT_STATE_ACKNOWLEDGED",
            "GPA.0000-0000-0000-00001..0",
            Now.AddDays(-40),
            accountId ?? GooglePlayAccountBinding.ComputeObfuscatedAccountId(UserId),
            [new GooglePlaySubscriptionLineItem("test_core_product", basePlanId, null, expiry)]);

    private sealed class FakeGooglePlay : IGooglePlayDeveloperApiClient
    {
        private readonly GooglePlaySubscriptionSnapshot? _snapshot;
        private readonly Exception? _failure;

        public FakeGooglePlay(GooglePlaySubscriptionSnapshot snapshot) => _snapshot = snapshot;
        public FakeGooglePlay(Exception failure) => _failure = failure;

        public int Calls { get; private set; }
        public string? LastToken { get; private set; }
        public bool IsConfigured => true;

        public Task<GooglePlaySubscriptionSnapshot> GetSubscriptionAsync(string purchaseToken, CancellationToken ct)
        {
            Calls++;
            LastToken = purchaseToken;
            return _failure is null ? Task.FromResult(_snapshot!) : Task.FromException<GooglePlaySubscriptionSnapshot>(_failure);
        }

        public Task AcknowledgeSubscriptionAsync(string productId, string purchaseToken, CancellationToken ct)
            => throw new NotSupportedException();
    }

    private sealed class FakeProtector : IGooglePlayPurchaseTokenProtector
    {
        public byte[] Protect(string purchaseToken) => throw new NotSupportedException();
        public string Unprotect(byte[] protectedPurchaseToken) => "stored-token";
        public string ComputeTokenHash(string purchaseToken) => throw new NotSupportedException();
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
