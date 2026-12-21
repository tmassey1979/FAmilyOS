using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Procurement;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Application.Pulse;

public record OutcomesDto(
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

public record GetOutcomesQuery() : IRequest<OutcomesDto>;

public class OutcomesQueryHandler : IRequestHandler<GetOutcomesQuery, OutcomesDto>
{
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserService _current;

    public OutcomesQueryHandler(IFamilyOsDbContext db, ICurrentUserService current)
    {
        _db = db;
        _current = current;
    }

    /// <summary>
    /// Metrics are household-wide and computed from event timestamps, not from the row's last edit:
    /// task completion uses <c>CompletedAtUtc</c>, request decisions use the request history
    /// (a request counts as approved once it reaches Approved, even if it later moved on to
    /// execution), and purchases use <c>PurchasedAtUtc</c>. Windows are rolling and end now;
    /// the eight weekly buckets are consecutive 7-day windows, the last one equal to "last 7 days".
    /// See docs/OUTCOMES.md.
    /// </summary>
    public async Task<OutcomesDto> Handle(GetOutcomesQuery query, CancellationToken ct)
    {
        var (familyId, _, _) = await _current.RequireFamilyAsync(ct);
        return await OutcomesCalculator.ComputeAsync(_db, familyId, DateTime.UtcNow, ct);
    }
}

public static class OutcomesCalculator
{
    public const int Weeks = 8;

    public static async Task<OutcomesDto> ComputeAsync(IFamilyOsDbContext db, Guid familyId, DateTime nowUtc, CancellationToken ct)
    {
        var d7 = nowUtc.AddDays(-7);
        var d30 = nowUtc.AddDays(-30);

        var tasks = await db.Tasks.AsNoTracking()
            .Where(t => t.FamilyId == familyId)
            .ToListAsync(ct);

        var completedAt = tasks
            .Where(t => t.Status == FamilyTaskStatus.Completed)
            .Select(t => t.CompletedAtUtc ?? t.UpdatedAtUtc ?? t.CreatedAtUtc)
            .ToList();
        var open = tasks.Count(t =>
            t.Status is FamilyTaskStatus.Assigned or FamilyTaskStatus.Accepted
                or FamilyTaskStatus.InProgress or FamilyTaskStatus.Paused
                or FamilyTaskStatus.Created or FamilyTaskStatus.Reassigned);

        var durations = tasks
            .Where(t => t.Status == FamilyTaskStatus.Completed)
            .Select(t =>
            {
                var fromSegments = t.TimeSegments?.Where(s => s.EndedAtUtc.HasValue).Sum(s => s.DurationMinutes) ?? 0;
                if (fromSegments > 0) return (double?)fromSegments;
                return t.EstimatedMinutes is int e && e > 0 ? (double?)e : null;
            })
            .Where(d => d is > 0)
            .Select(d => d!.Value)
            .ToList();
        double? avg = durations.Count > 0 ? durations.Average() : null;

        var pending = await db.Requests.AsNoTracking()
            .CountAsync(r => r.FamilyId == familyId &&
                (r.Status == RequestStatus.Submitted || r.Status == RequestStatus.UnderReview
                    || r.Status == RequestStatus.WaitingForInformation || r.Status == RequestStatus.ConditionallyApproved), ct);

        var decisionStatuses = new List<RequestStatus> { RequestStatus.Approved, RequestStatus.Denied };
        var decisions = await (
                from h in db.RequestHistory.AsNoTracking()
                join r in db.Requests.AsNoTracking() on h.RequestId equals r.Id
                where r.FamilyId == familyId && decisionStatuses.Contains(h.Status)
                select new { h.RequestId, h.Status, h.TimestampUtc })
            .ToListAsync(ct);
        // One decision per request: the first time it was fully approved, or when it was denied.
        var approvedAt = decisions
            .Where(d => d.Status == RequestStatus.Approved)
            .GroupBy(d => d.RequestId)
            .Select(g => g.Min(d => d.TimestampUtc))
            .ToList();
        var deniedAt = decisions
            .Where(d => d.Status == RequestStatus.Denied)
            .GroupBy(d => d.RequestId)
            .Select(g => g.Max(d => d.TimestampUtc))
            .ToList();

        var shop = await db.ProcurementItems.AsNoTracking()
            .Where(i => i.FamilyId == familyId)
            .Select(i => new { i.Status, i.PurchasedAtUtc, i.UpdatedAtUtc })
            .ToListAsync(ct);
        var purchasedAt = shop
            .Where(i => i.Status == ProcurementItemStatus.Purchased)
            .Select(i => i.PurchasedAtUtc ?? i.UpdatedAtUtc)
            .Where(t => t.HasValue)
            .Select(t => t!.Value)
            .ToList();
        var queued = shop.Count(i =>
            i.Status is ProcurementItemStatus.Queued or ProcurementItemStatus.InCart
                or ProcurementItemStatus.Approved);

        var approved7 = CountSince(approvedAt, d7, Open);
        var denied7 = CountSince(deniedAt, d7, Open);
        double? approvalRate7 = null;
        if (approved7 + denied7 > 0)
            approvalRate7 = Math.Round(100.0 * approved7 / (approved7 + denied7), 1);

        var weekStarts = new DateTime[Weeks];
        var weeklyTasks = new int[Weeks];
        var weeklyApproved = new int[Weeks];
        var weeklyShop = new int[Weeks];
        for (var w = 0; w < Weeks; w++)
        {
            var weekStart = nowUtc.AddDays(-7 * (Weeks - w));
            var weekEnd = w == Weeks - 1 ? Open : weekStart.AddDays(7);
            weekStarts[w] = weekStart;
            weeklyTasks[w] = CountSince(completedAt, weekStart, weekEnd);
            weeklyApproved[w] = CountSince(approvedAt, weekStart, weekEnd);
            weeklyShop[w] = CountSince(purchasedAt, weekStart, weekEnd);
        }

        return new OutcomesDto(
            CountSince(completedAt, d7, Open), CountSince(completedAt, d30, Open),
            approved7, denied7, CountSince(approvedAt, d30, Open), CountSince(deniedAt, d30, Open),
            CountSince(purchasedAt, d7, Open), avg, approvalRate7, open, pending, queued,
            weeklyTasks, weeklyApproved, weeklyShop, weekStarts);
    }

    // Windows ending "now" stay open-ended so nothing recorded during this request is lost.
    private static readonly DateTime Open = DateTime.MaxValue;

    // Half-open [from, to) so adjacent weekly buckets never count the same event twice.
    private static int CountSince(IEnumerable<DateTime> timestamps, DateTime fromInclusive, DateTime toExclusive) =>
        timestamps.Count(t => t >= fromInclusive && t < toExclusive);
}
