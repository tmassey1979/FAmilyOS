namespace FamilyOS.Maui.Services;

/// <summary>
/// Converts calendar times between UTC and the household's time zone so every member sees
/// the same day boundaries and wall-clock times, whatever time zone their phone is set to.
/// All-day events follow the server convention: household-local midnight to the next
/// household-local midnight, stored in UTC (so DST days span 23 or 25 hours).
/// </summary>
public sealed class HouseholdCalendarClock
{
    private readonly Func<DateTime> _utcNow;

    public HouseholdCalendarClock(string? householdTimeZoneId, TimeZoneInfo? deviceTimeZone = null, Func<DateTime>? utcNow = null)
    {
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        var device = deviceTimeZone ?? TimeZoneInfo.Local;
        TimeZone = Resolve(householdTimeZoneId, out var resolved) ?? device;
        UsesHouseholdTimeZone = resolved;
        DiffersFromDevice = resolved && !SameRules(TimeZone, device, _utcNow());
    }

    public TimeZoneInfo TimeZone { get; }

    /// <summary>True when the household time zone was found; false means the device zone is used.</summary>
    public bool UsesHouseholdTimeZone { get; }

    /// <summary>True when the household zone currently has a different offset from the device.</summary>
    public bool DiffersFromDevice { get; }

    public DateOnly Today => DateOnly.FromDateTime(ToHouseholdLocal(_utcNow()));

