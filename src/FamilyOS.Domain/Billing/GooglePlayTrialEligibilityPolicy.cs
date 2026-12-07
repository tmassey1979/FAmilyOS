namespace FamilyOS.Domain.Billing;

/// <summary>
/// Prevents a FamilyOS user from receiving the Core introductory offer more than
/// once, even if they switch households or Play accounts. Google Play independently
/// enforces eligibility for the signed-in Play account.
/// </summary>
public static class GooglePlayTrialEligibilityPolicy
{
    public static bool HasAlreadyUsedCoreTrial(
        string? requestedOfferId,
        IEnumerable<string> configuredCoreTrialOfferIds,
        IEnumerable<string?> previouslyUsedOfferIds)
    {
        ArgumentNullException.ThrowIfNull(configuredCoreTrialOfferIds);
        ArgumentNullException.ThrowIfNull(previouslyUsedOfferIds);

        if (string.IsNullOrWhiteSpace(requestedOfferId))
            return false;

        var coreTrialOfferIds = configuredCoreTrialOfferIds
            .Where(offerId => !string.IsNullOrWhiteSpace(offerId))
            .ToHashSet(StringComparer.Ordinal);

        if (!coreTrialOfferIds.Contains(requestedOfferId))
            return false;

        return previouslyUsedOfferIds.Any(previousOfferId =>
            !string.IsNullOrWhiteSpace(previousOfferId)
            && coreTrialOfferIds.Contains(previousOfferId));
    }
}
