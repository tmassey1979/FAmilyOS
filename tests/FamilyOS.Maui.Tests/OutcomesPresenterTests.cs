using System.Text.Json;
using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class OutcomesPresenterTests
{
    private static OutcomesDto Empty(IReadOnlyList<DateTime>? starts = null) => new(
        0, 0, 0, 0, 0, 0, 0, null, null, 0, 0, 0,
        new int[8], new int[8], new int[8], starts);

    [Fact]
    public void Fixture_from_the_api_deserializes_with_week_starts()
    {
        const string json = """
        {"tasksCompletedLast7Days":1,"tasksCompletedLast30Days":1,"requestsApprovedLast7Days":1,
         "requestsDeniedLast7Days":1,"requestsApprovedLast30Days":1,"requestsDeniedLast30Days":1,
         "shoppingItemsPurchasedLast7Days":0,"avgTaskCompletionMinutes":null,"approvalRateLast7Days":50,
         "openTasks":0,"pendingRequests":1,"queuedShoppingItems":1,
         "weeklyTasksCompleted":[0,0,1,0,0,0,0,1],"weeklyRequestsApproved":[0,0,0,0,0,0,0,1],
         "weeklyShoppingPurchased":[0,0,0,0,0,0,1,0],
         "weekStartsUtc":["2026-10-26T12:00:00Z","2026-11-02T12:00:00Z","2026-11-09T12:00:00Z","2026-11-16T12:00:00Z",
                          "2026-11-23T12:00:00Z","2026-11-30T12:00:00Z","2026-12-07T12:00:00Z","2026-12-14T12:00:00Z"]}
        """;
        var dto = JsonSerializer.Deserialize<OutcomesDto>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        Assert.Equal(8, dto.WeekStartsUtc!.Count);
        Assert.Equal("50%", OutcomesPresenter.Percent(dto.ApprovalRateLast7Days));
        Assert.Equal("—", OutcomesPresenter.Minutes(dto.AvgTaskCompletionMinutes));
        Assert.False(OutcomesPresenter.IsEmpty(dto));

        var bars = OutcomesPresenter.WeeklyBars("Tasks completed", dto.WeeklyTasksCompleted, dto.WeekStartsUtc, new DateTime(2026, 12, 21), TimeZoneInfo.Utc);
        Assert.Equal("Oct 26", bars[0].Label);
        Assert.Equal("Dec 14", bars[^1].Label);
        Assert.Equal("Tasks completed, the last 7 days: 1", bars[^1].Description);
        Assert.Equal("Tasks completed, the week starting Nov 9: 1", bars[2].Description);
        Assert.Equal(1.0, bars[^1].Progress);
    }

    [Fact]
    public void Older_servers_without_week_starts_get_labels_counted_back_from_today()
    {
        var bars = OutcomesPresenter.WeeklyBars("Requests approved", new int[8], null, new DateTime(2026, 12, 21));
        Assert.Equal("Dec 14", bars[^1].Label);
        Assert.Equal("Oct 26", bars[0].Label);
        Assert.All(bars, bar => Assert.Equal(0, bar.Progress));
    }

    [Fact]
    public void Empty_household_is_detected_and_dashes_are_spoken_as_no_data()
    {
        Assert.True(OutcomesPresenter.IsEmpty(Empty()));
        Assert.Equal("Approval rate: no data yet", OutcomesPresenter.MetricDescription("Approval rate", "—"));
        Assert.Equal("Open tasks: 3", OutcomesPresenter.MetricDescription("Open tasks", "3"));
    }

    [Fact]
    public void Series_summary_reads_totals_for_screen_readers()
    {
        Assert.Equal(
            "Tasks completed over 8 weeks: total 5, busiest week 3, last 7 days 1",
            OutcomesPresenter.SeriesSummary("Tasks completed", new[] { 0, 0, 3, 0, 1, 0, 0, 1 }));
        Assert.Equal("Tasks completed: no weekly data", OutcomesPresenter.SeriesSummary("Tasks completed", Array.Empty<int>()));
    }
}