    public DateTime ToHouseholdLocal(DateTime utc)
        => DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(AsUtc(utc), TimeZone), DateTimeKind.Unspecified);

    /// <summary>
    /// Converts a household wall-clock time to UTC. A time inside a spring-forward gap
    /// (for example 2:30 AM on the DST start day) moves forward by the gap; an ambiguous
    /// fall-back time uses its first (daylight) occurrence.
    /// </summary>
    public DateTime ToUtc(DateTime householdWallClock)
    {
        var local = DateTime.SpecifyKind(householdWallClock, DateTimeKind.Unspecified);
        if (TimeZone.IsInvalidTime(local))
        {
            var before = TimeZone.GetUtcOffset(local.AddHours(-3));
            var after = TimeZone.GetUtcOffset(local.AddHours(3));
            local = local + (after - before);
            return DateTime.SpecifyKind(local - after, DateTimeKind.Utc);
        }

        if (TimeZone.IsAmbiguousTime(local))
        {
            var offset = TimeZone.GetAmbiguousTimeOffsets(local).Max();
            return DateTime.SpecifyKind(local - offset, DateTimeKind.Utc);
        }

        return TimeZoneInfo.ConvertTimeToUtc(local, TimeZone);
    }

    public DateTime StartOfDayUtc(DateOnly day) => ToUtc(day.ToDateTime(TimeOnly.MinValue));

    /// <summary>UTC bounds for <paramref name="days"/> household days starting at <paramref name="firstDay"/>.</summary>
    public (DateTime FromUtc, DateTime ToUtc) RangeUtc(DateOnly firstDay, int days)
        => (StartOfDayUtc(firstDay), StartOfDayUtc(firstDay.AddDays(days)));

    /// <summary>UTC start/end for an all-day event covering <paramref name="days"/> household days.</summary>
    public (DateTime StartUtc, DateTime EndUtc) AllDayUtc(DateOnly day, int days = 1)
        => RangeUtc(day, Math.Max(1, days));

    public DateOnly DayOf(DateTime utc) => DateOnly.FromDateTime(ToHouseholdLocal(utc));

    /// <summary>
    /// Groups events into household days within the visible range. Multi-day events appear on
    /// every visible day they cover; all-day events sort before timed events.
    /// </summary>
    public IReadOnlyList<(DateOnly Day, IReadOnlyList<CalendarEventDto> Events)> GroupByDay(
        IEnumerable<CalendarEventDto> events, DateOnly firstDay, int days)
    {
        var lastDay = firstDay.AddDays(days - 1);
        var buckets = new SortedDictionary<DateOnly, List<CalendarEventDto>>();
        foreach (var item in events)
        {
            var startDay = DayOf(item.StartUtc);
            var endDay = LastDayOf(item, startDay);
            var from = startDay < firstDay ? firstDay : startDay;
            var to = endDay > lastDay ? lastDay : endDay;
            for (var day = from; day <= to; day = day.AddDays(1))
            {
                if (!buckets.TryGetValue(day, out var list))
                    buckets[day] = list = new List<CalendarEventDto>();
                list.Add(item);
            }
        }

        return buckets
            .Select(pair => (pair.Key, (IReadOnlyList<CalendarEventDto>)pair.Value
                .OrderByDescending(e => e.AllDay)
                .ThenBy(e => e.StartUtc)
                .ThenBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
                .ToList()))
            .ToList();
    }

    /// <summary>Human-readable time span in household time, e.g. "6:00 PM – 7:30 PM".</summary>
    public string FormatWhen(CalendarEventDto item)
    {
        if (item.AllDay)
        {
            var startDay = DayOf(item.StartUtc);
            var lastDay = LastDayOf(item, startDay);
            return lastDay > startDay ? $"All day · through {lastDay:ddd, MMM d}" : "All day";
        }

        var start = ToHouseholdLocal(item.StartUtc);
        if (item.EndUtc is not DateTime endUtc || endUtc <= item.StartUtc)
            return start.ToString("h:mm tt");

        var end = ToHouseholdLocal(endUtc);
        return end.Date == start.Date
            ? $"{start:h:mm tt} – {end:h:mm tt}"
            : $"{start:h:mm tt} – {end:ddd h:mm tt}";
    }

    private DateOnly LastDayOf(CalendarEventDto item, DateOnly startDay)
    {
        if (item.EndUtc is not DateTime endUtc || endUtc <= item.StartUtc)
            return startDay;
        // End is exclusive: an event ending exactly at midnight does not spill into the next day.
        var endDay = DayOf(endUtc.AddTicks(-1));
        return endDay < startDay ? startDay : endDay;
    }

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static TimeZoneInfo? Resolve(string? id, out bool resolved)
    {
        resolved = false;
        if (string.IsNullOrWhiteSpace(id)) return null;
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(id.Trim());
            resolved = true;
            return zone;
        }
        catch (TimeZoneNotFoundException)
        {
            return null;
        }
        catch (InvalidTimeZoneException)
        {
            return null;
        }
    }

    private static bool SameRules(TimeZoneInfo a, TimeZoneInfo b, DateTime utcNow)
        => a.Id == b.Id || a.GetUtcOffset(utcNow) == b.GetUtcOffset(utcNow);
}

/// <summary>How an edited event's new start maps to stored UTC bounds.</summary>
public static class CalendarEventEditPolicy
{
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromHours(1);

    /// <summary>
    /// Timed events keep their elapsed duration from the new household start time.
    /// All-day events keep how many household days they cover, re-anchored to local midnights
    /// (so moving across a DST change does not leave the event an hour off midnight).
    /// </summary>
    public static (DateTime StartUtc, DateTime EndUtc) Reschedule(
        HouseholdCalendarClock clock, CalendarEventDto item, DateTime newHouseholdStart)
    {
        if (item.AllDay)
        {
            var firstDay = clock.DayOf(item.StartUtc);
            var days = 1;
            if (item.EndUtc is DateTime endUtc && endUtc > item.StartUtc)
                days = Math.Max(1, clock.DayOf(endUtc.AddTicks(-1)).DayNumber - firstDay.DayNumber + 1);
            return clock.AllDayUtc(DateOnly.FromDateTime(newHouseholdStart), days);
        }

        var duration = item.EndUtc is DateTime end && end > item.StartUtc ? end - item.StartUtc : DefaultDuration;
        var start = clock.ToUtc(newHouseholdStart);
        return (start, start + duration);
    }
}
