#if ANDROID
using FamilyOS.Domain.Billing;
using Microsoft.Maui.ApplicationModel;
using FamilyOS.Maui.Services.Api;
using Plugin.InAppBilling;

namespace FamilyOS.Maui.Services;

/// <summary>
/// Production Android subscription flow. Play owns checkout; the FamilyOS API
/// verifies every purchase token and is the only component that grants entitlements.
/// </summary>
public sealed class GooglePlaySubscriptionPurchaseService : ISubscriptionPurchaseService
{
    private readonly IGooglePlayBillingClient _billing;
    private readonly OnboardingApiClient _onboarding;
    private readonly MeApiClient _me;

    public GooglePlaySubscriptionPurchaseService(
        IGooglePlayBillingClient billing,
        OnboardingApiClient onboarding,
        MeApiClient me)
    {
        _billing = billing;
        _onboarding = onboarding;
        _me = me;
    }

    public async Task<SubscriptionPlan?> GetCurrentPlanAsync(CancellationToken ct = default)
    {
        var account = await _me.GetAsync(ct);
        if (!account.HasCoreEntitlement)
            return null;

        var isAnnual = false;
        if (!string.IsNullOrWhiteSpace(account.CoreBasePlanId))
        {
            try
            {
                var catalog = await _onboarding.GetGooglePlayBillingCatalogAsync(ct);
                var coreProduct = FindCoreProduct(catalog);
                isAnnual = coreProduct is not null
                    && string.Equals(coreProduct.AnnualBasePlanId, account.CoreBasePlanId, StringComparison.Ordinal);
            }
            catch (FamilyApiException)
            {
                // A verified membership entitlement still permits onboarding to continue
                // if the non-secret display catalogue is temporarily unavailable.
            }
        }

        return new SubscriptionPlan(isAnnual, account.HasLocationEntitlement, account.HasFinanceEntitlement);
    }

    public async Task<SubscriptionPricingOptions?> GetPricingOptionsAsync(CancellationToken ct = default)
    {
        GooglePlayBillingCatalogDto catalog;
        try
        {
            catalog = await _onboarding.GetGooglePlayBillingCatalogAsync(ct);
        }
        catch (FamilyApiException)
        {
            return null;
        }

        var product = FindCoreProduct(catalog);
        if (product is null || string.IsNullOrWhiteSpace(product.MonthlyBasePlanId) || string.IsNullOrWhiteSpace(product.AnnualBasePlanId))
            return null;

        try
        {
            if (!await _billing.ConnectAsync(ct)) return null;
            var products = await _billing.GetProductInfoAsync([product.ProductId], ct);
            var storeProduct = products.FirstOrDefault(x => string.Equals(x.ProductId, product.ProductId, StringComparison.Ordinal));
            if (storeProduct is null) return null;
            var monthly = FindDisplayOffer(storeProduct, product.MonthlyBasePlanId, product.PublicOfferIds);
            var annual = FindDisplayOffer(storeProduct, product.AnnualBasePlanId, product.PublicOfferIds);
            if (monthly?.LocalizedPrice is null || annual?.LocalizedPrice is null || monthly.RecurringPriceAmount is null || annual.RecurringPriceAmount is null || !string.Equals(monthly.CurrencyCode, annual.CurrencyCode, StringComparison.Ordinal)) return null;
            var savings = monthly.RecurringPriceAmount.Value * 12m - annual.RecurringPriceAmount.Value;
            if (savings <= 0m) return null;
            if (string.Equals(monthly.CurrencyCode, "USD", StringComparison.OrdinalIgnoreCase)
                && (Math.Abs(monthly.RecurringPriceAmount.Value - 9.99m) > 0.01m
                    || Math.Abs(annual.RecurringPriceAmount.Value - 109.89m) > 0.01m
                    || Math.Abs(savings - 9.99m) > 0.01m)) return null;
            var savingsText = string.Equals(monthly.CurrencyCode, "USD", StringComparison.OrdinalIgnoreCase) ? savings.ToString("C2", System.Globalization.CultureInfo.GetCultureInfo("en-US")) : savings.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " " + monthly.CurrencyCode;
            return new SubscriptionPricingOptions(monthly.LocalizedPrice, annual.LocalizedPrice, savingsText, monthly.CurrencyCode ?? string.Empty);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception) { return null; }
        finally { await _billing.DisconnectAsync(CancellationToken.None); }
    }

    private static GooglePlayCatalogProductDto? FindCoreProduct(GooglePlayBillingCatalogDto catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        // The API exposes exactly one full-membership product. Keep the client
        // defensive: never guess which product grants the household's core access.
        if (catalog.Products.Count != 1)
            return null;

        var product = catalog.Products[0];
        var entitlements = product.Entitlements.ToHashSet(StringComparer.Ordinal);
        return entitlements.SetEquals(["core", "location", "finance"])
            ? product
            : null;
    }

