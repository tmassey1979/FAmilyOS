namespace FamilyOS.Maui.Services;

/// <summary>One bar of a weekly series with the text a screen reader announces for it.</summary>
public sealed record WeeklyBar(string Label, int Value, double Progress, string Description);

/// <summary>Pure formatting for the Outcomes page so labels and spoken text are testable.</summary>
public static class OutcomesPresenter
{
    /// <summary>True when the household has no recorded activity or workload at all.</summary>
    public static bool IsEmpty(OutcomesDto data) =>
        data.OpenTasks == 0 && data.PendingRequests == 0 && data.QueuedShoppingItems == 0
        && data.TasksCompletedLast30Days == 0 && data.RequestsApprovedLast30Days == 0
        && data.RequestsDeniedLast30Days == 0 && data.ShoppingItemsPurchasedLast7Days == 0
        && data.WeeklyTasksCompleted.All(v => v == 0)
        && data.WeeklyRequestsApproved.All(v => v == 0)
        && data.WeeklyShoppingPurchased.All(v => v == 0);

    public static string Percent(double? value) => value is null ? "—" : $"{value:0.#}%";

    public static string Minutes(double? value) => value is null ? "—" : $"{value:0} min";

    /// <summary>Spoken text for a metric card; a dash is read as "no data yet".</summary>
    public static string MetricDescription(string label, string value) =>
        value == "—" ? $"{label}: no data yet" : $"{label}: {value}";

    /// <summary>
    /// Builds the bars for a weekly series. Week labels come from the server's week starts,
    /// converted to local time; older servers without them get labels counted back from today.
    /// </summary>
    public static IReadOnlyList<WeeklyBar> WeeklyBars(
        string series,
        IReadOnlyList<int> values,
        IReadOnlyList<DateTime>? weekStartsUtc,
        DateTime today,
        TimeZoneInfo? timeZone = null)
    {
        var maximum = Math.Max(1, values.DefaultIfEmpty(0).Max());
        var bars = new List<WeeklyBar>(values.Count);
        for (var i = 0; i < values.Count; i++)
        {
            var start = weekStartsUtc is { } starts && i < starts.Count
                ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(starts[i], DateTimeKind.Utc), timeZone ?? TimeZoneInfo.Local).Date
                : today.Date.AddDays(-7 * (values.Count - i));
            var label = start.ToString("MMM d", System.Globalization.CultureInfo.InvariantCulture);
            var value = values[i];
            var when = i == values.Count - 1 ? "the last 7 days" : $"the week starting {label}";
            bars.Add(new WeeklyBar(
                label,
                value,
                Math.Clamp(value / (double)maximum, 0, 1),
                $"{series}, {when}: {value}"));
        }
        return bars;
    }

    /// <summary>Plain-text summary of a whole series for assistive technology.</summary>
    public static string SeriesSummary(string series, IReadOnlyList<int> values) =>
        values.Count == 0
            ? $"{series}: no weekly data"
            : $"{series} over {values.Count} weeks: total {values.Sum()}, busiest week {values.Max()}, last 7 days {values[^1]}";
}
