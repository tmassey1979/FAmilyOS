namespace FamilyOS.Maui.Services;

/// <summary>
/// Purchase-provider boundary for onboarding. Replace the demo implementation with
/// Google Play Billing when store products and server verification are configured.
/// </summary>
public interface ISubscriptionPurchaseService
{
    Task<SubscriptionPlan?> GetCurrentPlanAsync(CancellationToken ct = default);
    Task<SubscriptionPricingOptions?> GetPricingOptionsAsync(CancellationToken ct = default);
    Task<SubscriptionPlan> ActivateTestPlanAsync(SubscriptionPlan plan, CancellationToken ct = default);
    Task<SubscriptionPurchaseResult> PurchaseAsync(SubscriptionPlan plan, CancellationToken ct = default);
    Task<SubscriptionPurchaseResult> RestoreAsync(CancellationToken ct = default);
    Task ClearTestPlanAsync(CancellationToken ct = default);
}

public enum SubscriptionPurchaseOutcome
{
    Completed,
    Pending,
    Cancelled,
    PartiallyCompleted,
    Failed
}

public sealed record SubscriptionPricingOptions(string MonthlyPrice, string AnnualPrice, string AnnualSavings, string CurrencyCode);

public sealed record SubscriptionPurchaseResult(
    SubscriptionPurchaseOutcome Outcome,
    SubscriptionPlan? ActivePlan,
    string? Message = null);

public sealed record SubscriptionPlan(bool IsAnnual, bool LocationEnabled, bool FinanceEnabled)
{
    public string BillingLabel => IsAnnual ? "year" : "month";
}

/// <summary>
/// Local-only simulator. It never contacts a payment provider or grants server entitlements.
/// The explicit test-mode boundary makes it safe to replace with a real Play implementation.
/// </summary>
public sealed class DemoSubscriptionPurchaseService : ISubscriptionPurchaseService
{
    private SubscriptionPlan? _activePlan;

    public Task<SubscriptionPlan?> GetCurrentPlanAsync(CancellationToken ct = default)
    {
        return Task.FromResult(_activePlan);
    }

    public Task<SubscriptionPricingOptions?> GetPricingOptionsAsync(CancellationToken ct = default)
        => Task.FromResult<SubscriptionPricingOptions?>(null);

    public Task<SubscriptionPlan> ActivateTestPlanAsync(SubscriptionPlan plan, CancellationToken ct = default)
    {
        _activePlan = plan;
        return Task.FromResult(plan);
    }

    public async Task<SubscriptionPurchaseResult> PurchaseAsync(
        SubscriptionPlan plan,
        CancellationToken ct = default)
    {
        var active = await ActivateTestPlanAsync(plan, ct);
        return new SubscriptionPurchaseResult(SubscriptionPurchaseOutcome.Completed, active);
    }

    public Task<SubscriptionPurchaseResult> RestoreAsync(CancellationToken ct = default)
        => Task.FromResult(_activePlan is null
            ? new SubscriptionPurchaseResult(SubscriptionPurchaseOutcome.Failed, null, "No test subscription is active.")
            : new SubscriptionPurchaseResult(SubscriptionPurchaseOutcome.Completed, _activePlan));

    public Task ClearTestPlanAsync(CancellationToken ct = default)
    {
        _activePlan = null;
        return Task.CompletedTask;
    }
}


/// <summary>
/// Fail-closed production placeholder. Until Play Console products and server-side
/// purchase verification are configured, release builds must never simulate a paid plan.
/// </summary>
public sealed class BillingNotConfiguredSubscriptionPurchaseService : ISubscriptionPurchaseService
{
    public Task<SubscriptionPlan?> GetCurrentPlanAsync(CancellationToken ct = default)
        => Task.FromResult<SubscriptionPlan?>(null);

    public Task<SubscriptionPricingOptions?> GetPricingOptionsAsync(CancellationToken ct = default)
        => Task.FromResult<SubscriptionPricingOptions?>(null);

    public Task<SubscriptionPlan> ActivateTestPlanAsync(SubscriptionPlan plan, CancellationToken ct = default)
        => throw new InvalidOperationException(
            "Google Play Billing is not configured. A verified store purchase is required.");

    public Task<SubscriptionPurchaseResult> PurchaseAsync(
        SubscriptionPlan plan,
        CancellationToken ct = default)
        => Task.FromResult(new SubscriptionPurchaseResult(
            SubscriptionPurchaseOutcome.Failed,
            null,
            "Google Play Billing is not configured. A verified store purchase is required."));

    public Task<SubscriptionPurchaseResult> RestoreAsync(CancellationToken ct = default)
        => Task.FromResult(new SubscriptionPurchaseResult(
            SubscriptionPurchaseOutcome.Failed,
            null,
            "Google Play Billing is not configured. A verified store purchase is required."));

    public Task ClearTestPlanAsync(CancellationToken ct = default)
        => Task.CompletedTask;
}
