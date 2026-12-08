#if ANDROID
using Plugin.InAppBilling;

namespace FamilyOS.Maui.Services;

/// <summary>
/// Small adapter around the MAUI billing plugin. Purchase tokens are deliberately
/// returned only to the subscription service and must never be logged.
/// </summary>
public interface IGooglePlayBillingClient
{
    Task<bool> ConnectAsync(CancellationToken ct = default);
    Task<IReadOnlyList<GooglePlayStoreProduct>> GetProductInfoAsync(
        IReadOnlyCollection<string> productIds,
        CancellationToken ct = default);
    Task<GooglePlayStorePurchase?> PurchaseAsync(
        string productId,
        string obfuscatedAccountId,
        string offerToken,
        CancellationToken ct = default);
    Task<IReadOnlyList<GooglePlayStorePurchase>> GetPurchasesAsync(CancellationToken ct = default);
    Task DisconnectAsync(CancellationToken ct = default);
}

public sealed record GooglePlayStoreProduct(
    string ProductId,
    string? LocalizedPrice,
    string? CurrencyCode,
    IReadOnlyList<GooglePlayStoreOffer> Offers);

public sealed record GooglePlayStoreOffer(
    string BasePlanId,
    string? OfferId,
    string OfferToken,
    string? LocalizedPrice,
    string? CurrencyCode,
    decimal? RecurringPriceAmount);

public enum GooglePlayStorePurchaseState
{
    Purchased,
    Restored,
    Pending,
    Unknown
}

public sealed record GooglePlayStorePurchase(
    string ProductId,
    string PurchaseToken,
    GooglePlayStorePurchaseState State);

public sealed class PluginGooglePlayBillingClient : IGooglePlayBillingClient
{
    private readonly IInAppBilling _billing;

    public PluginGooglePlayBillingClient()
        : this(CrossInAppBilling.Current)
    {
    }

    public PluginGooglePlayBillingClient(IInAppBilling billing)
    {
        _billing = billing ?? throw new ArgumentNullException(nameof(billing));
    }

    public Task<bool> ConnectAsync(CancellationToken ct = default)
        => _billing.ConnectAsync(enablePendingPurchases: true, cancellationToken: ct);

    public async Task<IReadOnlyList<GooglePlayStoreProduct>> GetProductInfoAsync(
        IReadOnlyCollection<string> productIds,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productIds);
        if (productIds.Count == 0)
            return [];

        var products = await _billing.GetProductInfoAsync(
            ItemType.Subscription, productIds.Distinct(StringComparer.Ordinal).ToArray(), ct);

        return products.Select(product => new GooglePlayStoreProduct(
            product.ProductId,
            product.LocalizedPrice,
            product.CurrencyCode,
            product.AndroidExtras?.SubscriptionOfferDetails?
                .Select(offer =>
                {
                    var recurringPrice = offer.PricingPhases?
                        .LastOrDefault(phase => phase.PriceAmountMicros > 0);
                    return new GooglePlayStoreOffer(
                        offer.BasePlanId,
                        offer.OfferId,
                        offer.OfferToken,
                        recurringPrice?.FormattedPrice,
                        recurringPrice?.PriceCurrencyCode,
                        recurringPrice is null ? null : recurringPrice.PriceAmountMicros / 1_000_000m);
                })
                .Where(offer => !string.IsNullOrWhiteSpace(offer.BasePlanId)
                    && !string.IsNullOrWhiteSpace(offer.OfferToken))
                .ToArray() ?? [])
        ).ToArray();
    }

    public async Task<GooglePlayStorePurchase?> PurchaseAsync(
        string productId,
        string obfuscatedAccountId,
        string offerToken,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productId);
        ArgumentException.ThrowIfNullOrWhiteSpace(obfuscatedAccountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(offerToken);

        var purchase = await _billing.PurchaseAsync(
            productId,
            ItemType.Subscription,
            obfuscatedAccountId,
            subOfferToken: offerToken,
            cancellationToken: ct);

        if (purchase is null)
            return null;

        var purchaseToken = purchase.PurchaseToken ?? purchase.TransactionIdentifier;
        if (string.IsNullOrWhiteSpace(purchaseToken))
            return null;

        return new GooglePlayStorePurchase(
            purchase.ProductId ?? productId,
            purchaseToken,
            purchase.State switch
            {
                PurchaseState.Purchased => GooglePlayStorePurchaseState.Purchased,
                PurchaseState.Restored => GooglePlayStorePurchaseState.Restored,
                PurchaseState.PaymentPending => GooglePlayStorePurchaseState.Pending,
                _ => GooglePlayStorePurchaseState.Unknown
            });
    }

    public async Task<IReadOnlyList<GooglePlayStorePurchase>> GetPurchasesAsync(
        CancellationToken ct = default)
    {
        var purchases = await _billing.GetPurchasesAsync(ItemType.Subscription, ct);
        return purchases
            .Where(purchase => !string.IsNullOrWhiteSpace(purchase.PurchaseToken ?? purchase.TransactionIdentifier))
            .Select(purchase => new GooglePlayStorePurchase(
                purchase.ProductId ?? purchase.ProductIds?.FirstOrDefault() ?? string.Empty,
                purchase.PurchaseToken ?? purchase.TransactionIdentifier,
                purchase.State switch
                {
                    PurchaseState.Purchased => GooglePlayStorePurchaseState.Purchased,
                    PurchaseState.Restored => GooglePlayStorePurchaseState.Restored,
                    PurchaseState.PaymentPending => GooglePlayStorePurchaseState.Pending,
                    _ => GooglePlayStorePurchaseState.Unknown
                }))
            .Where(purchase => !string.IsNullOrWhiteSpace(purchase.ProductId))
            .ToArray();
    }

    public Task DisconnectAsync(CancellationToken ct = default)
        => _billing.DisconnectAsync(ct);
}

#endif
