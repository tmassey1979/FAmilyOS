using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Calendar;
using FamilyOS.Domain.Family;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Application.Calendar;

/// <summary>
/// Maintains one idempotent, all-day FamilyOS birthday event per active member.
/// The event represents the next upcoming birthday and is rolled forward daily by
/// the calendar worker. Full birth dates are never copied into event text.
/// </summary>
public static class BirthdayCalendarEventSynchronizer
{
    private sealed record BirthdayMember(
        Guid FamilyId,
        Guid MemberId,
        string DisplayName,
        DateOnly DateOfBirth,
        FamilyRole Role,
        bool ShareBirthday,
        string? TimeZone);

    public static async Task SyncAsync(
        IFamilyOsDbContext db,
        CancellationToken cancellationToken = default,
        DateTimeOffset? utcNow = null)
    {
        var now = utcNow ?? DateTimeOffset.UtcNow;
        var members = await (
            from member in db.FamilyMembers.AsNoTracking()
            join family in db.Families.AsNoTracking() on member.FamilyId equals family.Id
            where member.IsActive && member.DateOfBirth.HasValue
            select new BirthdayMember(
                member.FamilyId,
                member.Id,
                member.DisplayName,
                member.DateOfBirth!.Value,
                member.Role,
                member.ShareBirthday,
                family.TimeZone))
            .ToListAsync(cancellationToken);

        var existingEvents = await db.CalendarEvents
            .IgnoreQueryFilters()
            .Where(item => item.GeneratedEventKey != null && item.GeneratedEventKey.StartsWith("birthday:"))
            .ToListAsync(cancellationToken);
        var byKey = existingEvents.ToDictionary(item => item.GeneratedEventKey!, StringComparer.Ordinal);
        var desiredKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var member in members)
        {
            var timeZone = ResolveTimeZone(member.TimeZone);
            var localNow = TimeZoneInfo.ConvertTime(now, timeZone);
            var localDate = DateOnly.FromDateTime(localNow.DateTime);
            if (member.DateOfBirth > localDate)
                continue;
            if ((member.Role is FamilyRole.Owner or FamilyRole.Adult) && !member.ShareBirthday)
                continue;

            var eventDate = BirthdayDatePolicy.GetObservedBirthday(member.DateOfBirth, localDate.Year);
            if (eventDate < localDate)
                eventDate = BirthdayDatePolicy.GetObservedBirthday(member.DateOfBirth, localDate.Year + 1);

            var startUtc = ConvertLocalMidnightToUtc(eventDate, timeZone);
            var endUtc = ConvertLocalMidnightToUtc(eventDate.AddDays(1), timeZone);
            var key = $"birthday:{member.MemberId:N}";
            desiredKeys.Add(key);
            var title = $"{member.DisplayName}'s birthday";

            if (byKey.TryGetValue(key, out var existing))
            {
                existing.Restore();
                existing.ApplyGeneratedBirthdayUpdate(title, startUtc, endUtc);
                continue;
            }

            var generated = CalendarEvent.CreateGeneratedBirthday(
                member.FamilyId,
                member.MemberId,
                key,
                title,
                startUtc,
                endUtc);
            db.CalendarEvents.Add(generated);
        }

        foreach (var existing in existingEvents)
        {
            if (!desiredKeys.Contains(existing.GeneratedEventKey!))
                existing.Cancel();
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static TimeZoneInfo ResolveTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
            return TimeZoneInfo.Utc;

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    private static DateTime ConvertLocalMidnightToUtc(DateOnly date, TimeZoneInfo timeZone)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        var guard = 0;
        while (timeZone.IsInvalidTime(local) && guard++ < 6)
            local = local.AddMinutes(30);
        return TimeZoneInfo.ConvertTimeToUtc(local, timeZone);
    }
}
