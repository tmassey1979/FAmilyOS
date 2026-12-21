using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class NotificationTapQueueTests
{
    private static Dictionary<string, string> Tap(Guid id, string type = "Task") => new()
    {
        ["notificationId"] = id.ToString(),
        ["relatedEntityType"] = type,
        ["relatedEntityId"] = Guid.NewGuid().ToString()
    };

    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FamilyOS.sln")))
            dir = dir.Parent;
        return Path.Combine([dir?.FullName ?? throw new DirectoryNotFoundException("Repository root not found."), .. parts]);
    }

    [Fact]
    public void Cold_start_tap_waits_until_the_session_is_ready()
    {
        var queue = new NotificationTapQueue();
        Assert.True(queue.Capture(Tap(Guid.NewGuid())));

        Assert.Null(queue.TakeReady());

        queue.MarkSessionReady();
        Assert.Equal("TasksPage", queue.TakeReady()!.Route);
        Assert.Null(queue.TakeReady());
    }

    [Fact]
    public void Warm_start_tap_opens_once_the_session_is_ready()
    {
        var queue = new NotificationTapQueue();
        queue.MarkSessionReady();

        Assert.True(queue.Capture(Tap(Guid.NewGuid(), "Request")));
        Assert.Equal("RequestsPage", queue.TakeReady()!.Route);
    }

    [Fact]
    public void The_same_notification_never_navigates_twice()
    {
        var queue = new NotificationTapQueue();
        queue.MarkSessionReady();
        var id = Guid.NewGuid();

        Assert.True(queue.Capture(Tap(id)));
        Assert.NotNull(queue.TakeReady());
        Assert.False(queue.Capture(Tap(id)));
        Assert.Null(queue.TakeReady());
    }

    [Fact]
    public void Latest_tap_wins_while_waiting()
    {
        var queue = new NotificationTapQueue();
        queue.Capture(Tap(Guid.NewGuid(), "Task"));
        queue.Capture(Tap(Guid.NewGuid(), "Calendar"));

        queue.MarkSessionReady();
        Assert.Equal("CalendarPage", queue.TakeReady()!.Route);
    }

    [Fact]
    public void Locking_holds_the_tap_until_unlock()
    {
        var queue = new NotificationTapQueue();
        queue.MarkSessionReady();
        queue.LockSession();
        queue.Capture(Tap(Guid.NewGuid()));

        Assert.Null(queue.TakeReady());
        queue.MarkSessionReady();
        Assert.NotNull(queue.TakeReady());
    }

    [Fact]
    public void Signing_out_drops_pending_taps_so_the_next_account_never_opens_them()
    {
        var queue = new NotificationTapQueue();
        queue.Capture(Tap(Guid.NewGuid()));

        queue.EndSession();
        queue.MarkSessionReady();

        Assert.Null(queue.TakeReady());
    }

    [Fact]
    public void Foreign_payloads_are_ignored()
    {
        var queue = new NotificationTapQueue();
        Assert.False(queue.Capture(new Dictionary<string, string> { ["campaign"] = "spring" }));
        Assert.False(queue.Capture(null));
    }

    [Fact]
    public void App_wires_taps_to_session_lifecycle()
    {
        var app = File.ReadAllText(RepoFile("src", "FamilyOS.Maui", "App.xaml.cs"));
        var program = File.ReadAllText(RepoFile("src", "FamilyOS.Maui", "MauiProgram.cs"));
        var navigator = File.ReadAllText(RepoFile("src", "FamilyOS.Maui", "Services", "NotificationTapNavigator.cs"));

        Assert.Contains("AddSingleton<NotificationTapNavigator>()", program, StringComparison.Ordinal);
        Assert.Contains("messaging.NotificationTapped += OnNotificationTapped", navigator, StringComparison.Ordinal);
        Assert.Contains("MarkReadAsync(notificationId)", navigator, StringComparison.Ordinal);
        Assert.Contains("_notificationTaps.SessionLocked()", app, StringComparison.Ordinal);
        Assert.True(CountOf(app, "_notificationTaps.SessionReadyAsync()") >= 2, "Shell entry points must release pending taps.");
        // Every sign-out path persists the sign-out intent; each must also drop pending taps.
        Assert.Equal(CountOf(app, "SetSignOutRequired(true);"), CountOf(app, "_notificationTaps.SessionEnded();"));
    }

    private static int CountOf(string text, string value)
    {
        var count = 0;
        for (var i = text.IndexOf(value, StringComparison.Ordinal); i >= 0; i = text.IndexOf(value, i + value.Length, StringComparison.Ordinal))
            count++;
        return count;
    }
}
