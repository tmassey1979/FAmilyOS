using FamilyOS.Domain.Billing;
using FamilyOS.Domain.Family;
using FamilyOS.Domain.Legal;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FamilyOS.Infrastructure.Tests.Persistence;

public sealed class BillingModelConfigurationTests
{
    private static FamilyOsDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseNpgsql("Host=localhost;Database=familyos_tests;Username=familyos;Password=not-used")
            .Options;

        return new FamilyOsDbContext(options);
    }

    [Fact]
    public void Billing_persistence_migration_is_discoverable_by_the_context()
    {
        using var context = CreateContext();

        Assert.Contains(
            "20261207180000_AddGooglePlayBillingPersistence",
            context.Database.GetMigrations());
        Assert.Contains(
            "20261208010000_AddLegalAgreementAcceptance",
            context.Database.GetMigrations());
        Assert.Contains(
            "20261208020000_AddFamilyReferralRedemptions",
            context.Database.GetMigrations());
    }

    [Fact]
    public void Billing_entities_are_included_in_the_model_snapshot()
    {
        using var context = CreateContext();
        var snapshot = context.GetService<IMigrationsAssembly>().ModelSnapshot;

        Assert.NotNull(snapshot);
        var snapshotModel = context.GetService<IModelRuntimeInitializer>()
            .Initialize(snapshot!.Model, designTime: true);
        var purchase = snapshotModel.FindEntityType("FamilyOS.Domain.Billing.GooglePlayPurchaseRecord");

        Assert.NotNull(purchase);
        Assert.Equal("GooglePlayPurchaseRecords", purchase!.GetTableName());
        Assert.Equal("familyos", purchase.GetSchema());
        Assert.NotNull(purchase.FindProperty(nameof(GooglePlayPurchaseRecord.PurchaseTokenHash)));
        Assert.Contains(purchase.GetIndexes(), index =>
            index.IsUnique
            && index.Properties.Select(property => property.Name)
                .SequenceEqual([nameof(GooglePlayPurchaseRecord.PurchaseTokenHash)]));

        var entitlement = snapshotModel.FindEntityType("FamilyOS.Domain.Billing.FamilyEntitlement");
        Assert.NotNull(entitlement);
        Assert.Equal("FamilyEntitlements", entitlement!.GetTableName());
        Assert.Equal("familyos", entitlement.GetSchema());
        Assert.Contains(entitlement.GetIndexes(), index =>
            index.IsUnique
            && index.Properties.Select(property => property.Name)
                .SequenceEqual([
                    nameof(FamilyEntitlement.FamilyId),
                    nameof(FamilyEntitlement.EntitlementKey)
                ]));
    }

    [Fact]
    public void Purchase_record_maps_to_familyos_table_with_unique_token_hash()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(GooglePlayPurchaseRecord));

        Assert.NotNull(entity);
        Assert.Equal("GooglePlayPurchaseRecords", entity!.GetTableName());
        Assert.Equal("familyos", entity.GetSchema());

        var tokenHash = entity.FindProperty(nameof(GooglePlayPurchaseRecord.PurchaseTokenHash));
        Assert.NotNull(tokenHash);
        Assert.Equal(64, tokenHash!.GetMaxLength());
        Assert.Contains(entity.GetIndexes(), index =>
            index.IsUnique
            && index.Properties.Select(property => property.Name)
                .SequenceEqual([nameof(GooglePlayPurchaseRecord.PurchaseTokenHash)]));
    }

    [Fact]
    public void Purchase_record_is_bound_to_existing_family_and_user_with_restrict_delete()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(GooglePlayPurchaseRecord));

        Assert.NotNull(entity);
        AssertForeignKey(entity!, typeof(Family), nameof(GooglePlayPurchaseRecord.FamilyId));
        AssertForeignKey(entity!, typeof(User), nameof(GooglePlayPurchaseRecord.UserId));
    }

    [Fact]
    public void Entitlement_is_unique_per_family_and_key_and_references_source_purchase()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(FamilyEntitlement));

        Assert.NotNull(entity);
        Assert.Equal("FamilyEntitlements", entity!.GetTableName());
        Assert.Equal("familyos", entity.GetSchema());
        Assert.Contains(entity.GetIndexes(), index =>
            index.IsUnique
            && index.Properties.Select(property => property.Name)
                .SequenceEqual([
                    nameof(FamilyEntitlement.FamilyId),
                    nameof(FamilyEntitlement.EntitlementKey)
                ]));

        var purchaseForeignKey = Assert.Single(entity.GetForeignKeys(), foreignKey =>
            foreignKey.Properties.Any(property => property.Name == nameof(FamilyEntitlement.SourcePurchaseId)));
        Assert.Equal(DeleteBehavior.Restrict, purchaseForeignKey.DeleteBehavior);
        Assert.Equal(typeof(GooglePlayPurchaseRecord), purchaseForeignKey.PrincipalEntityType.ClrType);
    }

    [Fact]
    public void Legal_acceptance_is_append_only_per_user_and_document_version_set()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(LegalAgreementAcceptance));

        Assert.NotNull(entity);
        Assert.Equal("LegalAgreementAcceptances", entity!.GetTableName());
        Assert.Equal("familyos", entity.GetSchema());
        Assert.Contains(entity.GetIndexes(), index =>
            index.IsUnique
            && index.Properties.Select(property => property.Name).SequenceEqual([
                nameof(LegalAgreementAcceptance.UserId),
                nameof(LegalAgreementAcceptance.TermsVersion),
                nameof(LegalAgreementAcceptance.PrivacyPolicyVersion),
                nameof(LegalAgreementAcceptance.EndUserLicenseAgreementVersion),
                nameof(LegalAgreementAcceptance.SubscriptionBillingTermsVersion),
                nameof(LegalAgreementAcceptance.AcceptableUsePolicyVersion)]));
        AssertForeignKey(entity, typeof(User), nameof(LegalAgreementAcceptance.UserId));
        AssertForeignKey(entity, typeof(Family), nameof(LegalAgreementAcceptance.FamilyId));
    }

    [Fact]
    public void Legal_acceptance_entity_is_included_in_the_model_snapshot()
    {
        using var context = CreateContext();
        var snapshot = context.GetService<IMigrationsAssembly>().ModelSnapshot;
        Assert.NotNull(snapshot);
        var snapshotModel = context.GetService<IModelRuntimeInitializer>().Initialize(snapshot!.Model, designTime: true);
        var acceptance = snapshotModel.FindEntityType("FamilyOS.Domain.Legal.LegalAgreementAcceptance");
        Assert.NotNull(acceptance);
        Assert.Equal("LegalAgreementAcceptances", acceptance!.GetTableName());
        Assert.Equal("familyos", acceptance.GetSchema());
        Assert.NotNull(acceptance.FindProperty(nameof(LegalAgreementAcceptance.TermsVersion)));
    }
    [Fact]
    public void Referral_redemption_is_unique_per_household_and_code_hash()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(FamilyReferralRedemption));

        Assert.NotNull(entity);
        Assert.Equal("FamilyReferralRedemptions", entity!.GetTableName());
        Assert.Equal("familyos", entity.GetSchema());
        Assert.Contains(entity.GetIndexes(), index =>
            index.IsUnique
            && index.Properties.Select(property => property.Name).SequenceEqual([
                nameof(FamilyReferralRedemption.FamilyId),
                nameof(FamilyReferralRedemption.CodeHash)]));
        AssertForeignKey(entity, typeof(User), nameof(FamilyReferralRedemption.UserId));
        AssertForeignKey(entity, typeof(Family), nameof(FamilyReferralRedemption.FamilyId));
    }

    [Fact]
    public void Referral_redemption_entity_is_included_in_the_model_snapshot()
    {
        using var context = CreateContext();
        var snapshot = context.GetService<IMigrationsAssembly>().ModelSnapshot;
        Assert.NotNull(snapshot);
        var snapshotModel = context.GetService<IModelRuntimeInitializer>().Initialize(snapshot!.Model, designTime: true);
        var redemption = snapshotModel.FindEntityType("FamilyOS.Domain.Billing.FamilyReferralRedemption");
        Assert.NotNull(redemption);
        Assert.Equal("FamilyReferralRedemptions", redemption!.GetTableName());
        Assert.Equal("familyos", redemption.GetSchema());
        Assert.NotNull(redemption.FindProperty(nameof(FamilyReferralRedemption.CodeHash)));
    }
    private static void AssertForeignKey(
        IEntityType entity,
        Type principalType,
        string dependentProperty)
    {
        var foreignKey = Assert.Single(entity.GetForeignKeys(), candidate =>
            candidate.Properties.Any(property => property.Name == dependentProperty));

        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
        Assert.Equal(principalType, foreignKey.PrincipalEntityType.ClrType);
    }
}
