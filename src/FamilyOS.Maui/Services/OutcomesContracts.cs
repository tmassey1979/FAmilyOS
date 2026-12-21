namespace FamilyOS.Maui.Services;

/// <summary>Household outcome metrics; see docs/OUTCOMES.md for definitions.</summary>
public sealed record OutcomesDto(
    int TasksCompletedLast7Days,
    int TasksCompletedLast30Days,
    int RequestsApprovedLast7Days,
    int RequestsDeniedLast7Days,
    int RequestsApprovedLast30Days,
    int RequestsDeniedLast30Days,
    int ShoppingItemsPurchasedLast7Days,
    double? AvgTaskCompletionMinutes,
    double? ApprovalRateLast7Days,
    int OpenTasks,
    int PendingRequests,
    int QueuedShoppingItems,
    IReadOnlyList<int> WeeklyTasksCompleted,
    IReadOnlyList<int> WeeklyRequestsApproved,
    IReadOnlyList<int> WeeklyShoppingPurchased,
    IReadOnlyList<DateTime>? WeekStartsUtc = null);
