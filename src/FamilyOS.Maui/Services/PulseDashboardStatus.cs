namespace FamilyOS.Maui.Services;

public enum PulseLoadState
{
    Ready,
    Empty,
    Stale,
    Offline,
    Failed
}

/// <summary>What the Home dashboard shows after a load attempt.</summary>
/// <param name="Banner">Status line above the dashboard, or null for none.</param>
/// <param name="KeepPreviousData">True when the last good Pulse should stay on screen.</param>
public sealed record PulseStatusView(PulseLoadState State, string? Banner, bool KeepPreviousData);

/// <summary>
/// Distinguishes the Home dashboard's states (#33): ready, empty new household, stale data
/// after a failed refresh, offline with or without earlier data, and outright failure.
/// Counts always come from the API; nothing here invents values.
/// </summary>
public static class PulseDashboardStatus
{
    public const string EmptyBanner = "Nothing needs you yet. Add a task or a request and it will show up here.";
    public const string OfflineNoDataBanner = "You're offline. Connect to load your family dashboard.";
    public const string MembersUnavailable = "Couldn't load household members. Pull down to try again.";
    public const string MembersEmpty = "Your household members will appear here.";

    public static bool IsEmpty(PulseDto pulse) =>
        pulse.NextAction is null
        && pulse.NeedsAttention.Count == 0
        && pulse.WaitingBlockers.Count == 0
        && pulse.ComingUp.Count == 0
        && pulse.Conditions.Count == 0
        && pulse.Procurement is null
        && pulse.Household.RequestsAwaitingApproval == 0
        && pulse.Household.TasksDueToday == 0
        && pulse.Household.TasksNeedingAcceptance == 0;

    public static PulseStatusView ForSuccess(PulseDto pulse) =>
        IsEmpty(pulse)
            ? new PulseStatusView(PulseLoadState.Empty, EmptyBanner, KeepPreviousData: false)
            : new PulseStatusView(PulseLoadState.Ready, null, KeepPreviousData: false);

    /// <param name="offline">True for network failures (no connection, timeout).</param>
    /// <param name="errorMessage">User-safe message for other failures.</param>
    /// <param name="lastLoadedAt">When Pulse last loaded successfully this session.</param>
    public static PulseStatusView ForFailure(bool offline, string errorMessage, DateTimeOffset? lastLoadedAt, DateTimeOffset now)
    {
        if (lastLoadedAt is { } loaded)
        {
            var age = FormatAge(now - loaded);
            return offline
                ? new PulseStatusView(PulseLoadState.Offline, $"You're offline. Showing what we had {age}.", KeepPreviousData: true)
                : new PulseStatusView(PulseLoadState.Stale, $"Couldn't refresh. Showing what we had {age}.", KeepPreviousData: true);
        }

        return offline
            ? new PulseStatusView(PulseLoadState.Offline, OfflineNoDataBanner, KeepPreviousData: false)
            : new PulseStatusView(PulseLoadState.Failed, errorMessage, KeepPreviousData: false);
    }

    public static bool IsOfflineFailure(Exception ex) =>
        ex is HttpRequestException || ex is TaskCanceledException || ex.InnerException is HttpRequestException;

    public static string MembersMessage(bool loadFailed) => loadFailed ? MembersUnavailable : MembersEmpty;

    public static string FormatAge(TimeSpan age)
    {
        if (age < TimeSpan.FromMinutes(1)) return "a moment ago";
        if (age < TimeSpan.FromHours(1)) return $"{(int)age.TotalMinutes} min ago";
        if (age < TimeSpan.FromDays(1)) return $"{(int)age.TotalHours} hr ago";
        return $"{(int)age.TotalDays} day{((int)age.TotalDays == 1 ? "" : "s")} ago";
    }
}
