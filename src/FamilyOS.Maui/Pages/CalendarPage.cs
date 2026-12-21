using Microsoft.Maui.Layouts;
using FamilyOS.Maui.Services;
using FamilyOS.Maui.Controls;

namespace FamilyOS.Maui.Pages;

/// <summary>API-backed family calendar with date navigation and event management.</summary>
public sealed class CalendarPage : ContentPage
{
    private readonly CalendarApiClient _calendar;
    private readonly TasksApiClient _tasks;
    private readonly FamilyApiClient _family;
    private bool _canManageEvents;
    private string? _currentRole;
    private readonly Label _pageTitle = new() { Text = "Calendar", FontSize = 26, FontAttributes = FontAttributes.Bold };
    private readonly Label _pageSubtitle = new() { FontSize = 14, LineBreakMode = LineBreakMode.WordWrap };
    private readonly Dictionary<Guid, string> _taskTitles = new();
    private readonly VerticalStackLayout _events;
    private readonly Label _rangeLabel;
    private readonly Label _status;
    private readonly Button _previous;
    private readonly Button _next;
    private readonly Button _today;
    private readonly Button _add;
    private const int RangeDays = 14;
    private HouseholdCalendarClock _clock = new(null);
    private bool _rangeAnchoredToHousehold;
    private DateOnly _rangeStart = DateOnly.FromDateTime(DateTime.Today);
    private bool _loading;

    public CalendarPage(CalendarApiClient calendar, TasksApiClient tasks, FamilyApiClient family)
    {
        _calendar = calendar;
        _tasks = tasks;
        _family = family;
        Title = "Calendar";
        _pageTitle.SetDynamicResource(VisualElement.StyleProperty, "TextDisplay");
        _pageSubtitle.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _add.IsVisible = false;

        _status = new Label { FontSize = 13 };
        _status.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _rangeLabel = new Label { FontSize = 14, HorizontalTextAlignment = TextAlignment.Center, HorizontalOptions = LayoutOptions.Fill, LineBreakMode = LineBreakMode.WordWrap };
        _rangeLabel.SetDynamicResource(VisualElement.StyleProperty, "TextBodyStrong");

        _previous = new Button { Text = "‹", FontSize = 18, WidthRequest = 48, MinimumHeightRequest = 52, Padding = new Thickness(8, 0) };
        _previous.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        SemanticProperties.SetDescription(_previous, "Previous 14 days");
        _previous.Clicked += async (_, _) => { _rangeStart = _rangeStart.AddDays(-RangeDays); await LoadAsync(); };
        _next = new Button { Text = "›", FontSize = 18, WidthRequest = 48, MinimumHeightRequest = 52, Padding = new Thickness(8, 0) };
        _next.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        SemanticProperties.SetDescription(_next, "Next 14 days");
        _next.Clicked += async (_, _) => { _rangeStart = _rangeStart.AddDays(RangeDays); await LoadAsync(); };
        _today = new Button { Text = "Today", FontSize = 12 };
        _today.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _today.Clicked += async (_, _) => { _rangeStart = _clock.Today; await LoadAsync(); };
        _add = new Button { Text = "New event" };
        _add.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        _add.Clicked += async (_, _) => await CreateEventAsync();

        var toolbar = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 6,
            Children = { _previous, _rangeLabel, _next }
        };
        Grid.SetColumn(_rangeLabel, 1);
        Grid.SetColumn(_next, 2);

