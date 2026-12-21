namespace FamilyOS.Domain.Family;

/// <summary>
/// The UTC instants that bound a household's local calendar day. "Due today" on the
/// dashboard means due during the household's day, not the server's UTC day (#33).
/// </summary>
public static class HouseholdDayWindow
{
    /// <summary>Household-local date for <paramref name="utcNow"/>; falls back to UTC for unknown zones.</summary>
    public static DateOnly LocalDate(string? timeZoneId, DateTimeOffset utcNow) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, Resolve(timeZoneId)).DateTime);

    /// <summary>[startUtc, endUtc) for the household's local day containing <paramref name="utcNow"/>.</summary>
    public static (DateTime StartUtc, DateTime EndUtc) Today(string? timeZoneId, DateTimeOffset utcNow)
    {
        var zone = Resolve(timeZoneId);
        var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, zone).DateTime);
        return (ToUtc(localDate, zone), ToUtc(localDate.AddDays(1), zone));
    }

    private static DateTime ToUtc(DateOnly date, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        // Midnight can fall in a DST gap (e.g. some zones spring forward at 00:00):
        // move to the first valid local instant of that day.
        while (zone.IsInvalidTime(local))
            local = local.AddMinutes(30);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    private static TimeZoneInfo Resolve(string? timeZoneId)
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
}
