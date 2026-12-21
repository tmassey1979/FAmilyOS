using System.Globalization;

namespace FamilyOS.Maui.Services;

/// <summary>Plain-language description of a recurring routine's schedule and next run.</summary>
public static class RecurrenceSummaryPolicy
{
    /// <summary>Schedule choices offered when creating or editing a routine.</summary>
    public static readonly IReadOnlyList<(string Label, string Frequency, int Interval)> ScheduleChoices =
    [
        ("Every day", "Daily", 1),
        ("Every week", "Weekly", 1),
        ("Every 2 weeks", "BiWeekly", 1),
        ("Every month", "Monthly", 1),
    ];

    public static string DescribeSchedule(
        string? frequency,
        int interval,
        string? dayOfWeek,
        int? dayOfMonth,
        string? preferredTime,
        CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        interval = Math.Max(1, interval);
        var day = TryDayName(dayOfWeek, culture);
        var schedule = frequency switch
        {
            "Daily" => interval == 1 ? "Every day" : $"Every {interval} days",
            "Weekly" when interval == 1 => day is null ? "Every week" : $"Every {day}",
            "Weekly" => day is null ? $"Every {interval} weeks" : $"Every {interval} weeks on {day}",
            "BiWeekly" => day is null ? "Every 2 weeks" : $"Every other {day}",
            "Monthly" => DescribeMonthly(interval, dayOfMonth),
            "Yearly" => interval == 1 ? "Every year" : $"Every {interval} years",
            _ => "Recurring"
        };

        var time = FormatTime(preferredTime, culture);
        return time is null ? schedule : $"{schedule} · {time}";
    }

    public static string DescribeStatus(bool isActive, DateTime? nextOccurrenceUtc, CultureInfo? culture = null)
    {
        if (!isActive)
            return "Paused · no new tasks until resumed";
        if (nextOccurrenceUtc is not { } next)
            return "Active";
        culture ??= CultureInfo.CurrentCulture;
        // Occurrence dates are calendar days stored at UTC midnight; show the date as-is.
        return $"Next: {next.Date.ToString("ddd, MMM d", culture)}";
    }

    public static string? FormatTime(string? preferredTime, CultureInfo? culture = null)
    {
        if (string.IsNullOrWhiteSpace(preferredTime)
            || !TimeOnly.TryParse(preferredTime, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            return null;
        return time.ToString("h:mm tt", culture ?? CultureInfo.CurrentCulture);
    }

    public static string Ordinal(int day) => day switch
    {
        11 or 12 or 13 => $"{day}th",
        _ when day % 10 == 1 => $"{day}st",
        _ when day % 10 == 2 => $"{day}nd",
        _ when day % 10 == 3 => $"{day}rd",
        _ => $"{day}th"
    };

    private static string DescribeMonthly(int interval, int? dayOfMonth)
    {
        var every = interval == 1 ? "Every month" : $"Every {interval} months";
        if (dayOfMonth is not int day)
            return every;
        var suffix = day > 28 ? " (or the last day of shorter months)" : string.Empty;
        return $"{every} on the {Ordinal(day)}{suffix}";
    }

    private static string? TryDayName(string? dayOfWeek, CultureInfo culture)
        => Enum.TryParse<DayOfWeek>(dayOfWeek, ignoreCase: true, out var day)
            ? culture.DateTimeFormat.GetDayName(day)
            : null;
}