        _events = new VerticalStackLayout { Spacing = 12 };
        var heading = new VerticalStackLayout { Spacing = 5, Children = { _pageTitle, _pageSubtitle, _add } };
        var content = new VerticalStackLayout
        {
            HorizontalOptions = LayoutOptions.Fill,
            Padding = new Thickness(16, 12, 16, 28),
            Spacing = 14,
            Children = { heading, toolbar, _today, _status, _events }
        };
        Content = new RefreshView
        {
            Content = new ScrollView { Content = content, Orientation = ScrollOrientation.Vertical, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill },
            Command = new Command(async () => await LoadAsync())
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_events.Children.Count == 0 && !_loading)
            await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        SetBusy(true);
        _status.Text = "Loading family events…";
        try
        {
            // Children may add family events, but the API does not allow them to edit or cancel events.
            // Fail closed if the current member role cannot be loaded.
            try
            {
                var family = await _family.GetMyFamilyAsync();
                var role = family.Members.FirstOrDefault(member => member.Id == family.CurrentMemberId)?.Role;
                ApplyHouseholdTimeZone(family.TimeZone);
                _currentRole = role;
                _canManageEvents = string.Equals(role, "Owner", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(role, "Adult", StringComparison.OrdinalIgnoreCase);
                _add.IsVisible = IsKnownRole;
                _pageTitle.Text = IsChildMember ? "My week"
                    : IsTeenMember ? "My calendar" : "Family calendar";
                _pageSubtitle.Text = IsChildMember ? "See what’s happening with your family."
                    : IsTeenMember ? "Keep track of your plans and family events."
                    : "Your family, on the same page.";
                if (_clock.DiffersFromDevice)
                    _pageSubtitle.Text += $" Times are shown in household time ({_clock.TimeZone.Id}).";
                _add.Text = IsChildMember || IsTeenMember ? "Add to my calendar" : "New event";
            }
            catch
            {
                _currentRole = null;
                _canManageEvents = false;
                _add.IsVisible = false;
                _pageTitle.Text = "Calendar";
                _pageSubtitle.Text = "Your calendar is unavailable until your family profile loads.";
            }

            _rangeLabel.Text = $"{_rangeStart:MMM d} – {_rangeStart.AddDays(RangeDays - 1):MMM d, yyyy}";
            var (fromUtc, toUtc) = _clock.RangeUtc(_rangeStart, RangeDays);
            var events = await _calendar.GetRangeAsync(fromUtc, toUtc);
            _taskTitles.Clear();
            try
            {
                List<FamilyTaskDto> tasks = IsAdultMember
                    ? await _tasks.GetFamilyTasksAsync()
                    : IsYouthMember ? await _tasks.GetMyTasksAsync() : new List<FamilyTaskDto>();
                foreach (var task in tasks)
                    _taskTitles[task.Id] = task.Title;
            }
            catch
            {
                // Calendar events remain useful if task details are temporarily unavailable.
            }
            _events.Children.Clear();
            if (events.Count == 0)
            {
                AddInfoCard(
                    IsChildMember ? "Nothing planned yet" : IsTeenMember ? "No upcoming events" : "No events in this period",
                    IsChildMember ? "Family plans and events will show up here."
                    : IsTeenMember ? "Your plans and family events will show up here."
                    : "Move to another date range or add a family event.");
                _status.Text = "Calendar is up to date.";
            }
            else
            {
                _status.Text = $"{events.Count} event{(events.Count == 1 ? "" : "s")}";
                foreach (var (day, dayEvents) in _clock.GroupByDay(events, _rangeStart, RangeDays))
                {
                    var heading = new Label { Text = day.ToString("dddd, MMMM d"), FontSize = 16, FontAttributes = FontAttributes.Bold };
                    heading.SetDynamicResource(VisualElement.StyleProperty, "TextTitle");
                    _events.Children.Add(heading);
                    foreach (var item in dayEvents) AddEvent(item);
                }
            }
        }
        catch (OperationCanceledException)
        {
            _status.Text = "The calendar request timed out. Pull to refresh and try again.";
        }
        catch (FamilyApiException ex)
        {
            _status.Text = UserErrorMessage.From(ex);
        }
        catch (HttpRequestException)
        {
            _status.Text = "FamilyOS could not be reached. Check your connection and try again.";
        }
        catch (Exception)
        {
            _status.Text = "Something went wrong while loading the family calendar.";
        }
        finally
        {
            _loading = false;
            SetBusy(false);
        }
    }

