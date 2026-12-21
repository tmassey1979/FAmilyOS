using FamilyOS.Maui.Services.Offline;

namespace FamilyOS.Maui.Pages;

/// <summary>
/// Makes queued offline changes visible and provides explicit retry/discard recovery.
/// Request bodies are intentionally never rendered because they may contain private data.
/// </summary>
public sealed class PendingChangesPage : ContentPage
{
    private readonly OfflineStore _store;
    private readonly OfflineFlushService _flush;
    private readonly VerticalStackLayout _items = new() { Spacing = 12 };
    private readonly Label _status = new() { FontSize = 13 };
    private bool _busy;

    public PendingChangesPage(OfflineStore store, OfflineFlushService flush)
    {
        _store = store;
        _flush = flush;
        Title = "Pending changes";

        var heading = new Label { Text = "Pending changes", FontSize = 25, FontAttributes = FontAttributes.Bold };
        heading.SetDynamicResource(VisualElement.StyleProperty, "TextDisplay");
        var explanation = new Label
        {
            Text = "Changes made offline stay on this device until they sync. Failed changes remain here until you retry or discard them. Request contents are hidden.",
            FontSize = 13
        };
        var refresh = new Button { Text = "Refresh" };
        refresh.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        refresh.Clicked += (_, _) => RefreshQueue();

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(18, 12),
                Spacing = 14,
                Children = { heading, explanation, _status, refresh, _items }
            }
        };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        RefreshQueue();
    }

    private void RefreshQueue()
    {
        _items.Children.Clear();
        if (!_store.HasScope)
        {
            _status.Text = "Sign in and open a household to view its pending changes.";
            return;
        }

        List<QueuedMutation> queue;
        try
        {
            queue = _store.GetQueue();
        }
        catch (InvalidDataException)
        {
            _status.Text = "The encrypted pending-change queue could not be read. It has been preserved; do not clear app storage.";
            return;
        }

        _status.Text = queue.Count == 0
            ? "Everything is synced. There are no pending changes."
            : $"{queue.Count} pending change(s), oldest first. Changes replay in order.";

        foreach (var item in queue)
            _items.Children.Add(CreateMutationCard(item));
    }

    private View CreateMutationCard(QueuedMutation item)
    {
        var expired = item.RequiresUserAction
            && item.LastFailureStatusCode == OfflineReplayHorizon.ExpiredStatusCode;
        var state = expired
            ? $"Too old to sync safely (over {OfflineReplayHorizon.MaxReplayAge.TotalDays:0} days). Discard it and make the change again."
            : item.RequiresUserAction
            ? $"Needs attention · HTTP {item.LastFailureStatusCode?.ToString() ?? "4xx"}"
            : item.NextAttemptAtUtc is { } next && next > DateTime.UtcNow
                ? $"Waiting to retry · {next.ToLocalTime():t}"
                : item.Attempts > 0
                    ? $"Retrying · attempt {item.Attempts}"
                    : "Waiting to sync";

        var detail = new Label
        {
            Text = $"{item.Method} {item.Path}\n{state}\nAdded {item.EnqueuedAtUtc.ToLocalTime():g}",
            FontSize = 13
        };
        var retry = new Button { Text = "Retry this change", IsVisible = !expired };
        retry.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        retry.Clicked += async (_, _) => await RetryAsync(item.Id);
        var discard = new Button { Text = "Discard", FontSize = 13 };
        discard.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        discard.Clicked += async (_, _) => await DiscardAsync(item.Id);
        var actions = new HorizontalStackLayout { Spacing = 8, Children = { retry, discard } };
        var card = new Border
        {
            Padding = 14,
            Content = new VerticalStackLayout { Spacing = 10, Children = { detail, actions } }
        };
        card.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return card;
    }

    private async Task RetryAsync(string id)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            _store.PrepareForRetry(id);
            _status.Text = "Retrying queued changes in order…";
            await _flush.FlushAsync();
            RefreshQueue();
        }
        catch (Exception)
        {
            _status.Text = "The change could not be retried. It remains in the queue.";
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task DiscardAsync(string id)
    {
        if (_busy) return;
        var confirmed = await DisplayAlertAsync(
            "Discard this change?",
            "This permanently removes the selected offline change from this device. It will not be sent to your household.",
            "Discard",
            "Keep it");
        if (!confirmed) return;

        try
        {
            _store.RemoveFromQueue(id);
            RefreshQueue();
        }
        catch (Exception)
        {
            _status.Text = "The change could not be discarded. It remains in the queue.";
        }
    }
}
