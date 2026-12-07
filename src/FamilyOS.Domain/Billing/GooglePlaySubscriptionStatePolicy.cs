namespace FamilyOS.Domain.Billing;

/// <summary>
/// Defines when a verified Google Play subscription grants paid access.
/// Canceled subscriptions remain entitled through their paid-through expiry;
/// grace-period subscriptions remain entitled while Google reports grace.
/// </summary>
public static class GooglePlaySubscriptionStatePolicy
{
    public static bool GrantsAccess(
        string? subscriptionState,
        DateTimeOffset? expiresAtUtc,
        DateTimeOffset now)
        => expiresAtUtc.HasValue
            && expiresAtUtc.Value > now
            && (subscriptionState is "SUBSCRIPTION_STATE_ACTIVE"
                or "SUBSCRIPTION_STATE_IN_GRACE_PERIOD"
                or "SUBSCRIPTION_STATE_CANCELED");
}