    private static GooglePlayStoreOffer? FindDisplayOffer(GooglePlayStoreProduct product, string basePlanId, IReadOnlyCollection<string> publicOfferIds)
        => product.Offers.Where(offer => string.Equals(offer.BasePlanId, basePlanId, StringComparison.Ordinal) && (string.IsNullOrWhiteSpace(offer.OfferId) || publicOfferIds.Contains(offer.OfferId, StringComparer.Ordinal)))
            .OrderBy(offer => string.IsNullOrWhiteSpace(offer.OfferId) ? 0 : 1)
            .FirstOrDefault(offer => !string.IsNullOrWhiteSpace(offer.LocalizedPrice));
    public Task<SubscriptionPlan> ActivateTestPlanAsync(
        SubscriptionPlan plan,
        CancellationToken ct = default)
        => throw new InvalidOperationException("Test plans are available only in Debug builds.");

    public async Task<SubscriptionPurchaseResult> PurchaseAsync(SubscriptionPlan plan, CancellationToken ct = default)
    {
        var account = await _me.GetAsync(ct);
        if (!account.HasHousehold || !account.UserId.HasValue)
            return Failed("Create or join a household before purchasing a subscription.");

        if (account.HasCoreEntitlement)
        {
            var current = await GetCurrentPlanAsync(ct);
            return current is { LocationEnabled: true, FinanceEnabled: true }
                ? new SubscriptionPurchaseResult(SubscriptionPurchaseOutcome.Completed, current)
                : Failed("The existing membership does not include all current FamilyOS features. Contact support before changing subscriptions.");
        }

        GooglePlayBillingCatalogDto catalog;
        try { catalog = await _onboarding.GetGooglePlayBillingCatalogAsync(ct); }
        catch (FamilyApiException) { return Failed("Google Play billing is not configured on the FamilyOS server yet."); }

        if (!string.Equals(catalog.PackageName, AppInfo.PackageName, StringComparison.Ordinal))
            return Failed("The Google Play package configuration does not match this FamilyOS app.");

        try
        {
            if (!await _billing.ConnectAsync(ct))
                return Failed("Google Play Billing is unavailable on this device.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception) { return Failed("Google Play Billing is unavailable on this device."); }

        try
        {
            var membership = FindCoreProduct(catalog);
            if (membership is null)
                return Failed("The full-access FamilyOS membership is not configured in Google Play.");

            var purchase = await PurchaseAndVerifyAsync(membership, plan.IsAnnual, account.UserId.Value, ct);
            if (purchase.Outcome != SubscriptionPurchaseOutcome.Completed)
                return purchase;

            var activePlan = await GetCurrentPlanAsync(ct);
            if (activePlan is not { LocationEnabled: true, FinanceEnabled: true })
                return Failed("Google Play completed checkout, but FamilyOS has not confirmed the full membership entitlement yet. Restore purchases or retry.");

            return new SubscriptionPurchaseResult(SubscriptionPurchaseOutcome.Completed, activePlan);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (InAppBillingPurchaseException exception)
        {
            return exception.PurchaseError == PurchaseError.UserCancelled
                ? new SubscriptionPurchaseResult(SubscriptionPurchaseOutcome.Cancelled, await GetCurrentPlanAsync(ct), "Purchase cancelled. No new entitlement was granted.")
                : Failed("Google Play could not complete the purchase. Please try again.");
        }
        catch (FamilyApiException)
        {
            return Failed("FamilyOS could not verify the Google Play purchase. You can retry or restore purchases.");
        }
        catch (Exception)
        {
            return Failed("Google Play is temporarily unavailable. Please try again.");
        }
        finally
        {
            await _billing.DisconnectAsync(CancellationToken.None);
        }
    }
    public async Task<SubscriptionPurchaseResult> RestoreAsync(CancellationToken ct = default)
    {
        var account = await _me.GetAsync(ct);
        if (!account.HasHousehold || !account.UserId.HasValue)
            return Failed("Create or join a household before restoring a subscription.");

        GooglePlayBillingCatalogDto catalog;
        try
        {
            catalog = await _onboarding.GetGooglePlayBillingCatalogAsync(ct);
        }
        catch (FamilyApiException)
        {
            return Failed("Google Play billing is not configured on the FamilyOS server yet.");
        }

        if (!string.Equals(catalog.PackageName, AppInfo.PackageName, StringComparison.Ordinal))
            return Failed("The Google Play package configuration does not match this FamilyOS app.");

        try
        {
            if (!await _billing.ConnectAsync(ct))
                return Failed("Google Play Billing is unavailable on this device.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return Failed("Google Play Billing is unavailable on this device.");
        }

        try
        {
            var configuredProductIds = catalog.Products
                .Select(product => product.ProductId)
                .ToHashSet(StringComparer.Ordinal);
            var purchases = await _billing.GetPurchasesAsync(ct);

            foreach (var purchase in purchases)
            {
                if (purchase.State is not (GooglePlayStorePurchaseState.Purchased or GooglePlayStorePurchaseState.Restored)
                    || !configuredProductIds.Contains(purchase.ProductId)
                    || string.IsNullOrWhiteSpace(purchase.PurchaseToken))
                    continue;

                try
                {
                    var result = await _onboarding.VerifyGooglePlayPurchaseAsync(purchase.PurchaseToken, ct);
                    if (!result.Verified)
                        continue;
                }
                catch (FamilyApiException)
                {
                    // A token belonging to another FamilyOS account/household must
                    // not be transferred by Restore. Continue checking this account's
                    // remaining purchases without exposing token or account details.
                }
            }

            var activePlan = await GetCurrentPlanAsync(ct);
            return activePlan is null
                ? Failed("No active FamilyOS subscription could be restored for this account.")
                : new SubscriptionPurchaseResult(SubscriptionPurchaseOutcome.Completed, activePlan);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return Failed("Google Play purchases could not be restored. Please try again.");
        }
        finally
        {
            await _billing.DisconnectAsync(CancellationToken.None);
        }
    }

    public Task ClearTestPlanAsync(CancellationToken ct = default)
        => Task.CompletedTask;

    private async Task<SubscriptionPurchaseResult> PurchaseAndVerifyAsync(
        GooglePlayCatalogProductDto product,
        bool isAnnual,
        Guid userId,
        CancellationToken ct)
    {
        var basePlanId = isAnnual ? product.AnnualBasePlanId : product.MonthlyBasePlanId;
        if (string.IsNullOrWhiteSpace(basePlanId))
            return Failed($"The selected billing period is not configured for {product.ProductId}.");

        var storeProducts = await _billing.GetProductInfoAsync([product.ProductId], ct);
        var storeProduct = storeProducts.FirstOrDefault(x =>
            string.Equals(x.ProductId, product.ProductId, StringComparison.Ordinal));
        if (storeProduct is null)
            return Failed("The selected subscription is not available in Google Play.");

        var matchingOffers = storeProduct.Offers
            .Where(offer => string.Equals(offer.BasePlanId, basePlanId, StringComparison.Ordinal))
            .ToArray();

        var selectedOffer = !string.IsNullOrWhiteSpace(product.TrialOfferId)
            && product.Entitlements.Contains("core", StringComparer.Ordinal)
                ? matchingOffers.FirstOrDefault(offer =>
                    string.Equals(offer.OfferId, product.TrialOfferId, StringComparison.Ordinal))
                : null;

        selectedOffer ??= matchingOffers.FirstOrDefault(offer => string.IsNullOrWhiteSpace(offer.OfferId));
        selectedOffer ??= matchingOffers.FirstOrDefault(offer =>
            offer.OfferId is not null && product.PublicOfferIds.Contains(offer.OfferId, StringComparer.Ordinal));

        if (selectedOffer is null)
            return Failed("Google Play did not return an eligible offer for the selected billing period.");

        GooglePlayStorePurchase? purchase;
        try
        {
            purchase = await _billing.PurchaseAsync(
                product.ProductId,
                GooglePlayAccountBinding.ComputeObfuscatedAccountId(userId),
                selectedOffer.OfferToken,
                ct);
        }
        catch (InAppBillingPurchaseException exception) when (exception.PurchaseError == PurchaseError.AlreadyOwned)
        {
            purchase = (await _billing.GetPurchasesAsync(ct)).FirstOrDefault(existing =>
                string.Equals(existing.ProductId, product.ProductId, StringComparison.Ordinal)
                && (existing.State is GooglePlayStorePurchaseState.Purchased or GooglePlayStorePurchaseState.Restored));
            if (purchase is null)
                return Failed("Google Play reports this subscription is already owned. Use Restore purchases to reconcile it with FamilyOS.");
        }

        if (purchase is null)
            return new SubscriptionPurchaseResult(
                SubscriptionPurchaseOutcome.Pending,
                await GetCurrentPlanAsync(ct),
                "A Google Play purchase is already in progress. Complete it before starting another.");

        if (purchase.State == GooglePlayStorePurchaseState.Pending)
            return new SubscriptionPurchaseResult(
                SubscriptionPurchaseOutcome.Pending,
                await GetCurrentPlanAsync(ct),
                "Google Play is processing the payment. FamilyOS will unlock the subscription after payment is confirmed.");

        if (purchase.State is not (GooglePlayStorePurchaseState.Purchased or GooglePlayStorePurchaseState.Restored)
            || !string.Equals(purchase.ProductId, product.ProductId, StringComparison.Ordinal))
            return Failed("Google Play did not return a completed purchase for the selected product.");

        // The API verifies and acknowledges the purchase. Never acknowledge it locally
        // before the server has persisted the verified entitlement.
        var verification = await _onboarding.VerifyGooglePlayPurchaseAsync(purchase.PurchaseToken, ct);
        if (!verification.Verified
            || !string.Equals(verification.ProductId, product.ProductId, StringComparison.Ordinal)
            || product.Entitlements.Any(key => !verification.Entitlements.Contains(key, StringComparer.Ordinal)))
            return Failed("Google Play returned a purchase that FamilyOS could not verify.");

        return new SubscriptionPurchaseResult(
            SubscriptionPurchaseOutcome.Completed,
            await GetCurrentPlanAsync(ct));
    }

    private static SubscriptionPurchaseResult Failed(string message)
        => new(SubscriptionPurchaseOutcome.Failed, null, message);
}

#endif
