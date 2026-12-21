using System.Text.RegularExpressions;
using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class PulseDashboardStatusTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 18, 0, 0, TimeSpan.Zero);

    private static PulseDto Pulse(
        PulseNextActionDto? next = null,
        int awaiting = 0,
        int dueToday = 0,
        int needAccept = 0,
        int comingUp = 0,
        PulseProcurementSummaryDto? procurement = null) =>
        new("Welcome, Sam", "Owner", null, next, [], [],
            Enumerable.Range(0, comingUp).Select(i => new PulseUpcomingItemDto("Event", Guid.NewGuid(), $"Event {i}", Now.UtcDateTime, null)).ToList(),
            new PulseHouseholdSummaryDto(awaiting, dueToday, needAccept, null),
            procurement, []);

    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FamilyOS.sln")))
            dir = dir.Parent;
        return Path.Combine([dir?.FullName ?? throw new DirectoryNotFoundException("Repository root not found."), .. parts]);
    }

    [Fact]
    public void New_household_with_nothing_to_do_is_empty_with_guidance()
    {
        var view = PulseDashboardStatus.ForSuccess(Pulse());

        Assert.Equal(PulseLoadState.Empty, view.State);
        Assert.Equal(PulseDashboardStatus.EmptyBanner, view.Banner);
    }

    [Theory]
    [InlineData(1, 0, 0, 0)]
    [InlineData(0, 1, 0, 0)]
    [InlineData(0, 0, 1, 0)]
    [InlineData(0, 0, 0, 1)]
    public void Any_real_activity_makes_the_dashboard_ready(int awaiting, int dueToday, int needAccept, int comingUp)
    {
        var view = PulseDashboardStatus.ForSuccess(Pulse(awaiting: awaiting, dueToday: dueToday, needAccept: needAccept, comingUp: comingUp));

        Assert.Equal(PulseLoadState.Ready, view.State);
        Assert.Null(view.Banner);
    }

    [Fact]
    public void Next_action_or_shopping_alone_is_not_empty()
    {
        Assert.Equal(PulseLoadState.Ready, PulseDashboardStatus.ForSuccess(
            Pulse(next: new PulseNextActionDto("Task", Guid.NewGuid(), "Feed the cat", null, "Start", null))).State);
        Assert.Equal(PulseLoadState.Ready, PulseDashboardStatus.ForSuccess(
            Pulse(procurement: new PulseProcurementSummaryDto(2, 0, null))).State);
    }

    [Fact]
    public void Failed_refresh_keeps_earlier_data_and_says_how_old_it_is()
    {
        var view = PulseDashboardStatus.ForFailure(false, "Server error", Now.AddMinutes(-12), Now);

        Assert.Equal(PulseLoadState.Stale, view.State);
        Assert.True(view.KeepPreviousData);
        Assert.Equal("Couldn't refresh. Showing what we had 12 min ago.", view.Banner);
    }

    [Fact]
    public void Offline_with_earlier_data_keeps_it()
    {
        var view = PulseDashboardStatus.ForFailure(true, "ignored", Now.AddHours(-3), Now);

        Assert.Equal(PulseLoadState.Offline, view.State);
        Assert.True(view.KeepPreviousData);
        Assert.Equal("You're offline. Showing what we had 3 hr ago.", view.Banner);
    }

    [Fact]
    public void Offline_without_data_clears_the_dashboard()
    {
        var view = PulseDashboardStatus.ForFailure(true, "ignored", null, Now);

        Assert.Equal(PulseLoadState.Offline, view.State);
        Assert.False(view.KeepPreviousData);
        Assert.Equal(PulseDashboardStatus.OfflineNoDataBanner, view.Banner);
    }

    [Fact]
    public void Failure_without_data_shows_the_safe_error_message()
    {
        var view = PulseDashboardStatus.ForFailure(false, "FamilyOS could not load the dashboard.", null, Now);

        Assert.Equal(PulseLoadState.Failed, view.State);
        Assert.False(view.KeepPreviousData);
        Assert.Equal("FamilyOS could not load the dashboard.", view.Banner);
    }

    [Fact]
    public void Network_failures_count_as_offline()
    {
        Assert.True(PulseDashboardStatus.IsOfflineFailure(new HttpRequestException("no route")));
        Assert.True(PulseDashboardStatus.IsOfflineFailure(new TaskCanceledException()));
        Assert.False(PulseDashboardStatus.IsOfflineFailure(new InvalidOperationException()));
    }

    [Fact]
    public void Members_failure_is_not_shown_as_an_empty_household()
    {
        Assert.NotEqual(PulseDashboardStatus.MembersMessage(true), PulseDashboardStatus.MembersMessage(false));
    }

    [Theory]
    [InlineData(20, "a moment ago")]
    [InlineData(60, "1 min ago")]
    [InlineData(7200, "2 hr ago")]
    [InlineData(86400, "1 day ago")]
    [InlineData(259200, "3 days ago")]
    public void Ages_read_naturally(int seconds, string expected)
    {
        Assert.Equal(expected, PulseDashboardStatus.FormatAge(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void Home_page_uses_status_presenter_and_never_keeps_a_stuck_spinner()
    {
        var home = File.ReadAllText(RepoFile("src", "FamilyOS.Maui", "Pages", "HomePage.cs"));
        Assert.Contains("PulseDashboardStatus.ForSuccess(pulse)", home, StringComparison.Ordinal);
        Assert.Contains("PulseDashboardStatus.ForFailure(", home, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Walmart\"", File.ReadAllText(RepoFile("src", "FamilyOS.Application", "Pulse", "PulseQueries.cs")), StringComparison.Ordinal);

        // A plain RefreshView never stops spinning unless IsRefreshing is reset; pages use FoRefreshView.
        var pages = Directory.EnumerateFiles(RepoFile("src", "FamilyOS.Maui", "Pages"), "*.cs");
        var offenders = pages.Where(p => Regex.IsMatch(File.ReadAllText(p), @"new\s+RefreshView\b")).Select(Path.GetFileName).ToList();
        Assert.Empty(offenders);
    }
}
