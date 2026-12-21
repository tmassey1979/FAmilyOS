using System.Runtime.CompilerServices;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FamilyOS.Infrastructure.Notifications;

/// <summary>
/// After SaveChanges, best-effort push for every newly inserted Notification.
/// Covers Request/Task handlers that Add(Notification) directly without CreateNotificationCommand.
/// </summary>
public static class NotificationRecipientPolicy
{
    public static bool CanDeliver(Guid notificationFamilyId, Guid recipientFamilyId, bool recipientIsActive)
        => notificationFamilyId != Guid.Empty
            && notificationFamilyId == recipientFamilyId
            && recipientIsActive;
}

public sealed class NotificationPushInterceptor : SaveChangesInterceptor
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<NotificationPushInterceptor> _logger;
    private readonly ConditionalWeakTable<DbContext, PendingNotificationBatch> _pendingByContext = new();

    public NotificationPushInterceptor(
        IServiceScopeFactory scopeFactory,
        ILogger<NotificationPushInterceptor> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        Capture(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Capture(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Capture(DbContext? ctx)
    {
        if (ctx is null) return;
        var pending = ctx.ChangeTracker.Entries<Notification>()
            .Where(e => e.State == EntityState.Added)
            .Select(e => e.Entity)
            .ToList();

        _pendingByContext.Remove(ctx);
        if (pending.Count > 0)
            _pendingByContext.Add(ctx, new PendingNotificationBatch(pending));
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        // Sync path rarely used; still attempt push without blocking forever
        try
        {
            PushPendingAsync(eventData.Context, CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Notification push interceptor (sync) failed");
        }
        return base.SavedChanges(eventData, result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        await PushPendingAsync(eventData.Context, cancellationToken);
        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    private async Task PushPendingAsync(DbContext? context, CancellationToken ct)
    {
        if (context is null || !_pendingByContext.TryGetValue(context, out var batch))
            return;

        _pendingByContext.Remove(context);
        var list = batch.Notifications;
        if (list.Count == 0) return;

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var push = scope.ServiceProvider.GetRequiredService<IPushNotificationSender>();
            var db = scope.ServiceProvider.GetRequiredService<IFamilyOsDbContext>();
            // Lists, not arrays: newer C# binds array.Contains to a span overload EF cannot translate.
            var memberIds = list.Select(n => n.RecipientMemberId).Distinct().ToList();
            var settings = await db.FamilyMembers.AsNoTracking()
                .Where(m => memberIds.Contains(m.Id) && m.IsActive)
                .Select(m => new
                {
                    m.Id,
                    m.FamilyId,
                    m.QuietHoursEnabled,
                    m.QuietHoursStartMinutes,
                    m.QuietHoursEndMinutes
                })
                .ToListAsync(ct);
            var familyIds = settings.Select(s => s.FamilyId).Distinct().ToList();
            var timeZones = await db.Families.AsNoTracking()
                .Where(f => familyIds.Contains(f.Id))
                .Select(f => new { f.Id, f.TimeZone })
                .ToDictionaryAsync(f => f.Id, f => f.TimeZone, ct);
            var settingsByMember = settings.ToDictionary(s => s.Id);
            var now = DateTimeOffset.UtcNow;

            foreach (var n in list)
            {
                if (!settingsByMember.TryGetValue(n.RecipientMemberId, out var recipient)
                    || !NotificationRecipientPolicy.CanDeliver(n.FamilyId, recipient.FamilyId, recipientIsActive: true))
                {
                    _logger.LogWarning(
                        "Push skipped because notification recipient is not an active member of its household. NotificationId={NotificationId}",
                        n.Id);
                    continue;
                }

                timeZones.TryGetValue(recipient.FamilyId, out var timeZone);
                if (QuietHoursNotificationPolicy.ShouldSuppress(
                    n.Type,
                    recipient.QuietHoursEnabled,
                    recipient.QuietHoursStartMinutes,
                    recipient.QuietHoursEndMinutes,
                    timeZone,
                    now))
                {
                    _logger.LogDebug(
                        "Push suppressed by quiet hours for notification {NotificationId} member {MemberId}",
                        n.Id, n.RecipientMemberId);
                    continue;
                }

                var data = new Dictionary<string, string>
                {
                    ["notificationId"] = n.Id.ToString(),
                    // Lets the client pick a destination; it never receives a route to follow.
                    ["notificationType"] = n.Type.ToString()
                };
                if (n.RelatedEntityId.HasValue)
                    data["relatedEntityId"] = n.RelatedEntityId.Value.ToString();
                if (!string.IsNullOrWhiteSpace(n.RelatedEntityType))
                    data["relatedEntityType"] = n.RelatedEntityType!;

                try
                {
                    await push.SendToMemberAsync(n.RecipientMemberId, n.Title, n.Body, data, ct);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Push failed for notification {NotificationId} member {MemberId}",
                        n.Id, n.RecipientMemberId);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Notification push interceptor failed");
        }
    }

    private sealed record PendingNotificationBatch(List<Notification> Notifications);
}
