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
                // A verified Core entitlement still permits onboarding to continue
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
            var savingsText = string.Equals(monthly.CurrencyCode, "USD", StringComparison.OrdinalIgnoreCase) ? savings.ToString("C2", System.Globalization.CultureInfo.GetCultureInfo("en-US")) : savings.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " " + monthly.CurrencyCode;
            return new SubscriptionPricingOptions(monthly.LocalizedPrice, annual.LocalizedPrice, savingsText, monthly.CurrencyCode ?? string.Empty);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception) { return null; }
        finally { await _billing.DisconnectAsync(CancellationToken.None); }
    }

    private static GooglePlayStoreOffer? FindDisplayOffer(GooglePlayStoreProduct product, string basePlanId, IReadOnlyCollection<string> publicOfferIds)
        => product.Offers.Where(offer => string.Equals(offer.BasePlanId, basePlanId, StringComparison.Ordinal) && (string.IsNullOrWhiteSpace(offer.OfferId) || publicOfferIds.Contains(offer.OfferId, StringComparer.Ordinal)))
            .OrderBy(offer => string.IsNullOrWhiteSpace(offer.OfferId) ? 0 : 1)
            .FirstOrDefault(offer => !string.IsNullOrWhiteSpace(offer.LocalizedPrice));
    public Task<SubscriptionPlan> ActivateTestPlanAsync(
        SubscriptionPlan plan,
        CancellationToken ct = default)
        => throw new InvalidOperationException("Test plans are available only in Debug builds.");

    public async Task<SubscriptionPurchaseResult> PurchaseAsync(
        SubscriptionPlan plan,
        CancellationToken ct = default)
    {
        var account = await _me.GetAsync(ct);
        if (!account.HasHousehold || !account.UserId.HasValue)
            return Failed("Create or join a household before purchasing a subscription.");
        var userId = account.UserId.Value;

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
            var existingPlan = account.HasCoreEntitlement
                ? await GetCurrentPlanAsync(ct)
                : null;
            var isAnnual = existingPlan?.IsAnnual ?? plan.IsAnnual;
            var needsExistingModulePurchase = (plan.LocationEnabled && !account.HasLocationEntitlement)
                || (plan.FinanceEnabled && !account.HasFinanceEntitlement);
            if (account.HasCoreEntitlement && needsExistingModulePurchase)
            {
                var coreProduct = FindCoreProduct(catalog);
                if (coreProduct is null
                    || string.IsNullOrWhiteSpace(account.CoreBasePlanId)
                    || (!string.Equals(account.CoreBasePlanId, coreProduct.MonthlyBasePlanId, StringComparison.Ordinal)
                        && !string.Equals(account.CoreBasePlanId, coreProduct.AnnualBasePlanId, StringComparison.Ordinal)))
                    return Failed("FamilyOS could not match the current Core billing period to the configured add-on plans.");

                isAnnual = string.Equals(
                    account.CoreBasePlanId, coreProduct.AnnualBasePlanId, StringComparison.Ordinal);
            }

            if (!account.HasCoreEntitlement)
            {
                var coreProduct = FindCoreProduct(catalog);
                if (coreProduct is null)
                    return Failed("The Core subscription is not configured in Google Play.");

                var coreResult = await PurchaseAndVerifyAsync(coreProduct, isAnnual, userId, ct);
                if (coreResult.Outcome != SubscriptionPurchaseOutcome.Completed)
                    return coreResult;

                account = await _me.GetAsync(ct);
            }

            var needsLocation = plan.LocationEnabled && !account.HasLocationEntitlement;
            var needsFinance = plan.FinanceEnabled && !account.HasFinanceEntitlement;

            if (needsLocation && needsFinance)
            {
                var bundle = FindModuleProduct(catalog, "location", "finance");
                if (bundle is not null)
                {
                    var bundleResult = await PurchaseAndVerifyAsync(bundle, isAnnual, userId, ct);
                    if (bundleResult.Outcome != SubscriptionPurchaseOutcome.Completed)
                        return await ReturnPartialIfCoreActiveAsync(bundleResult, ct);
                    account = await _me.GetAsync(ct);
                }
                else
                {
                    var locationResult = await PurchaseSingleModuleAsync(catalog, "location", isAnnual, userId, ct);
                    if (locationResult.Outcome != SubscriptionPurchaseOutcome.Completed)
                        return await ReturnPartialIfCoreActiveAsync(locationResult, ct);
                    account = await _me.GetAsync(ct);

                    var financeResult = await PurchaseSingleModuleAsync(catalog, "finance", isAnnual, userId, ct);
                    if (financeResult.Outcome != SubscriptionPurchaseOutcome.Completed)
                        return await ReturnPartialIfCoreActiveAsync(financeResult, ct);
                    account = await _me.GetAsync(ct);
                }
            }
            else if (needsLocation)
            {
                var locationResult = await PurchaseSingleModuleAsync(catalog, "location", isAnnual, userId, ct);
                if (locationResult.Outcome != SubscriptionPurchaseOutcome.Completed)
                    return await ReturnPartialIfCoreActiveAsync(locationResult, ct);
                account = await _me.GetAsync(ct);
            }
            else if (needsFinance)
            {
                var financeResult = await PurchaseSingleModuleAsync(catalog, "finance", isAnnual, userId, ct);
                if (financeResult.Outcome != SubscriptionPurchaseOutcome.Completed)
                    return await ReturnPartialIfCoreActiveAsync(financeResult, ct);
                account = await _me.GetAsync(ct);
            }

            var activePlan = await GetCurrentPlanAsync(ct);
            if (activePlan is null)
                return Failed("Google Play completed checkout, but FamilyOS has not confirmed the Core entitlement yet.");

            if ((plan.LocationEnabled && !activePlan.LocationEnabled)
                || (plan.FinanceEnabled && !activePlan.FinanceEnabled))
                return new SubscriptionPurchaseResult(
                    SubscriptionPurchaseOutcome.PartiallyCompleted,
                    activePlan,
                    "Your Core subscription is active, but one or more selected modules still need to be purchased.");

            return new SubscriptionPurchaseResult(SubscriptionPurchaseOutcome.Completed, activePlan);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (InAppBillingPurchaseException exception)
        {
            return exception.PurchaseError == PurchaseError.UserCancelled
                ? new SubscriptionPurchaseResult(SubscriptionPurchaseOutcome.Cancelled, await GetCurrentPlanAsync(ct), "Purchase cancelled. No new entitlement was granted.")
                : Failed("Google Play could not complete the purchase. Please try again.");
        }
        catch (FamilyApiException)
        {
            var activePlan = await GetCurrentPlanAsync(ct);
            return activePlan is null
                ? Failed("FamilyOS could not verify the Google Play purchase. You can retry or restore purchases.")
                : new SubscriptionPurchaseResult(
                    SubscriptionPurchaseOutcome.PartiallyCompleted,
                    activePlan,
                    "Core is active, but FamilyOS could not verify one of the selected module purchases. Retry or restore purchases.");
        }
        catch (Exception)
        {
            var activePlan = await GetCurrentPlanAsync(ct);
            return activePlan is null
                ? Failed("Google Play is temporarily unavailable. Please try again.")
                : new SubscriptionPurchaseResult(
                    SubscriptionPurchaseOutcome.PartiallyCompleted,
                    activePlan,
                    "Core is active, but a selected module purchase could not be completed. Retry or restore purchases.");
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

    private async Task<SubscriptionPurchaseResult> PurchaseSingleModuleAsync(
        GooglePlayBillingCatalogDto catalog,
        string entitlementKey,
        bool isAnnual,
        Guid userId,
        CancellationToken ct)
    {
        var product = FindModuleProduct(catalog, entitlementKey);
        return product is null
            ? Failed($"The {entitlementKey} subscription is not configured in Google Play.")
            : await PurchaseAndVerifyAsync(product, isAnnual, userId, ct);
    }

    private static GooglePlayCatalogProductDto? FindCoreProduct(GooglePlayBillingCatalogDto catalog)
        => catalog.Products.SingleOrDefault(product =>
            product.Entitlements.ToHashSet(StringComparer.Ordinal).SetEquals(["core", "location", "finance"]));

    private static GooglePlayCatalogProductDto? FindModuleProduct(
        GooglePlayBillingCatalogDto catalog,
        params string[] entitlementKeys)
    {
        var requested = entitlementKeys.ToHashSet(StringComparer.Ordinal);
        return catalog.Products.FirstOrDefault(product =>
        {
            if (product.Entitlements.Contains("core", StringComparer.Ordinal))
                return false;

            var productEntitlements = product.Entitlements.ToHashSet(StringComparer.Ordinal);
            return productEntitlements.SetEquals(requested);
        });
    }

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

    private async Task<SubscriptionPurchaseResult> ReturnPartialIfCoreActiveAsync(
        SubscriptionPurchaseResult result,
        CancellationToken ct)
    {
        var activePlan = await GetCurrentPlanAsync(ct);
        if (activePlan is null)
            return result;

        return new SubscriptionPurchaseResult(
            SubscriptionPurchaseOutcome.PartiallyCompleted,
            activePlan,
            result.Message ?? "Core is active. The selected optional module purchase was not completed.");
    }

    private static SubscriptionPurchaseResult Failed(string message)
        => new(SubscriptionPurchaseOutcome.Failed, null, message);
}

#endif