    private void AddEvent(CalendarEventDto item)
    {
        var stack = new VerticalStackLayout { Spacing = 7 };
        var title = new Label { Text = item.Title, FontSize = 17, FontAttributes = FontAttributes.Bold };
        title.SetDynamicResource(VisualElement.StyleProperty, "TextBodyStrong");
        stack.Children.Add(title);
        if (item.IsSystemGenerated)
        {
            var generatedLabel = new Label { Text = "FamilyOS birthday", FontSize = 12 };
            generatedLabel.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
            stack.Children.Add(generatedLabel);
        }

        var details = new List<string> { _clock.FormatWhen(item) };
        if (!string.IsNullOrWhiteSpace(item.Location)) details.Add(item.Location);
        var meta = new Label { Text = string.Join(" · ", details), FontSize = 13 };
        meta.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        stack.Children.Add(meta);

        if (!string.IsNullOrWhiteSpace(item.Description))
        {
            var description = new Label { Text = item.Description, FontSize = 14 };
            description.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
            stack.Children.Add(description);
        }

        if (item.LinkedTaskId is not null || item.LinkedRequestId is not null)
        {
            var linked = item.LinkedTaskId is Guid taskId
                ? $"{(IsChildMember ? "Chore" : IsTeenMember ? "Responsibility" : "Task")}: {_taskTitles.GetValueOrDefault(taskId, "Linked task")}"
                : "Linked to a family request";
            var linkLabel = new Label { Text = linked, FontSize = 12 };
            linkLabel.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
            stack.Children.Add(linkLabel);
        }

        if (_canManageEvents && !item.IsSystemGenerated)
        {
            var actions = new FlexLayout { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap };
            var edit = new Button { Text = "Edit", FontSize = 12, MinimumHeightRequest = 52 };
            edit.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
            edit.Clicked += async (_, _) => await EditEventAsync(item);
            var cancel = new Button { Text = "Cancel event", FontSize = 12, MinimumHeightRequest = 52 };
            cancel.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
            cancel.Clicked += async (_, _) => await CancelEventAsync(item);
            actions.Children.Add(edit);
            actions.Children.Add(cancel);
            stack.Children.Add(actions);
        }

        _events.Children.Add(Ui.ListCard(stack, "info"));
    }

    private async Task CreateEventAsync()
    {
        var title = await DisplayPromptAsync("New event", "Event title");
        if (string.IsNullOrWhiteSpace(title)) return;
        var kind = await DisplayActionSheetAsync("Event type", "Cancel", null, TimedEventChoice, AllDayEventChoice);
        if (kind is not (TimedEventChoice or AllDayEventChoice)) return;
        var allDay = kind == AllDayEventChoice;
        var defaultStart = _rangeStart < _clock.Today ? _clock.Today : _rangeStart;
        var pickedStart = await PickEventDateTimeAsync(allDay ? "Event date" : "Event start",
            defaultStart.ToDateTime(new TimeOnly(18, 0)), includeTime: !allDay);
        if (!pickedStart.HasValue) return;
        var location = await DisplayPromptAsync("Location", "Optional location", "Save", "Skip", maxLength: 160);
        Guid? linkedTaskId = null;
        try
        {
            if (!IsKnownRole) return;
            List<FamilyTaskDto> tasks = IsAdultMember
                ? await _tasks.GetFamilyTasksAsync()
                : await _tasks.GetMyTasksAsync();
            var linkable = tasks.Where(t => t.Status is not ("Completed" or "Cancelled" or "Skipped"))
                .OrderBy(t => t.DueDate ?? DateTime.MaxValue).ThenBy(t => t.Title).ToList();
            if (linkable.Count > 0)
            {
                var choices = linkable.Select(t => $"{t.Title} · {t.Status}").ToArray();
                var selected = await DisplayActionSheetAsync("Link to a task? (Optional)", "No task", "Cancel", choices);
                if (selected is not null && selected != "No task" && selected != "Cancel")
                {
                    var index = Array.IndexOf(choices, selected);
                    if (index >= 0) linkedTaskId = linkable[index].Id;
                }
                if (selected == "Cancel") return;
            }
        }
        catch (FamilyApiException ex)
        {
            await DisplayAlertAsync("Could not load tasks", UserErrorMessage.From(ex), "Continue without link");
        }

        var (start, end) = allDay
            ? _clock.AllDayUtc(DateOnly.FromDateTime(pickedStart.Value))
            : (_clock.ToUtc(pickedStart.Value), _clock.ToUtc(pickedStart.Value).AddHours(1));
        var body = new CalendarEventWriteDto(title.Trim(), start, end, allDay,
            string.IsNullOrWhiteSpace(location) ? null : location.Trim(), LinkedTaskId: linkedTaskId);
        await SaveAsync(() => _calendar.CreateAsync(body), "Event created.");
    }

