using System.Security.Cryptography;
using System.Text;
using FamilyOS.Api.Controllers;
using FamilyOS.Api.Billing;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Billing;
using FamilyOS.Domain.Family;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FamilyOS.Api.Tests.Billing;

public sealed class GooglePlayBillingControllerTests
{
    [Fact]
    public void Obfuscated_account_id_is_stable_lowercase_sha256_of_guid_n_format()
    {
        var userId = Guid.Parse("01234567-89ab-cdef-0123-456789abcdef");
        var expected = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes("0123456789abcdef0123456789abcdef")))
            .ToLowerInvariant();

        var actual = GooglePlayBillingController.ComputeObfuscatedAccountId(userId);

        Assert.Equal(expected, actual);
        Assert.Equal(64, actual.Length);
        Assert.Equal(actual, actual.ToLowerInvariant());
    }

    [Fact]
    public void Obfuscated_account_id_rejects_empty_user_id()
    {
        Assert.Throws<ArgumentException>(
            () => GooglePlayBillingController.ComputeObfuscatedAccountId(Guid.Empty));
    }
    [Fact]
    public async Task Owner_can_read_non_secret_catalog_before_first_purchase()
    {
        var controller = CreateController(FamilyRole.Owner, CreateBillingConfiguration());

        var result = await controller.GetGooglePlayCatalog(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        var catalog = Assert.IsType<GooglePlayBillingCatalog>(ok.Value);
        Assert.Equal("com.familyos.app", catalog.PackageName);
        var product = Assert.Single(catalog.Products);
        Assert.Equal("test_core_product", product.ProductId);
        Assert.Equal(["core", "location", "finance"], product.Entitlements);
        Assert.Equal("monthly", product.MonthlyBasePlanId);
        Assert.Equal("annual", product.AnnualBasePlanId);
        Assert.Contains("monthly", product.BasePlanIds);
        Assert.Contains("annual", product.BasePlanIds);
        Assert.Contains("intro", product.PublicOfferIds);
        Assert.Contains("core-trial", product.PublicOfferIds);
        Assert.DoesNotContain("referral-vip", product.PublicOfferIds);
        Assert.Equal("core-trial", product.TrialOfferId);
    }

    [Fact]
    public async Task Catalog_hides_core_trial_after_user_has_used_it()
    {
        var db = new FamilyOsDbContext(
            new DbContextOptionsBuilder<FamilyOsDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);
        var user = User.Create("trial-user", "trial-user@example.com", "Trial", "User");
        var family = Family.Create("Trial Household");
        db.Users.Add(user);
        db.Families.Add(family);
        db.GooglePlayPurchaseRecords.Add(new GooglePlayPurchaseRecord
        {
            UserId = user.Id,
            FamilyId = family.Id,
            PurchaseTokenHash = "existing-trial-token-hash",
            EncryptedPurchaseToken = [1, 2, 3],
            ProductId = "test_core_product",
            BasePlanId = "monthly",
            OfferId = "core-trial",
            PurchaseState = "SUBSCRIPTION_STATE_EXPIRED"
        });
        await db.SaveChangesAsync();
        var controller = CreateController(
            FamilyRole.Owner, CreateBillingConfiguration(), db, user.Id, family.Id);

        var result = await controller.GetGooglePlayCatalog(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        var catalog = Assert.IsType<GooglePlayBillingCatalog>(ok.Value);
        var product = Assert.Single(catalog.Products);
        Assert.Null(product.TrialOfferId);
        Assert.DoesNotContain("core-trial", product.PublicOfferIds);
    }

    [Fact]
    public async Task Non_owner_cannot_read_play_catalog()
    {
        var controller = CreateController(FamilyRole.Adult, CreateBillingConfiguration());

        var result = await controller.GetGooglePlayCatalog(CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Catalog_fails_closed_when_data_protection_is_not_enabled()
    {
        var settings = CreateBillingConfiguration();
        settings["Billing:DataProtection:Enabled"] = "false";
        var controller = CreateController(FamilyRole.Owner, settings);

        var result = await controller.GetGooglePlayCatalog(CancellationToken.None);

        var response = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Catalog_fails_closed_when_no_product_mappings_are_configured()
    {
        var settings = CreateBillingConfiguration();
        settings.Remove("Billing:GooglePlay:Products:test_core_product:Entitlements");
        settings.Remove("Billing:GooglePlay:Products:test_core_product:BasePlans");
        settings.Remove("Billing:GooglePlay:Products:test_core_product:MonthlyBasePlanId");
        settings.Remove("Billing:GooglePlay:Products:test_core_product:AnnualBasePlanId");
        var controller = CreateController(FamilyRole.Owner, settings);

        var result = await controller.GetGooglePlayCatalog(CancellationToken.None);

        var response = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, response.StatusCode);
    }

    private static GooglePlayBillingController CreateController(
        FamilyRole role,
        Dictionary<string, string?> settings,
        FamilyOsDbContext? db = null,
        Guid? userId = null,
        Guid? familyId = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        db ??= new FamilyOsDbContext(
            new DbContextOptionsBuilder<FamilyOsDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);
        return new GooglePlayBillingController(
            db,
            new TestCurrentUserService(role, userId, familyId),
            new TestGooglePlayDeveloperApiClient(),
            configuration,
            NullLogger<GooglePlayBillingController>.Instance,
            new TestPurchaseTokenProtector());
    }

    private static Dictionary<string, string?> CreateBillingConfiguration() => new()
    {
        ["Billing:GooglePlay:PackageName"] = "com.familyos.app",
        ["Billing:GooglePlay:ServiceAccountJson"] = "{\"client_email\":\"test@example.invalid\"}",
        ["Billing:DataProtection:Enabled"] = "true",
        ["Billing:GooglePlay:Products:test_core_product:Entitlements"] = "core,location,finance",
        ["Billing:GooglePlay:Products:test_core_product:BasePlans"] = "monthly,annual",
        ["Billing:GooglePlay:Products:test_core_product:MonthlyBasePlanId"] = "monthly",
        ["Billing:GooglePlay:Products:test_core_product:AnnualBasePlanId"] = "annual",
        ["Billing:GooglePlay:Products:test_core_product:Offers"] = "intro,referral-vip",
        ["Billing:GooglePlay:Products:test_core_product:PublicOffers"] = "intro",
        ["Billing:GooglePlay:Products:test_core_product:TrialOfferId"] = "core-trial"
    };

    private sealed class TestCurrentUserService : ICurrentUserService
    {
        private readonly Guid _userId;
        private readonly Guid _familyId;
        private readonly FamilyRole _role;

        public TestCurrentUserService(FamilyRole role, Guid? userId = null, Guid? familyId = null)
        {
            _role = role;
            _userId = userId ?? Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
            _familyId = familyId ?? Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        }

        public string? ExternalIdentityId => "test-user";
        public Guid? UserId => _userId;
        public Guid? FamilyId => _familyId;
        public Guid? MemberId => Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        public FamilyRole? Role => _role;
        public bool IsAuthenticated => true;
        public Task EnsureLoadedAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<(Guid FamilyId, Guid MemberId, FamilyRole Role)> RequireFamilyAsync(CancellationToken ct = default)
            => throw new NotImplementedException();
    }

    private sealed class TestGooglePlayDeveloperApiClient : IGooglePlayDeveloperApiClient
    {
        public bool IsConfigured => true;
        public Task<GooglePlaySubscriptionSnapshot> GetSubscriptionAsync(string purchaseToken, CancellationToken ct)
            => throw new NotImplementedException();
        public Task AcknowledgeSubscriptionAsync(string productId, string purchaseToken, CancellationToken ct)
            => throw new NotImplementedException();
    }

    private sealed class TestPurchaseTokenProtector : IGooglePlayPurchaseTokenProtector
    {
        public byte[] Protect(string purchaseToken) => throw new NotImplementedException();
        public string Unprotect(byte[] protectedPurchaseToken) => throw new NotImplementedException();
        public string ComputeTokenHash(string purchaseToken) => throw new NotImplementedException();
    }

}
