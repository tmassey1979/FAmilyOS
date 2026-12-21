using FamilyOS.Maui.Controls;
using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

public sealed class NotificationsPage : ContentPage
{
    private readonly NotificationsApiClient _notifications;
    private readonly VerticalStackLayout _items;
    private readonly Label _status;
    private readonly VerticalStackLayout _catalog;
    private bool _loading;

    public NotificationsPage(NotificationsApiClient notifications)
    {
        _notifications = notifications;
        Title = "Notifications";

        _status = Ui.Caption("");
        _items = new VerticalStackLayout { Spacing = 10 };

        var refresh = Ui.Ghost("↻");
        refresh.Clicked += async (_, _) => await LoadAsync();

        var markAll = Ui.Action("Mark all read");
        markAll.Clicked += async (_, _) =>
        {
            try
            {
                await _notifications.MarkAllReadAsync();
                await LoadAsync();
            }
            catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        };

        _catalog = BuildCatalog();
        var about = Ui.Ghost("Who gets what");
        about.Clicked += (_, _) => _catalog.IsVisible = !_catalog.IsVisible;

        Content = Ui.PageScroll(
            Ui.PageHeader("Notifications", "Inbox", markAll, refresh),
            about,
            _catalog,
            _status,
            _items);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        _status.Text = "Loading…";
        _items.Children.Clear();
        try
        {
            var list = await _notifications.GetMineAsync();
            if (list.Count == 0)
            {
                _items.Children.Add(Ui.Empty("Inbox empty", "You are all caught up."));
                _status.Text = "Inbox empty";
            }
            else
            {
                var unread = list.Count(n => !n.IsRead);
                _status.Text = unread > 0 ? $"{unread} unread · {list.Count} total" : $"{list.Count} notifications";
                foreach (var n in list.OrderByDescending(x => x.CreatedAtUtc).Take(40))
                {
                    var stack = new VerticalStackLayout
                    {
                        Spacing = 6,
                        Opacity = n.IsRead ? 0.7 : 1,
                        Children =
                        {
                            Ui.Heading(n.Title),
                            Ui.Body(n.Body),
                            Ui.Caption($"{NotificationCatalog.LabelFor(n.Type)}  ·  {n.CreatedAtUtc.ToLocalTime():g}"),
                            Ui.Caption(NotificationCatalog.WhyYouGotThis(n.Type))
                        }
                    };

                    if (!n.IsRead)
                    {
                        var mark = Ui.Action("Mark read");
                        mark.Clicked += async (_, _) =>
                        {
                            try
                            {
                                await _notifications.MarkReadAsync(n.Id);
                                await LoadAsync();
                            }
                            catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
                        };
                        stack.Children.Add(mark);
                    }

                    if (NotificationDeepLink.HasDestination(n.RelatedEntityType))
                    {
                        var target = NotificationDeepLink.ForEntity(n.Id, n.RelatedEntityType, n.RelatedEntityId);
                        var open = Ui.Action("Open");
                        open.Clicked += async (_, _) =>
                        {
                            try
                            {
                                if (!n.IsRead)
                                    await _notifications.MarkReadAsync(n.Id);
                                await Shell.Current.GoToAsync(target.Route);
                            }
                            catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
                        };
                        stack.Children.Add(open);
                    }

                    _items.Children.Add(Ui.ListCard(stack, railTone: n.IsRead ? "muted" : "info", accent: !n.IsRead));
                }
            }
        }
        catch (FamilyApiException ex)
        {
            _status.Text = UserErrorMessage.From(ex);
        }
        catch (Exception)
        {
            _status.Text = "Could not load notifications.";
        }
        finally
        {
            _loading = false;
        }
    }

    private static VerticalStackLayout BuildCatalog()
    {
        var list = new VerticalStackLayout { Spacing = 10, IsVisible = false };
        list.Children.Add(Ui.Caption("Every notification lands in this inbox and is pushed to your devices. Pushes wait out your quiet hours, except safety alerts."));
        foreach (var entry in NotificationCatalog.Entries)
        {
            list.Children.Add(Ui.ListCard(new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    Ui.Heading(entry.Label),
                    Ui.Body($"When: {entry.Trigger}"),
                    Ui.Body($"Who: {entry.Recipients}"),
                    Ui.Caption(NotificationCatalog.DeliveryNote(entry))
                }
            }, railTone: entry.QuietHoursApply ? "muted" : "info"));
        }
        return list;
    }
}