    private async Task EditEventAsync(CalendarEventDto item)
    {
        var title = await DisplayPromptAsync("Edit event", "Event title", initialValue: item.Title, maxLength: 160);
        if (string.IsNullOrWhiteSpace(title)) return;
        var pickedStart = await PickEventDateTimeAsync(item.AllDay ? "Event date" : "Event start",
            _clock.ToHouseholdLocal(item.StartUtc), includeTime: !item.AllDay);
        if (!pickedStart.HasValue) return;
        var location = await DisplayPromptAsync("Location", "Optional location", initialValue: item.Location ?? "", maxLength: 160);
        var (start, end) = CalendarEventEditPolicy.Reschedule(_clock, item, pickedStart.Value);
        var body = new CalendarEventWriteDto(title.Trim(), start, end, item.AllDay,
            string.IsNullOrWhiteSpace(location) ? null : location.Trim());
        await SaveAsync(() => _calendar.UpdateAsync(item.Id, body), "Event updated.");
    }

    private void ApplyHouseholdTimeZone(string? timeZoneId)
    {
        _clock = new HouseholdCalendarClock(timeZoneId);
        if (_rangeAnchoredToHousehold) return;
        // The first range was computed from the device date before the household zone was known.
        _rangeAnchoredToHousehold = true;
        _rangeStart = _clock.Today;
    }

    private const string TimedEventChoice = "Timed event";
    private const string AllDayEventChoice = "All-day event";

    private async Task<DateTime?> PickEventDateTimeAsync(string title, DateTime initialValue, bool includeTime = true)
    {
        var completion = new TaskCompletionSource<DateTime?>();
        var date = new DatePicker { Date = initialValue.Date, Format = "ddd, MMM d, yyyy" };
        var time = new TimePicker { Time = initialValue.TimeOfDay, Format = "h:mm tt", IsVisible = includeTime };
        var page = new ContentPage { Title = title };
        var cancel = new Button { Text = "Cancel" };
        cancel.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        cancel.Clicked += async (_, _) => { completion.TrySetResult(null); await Navigation.PopModalAsync(); };
        var save = new Button { Text = "Use this time" };
        save.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        save.Clicked += async (_, _) =>
        {
            completion.TrySetResult((date.Date ?? initialValue.Date).Date + (time.Time ?? initialValue.TimeOfDay));
            await Navigation.PopModalAsync();
        };
        page.Content = new VerticalStackLayout
        {
            Padding = 24, Spacing = 16, VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = title, FontSize = 20, FontAttributes = FontAttributes.Bold },
                new Label { Text = "Date" }, date,
                new Label { Text = "Time", IsVisible = includeTime }, time,
                new HorizontalStackLayout { Spacing = 10, Children = { cancel, save } }
            }
        };
        await Navigation.PushModalAsync(new NavigationPage(page));
        return await completion.Task;
    }

    private async Task CancelEventAsync(CalendarEventDto item)
    {
        var confirm = await DisplayAlertAsync("Cancel event", $"Cancel “{item.Title}”?", "Cancel event", "Keep event");
        if (!confirm) return;
        try
        {
            await _calendar.CancelAsync(item.Id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Calendar update failed", ex is FamilyApiException ? UserErrorMessage.From(ex) : "The event could not be cancelled.", "OK");
        }
    }

    private async Task SaveAsync(Func<Task<CalendarEventDto>> save, string successMessage)
    {
        try
        {
            await save();
            await DisplayAlertAsync("Calendar", successMessage, "OK");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Calendar update failed", ex is FamilyApiException ? UserErrorMessage.From(ex) : "The event could not be saved.", "OK");
        }
    }

    private bool IsChildMember => string.Equals(_currentRole, "Child", StringComparison.OrdinalIgnoreCase);
    private bool IsTeenMember => string.Equals(_currentRole, "Teen", StringComparison.OrdinalIgnoreCase);
    private bool IsYouthMember => IsChildMember || IsTeenMember;
    private bool IsAdultMember => string.Equals(_currentRole, "Owner", StringComparison.OrdinalIgnoreCase)
        || string.Equals(_currentRole, "Adult", StringComparison.OrdinalIgnoreCase);
    private bool IsKnownRole => IsAdultMember || IsYouthMember;

    private void AddInfoCard(string title, string detail)
    {
        _events.Children.Add(Ui.Empty(title, detail));
    }

    private void SetBusy(bool busy)
    {
        _previous.IsEnabled = !busy;
        _next.IsEnabled = !busy;
        _today.IsEnabled = !busy;
        _add.IsEnabled = !busy;
    }
}
