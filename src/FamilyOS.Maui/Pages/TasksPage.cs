using Microsoft.Maui.Layouts;
using FamilyOS.Maui.Services;
using FamilyOS.Maui.Controls;
using System.Globalization;

namespace FamilyOS.Maui.Pages;

/// <summary>
/// API-backed view of the signed-in member's tasks.
/// Compact header aligned with the Home command-center look.
/// </summary>
public sealed partial class TasksPage : ContentPage, IQueryAttributable
{
    private readonly TasksApiClient _tasks;
    private readonly FamilyApiClient _family;
    private readonly PulseRefreshSignal _pulseRefresh;
    private readonly VerticalStackLayout _items;
    private readonly VerticalStackLayout _recurrences;
    private readonly VerticalStackLayout _routinesSection = new() { Spacing = 8 };
    private bool _canManageHouseholdTasks;
    private string? _currentRole;
    private bool _isToddlerMember;
    private Guid? _currentMemberId;
    private readonly Label _status;
    private readonly Button _refresh;
    private readonly Button _create;
    private readonly Button _mine;
    private readonly Button _scope;
    private readonly Button _createdByMe;
    private readonly Button _history;
    private readonly Label _heading;
    private bool _showFamilyTasks;
    private bool _showCreatedByMe;
    private bool _showHistory;
    private bool _loading;
    private string? _lastErrorDetails;
    private readonly Button _copyErrorButton = new() { Text = "Copy error details", IsVisible = false, FontSize = 12, HeightRequest = 36 };

    public TasksPage(TasksApiClient tasks, FamilyApiClient family, PulseRefreshSignal pulseRefresh)
    {
        _tasks = tasks;
        _family = family;
        _pulseRefresh = pulseRefresh;
        Title = "Tasks";

        _status = new Label { Text = "Loading your tasks\u2026", FontSize = 13 };
        _status.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        _copyErrorButton.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");

        _refresh = new Button
        {
            Text = "Refresh",
            FontSize = 13,
            HeightRequest = 36,
            Padding = new Thickness(12, 0),
            VerticalOptions = LayoutOptions.Center
        };
        _refresh.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _refresh.Clicked += async (_, _) => await LoadAsync();

        _create = new Button
        {
            Text = "New task",
            FontSize = 13,
            HeightRequest = 36,
            Padding = new Thickness(14, 0),
            VerticalOptions = LayoutOptions.Center
        };
        _create.SetDynamicResource(Button.BackgroundColorProperty, "AccentPrimary");
        _create.SetDynamicResource(Button.TextColorProperty, "TextOnAccent");
        _create.CornerRadius = 18;
        _create.Clicked += async (_, _) => await CreateTaskAsync();
        _create.IsVisible = false;

        _heading = new Label
        {
            Text = "My tasks",
            FontSize = 22,
            FontAttributes = FontAttributes.Bold,
            VerticalTextAlignment = TextAlignment.Center
        };
        _heading.SetDynamicResource(Label.TextColorProperty, "TextPrimary");

        _mine = new Button { Text = "Assigned to me", FontSize = 13, HeightRequest = 36, Padding = new Thickness(12, 0) };
        _mine.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        _mine.Clicked += async (_, _) =>
        {
            _showFamilyTasks = false;
            _showCreatedByMe = false;
            _showHistory = false;
            UpdateTaskViews();
            await LoadAsync();
        };

        _scope = new Button
        {
            Text = "Family",
            FontSize = 13,
            HeightRequest = 36,
            Padding = new Thickness(12, 0),
            VerticalOptions = LayoutOptions.Center
        };
        _scope.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _scope.IsVisible = false;
        _scope.Clicked += async (_, _) =>
        {
            _showFamilyTasks = true;
            _showCreatedByMe = false;
            _showHistory = false;
            UpdateTaskViews();
            await LoadAsync();
        };

        _createdByMe = new Button { Text = "Created by me", FontSize = 13, HeightRequest = 36, Padding = new Thickness(12, 0) };
        _createdByMe.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _createdByMe.Clicked += async (_, _) =>
        {
            _showFamilyTasks = false;
            _showCreatedByMe = true;
            _showHistory = false;
            UpdateTaskViews();
            await LoadAsync();
        };

        _history = new Button { Text = "History", FontSize = 13, HeightRequest = 36, Padding = new Thickness(12, 0) };
        _history.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _history.Clicked += async (_, _) =>
        {
            _showFamilyTasks = false;
            _showCreatedByMe = false;
            _showHistory = true;
            UpdateTaskViews();
            await LoadAsync();
        };

        _items = new VerticalStackLayout { Spacing = 12 };
        _recurrences = new VerticalStackLayout { Spacing = 10 };

        var eyebrow = new Label
        {
            Text = "TASKS",
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            CharacterSpacing = 1.6
        };
        eyebrow.SetDynamicResource(Label.TextColorProperty, "AccentGlow");

        var titleRow = new VerticalStackLayout
        {
            Spacing = 8,
            Children = { _heading }
        };

        var actions = new FlexLayout
        {
            Direction = FlexDirection.Row,
            Wrap = FlexWrap.Wrap,
            AlignItems = FlexAlignItems.Center,
            Children = { _mine, _scope, _createdByMe, _history, _create, _refresh }
        };
        titleRow.Children.Add(actions);

        var scan = new BoxView { HeightRequest = 2, Opacity = 0.85, Margin = new Thickness(0, 2, 0, 0) };
        scan.SetDynamicResource(BoxView.ColorProperty, "AccentPrimary");

        var header = new VerticalStackLayout
        {
            Spacing = 8,
            Children = { eyebrow, titleRow, scan, _status, _copyErrorButton }
        };

        var routinesTitle = new Label
        {
            Text = "Recurring routines",
            FontSize = 16,
            FontAttributes = FontAttributes.Bold,
            Margin = new Thickness(0, 8, 0, 0)
        };
        routinesTitle.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var routinesHint = new Label
        {
            Text = "Repeating household tasks \u2014 stop a series when it is no longer needed.",
            FontSize = 13
        };
        routinesHint.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        _routinesSection.Children.Add(routinesTitle);
        _routinesSection.Children.Add(routinesHint);
        _routinesSection.Children.Add(CreateRecurrenceButton());
        _routinesSection.Children.Add(_recurrences);
        _routinesSection.IsVisible = false;

        var layout = new VerticalStackLayout
        {
            HorizontalOptions = LayoutOptions.Fill,
            Padding = new Thickness(16, 12, 16, 24),
            Spacing = 14,
            Children = { header, _items, _routinesSection }
        };
        Content = new RefreshView
        {
            Content = new ScrollView { Content = layout, Orientation = ScrollOrientation.Vertical, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill },
            Command = new Command(async () => await LoadAsync())
        };
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("scope", out var scope) &&
            string.Equals(scope?.ToString(), "family", StringComparison.OrdinalIgnoreCase))
        {
            _showFamilyTasks = true;
            _scope.Text = "Mine";
            _heading.Text = "Household tasks";
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_loading)
            await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        _refresh.IsEnabled = false;
        _create.IsEnabled = false;
        _status.Text = "Loading your tasks\u2026";
        try
        {
            string? currentRole = null;
            try
            {
                var family = await _family.GetMyFamilyAsync();
                _currentMemberId = family.CurrentMemberId;
                var currentMember = family.Members.FirstOrDefault(member => member.Id == family.CurrentMemberId);
                currentRole = currentMember?.Role;
                _isToddlerMember = string.Equals(currentMember?.ExperienceBand, "Toddler", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                _currentMemberId = null;
                /* Task list remains useful when optional role context is unavailable. */
            }
            _currentRole = currentRole;
            _canManageHouseholdTasks = YouthRolePolicy.CanManageHouseholdTasks(currentRole);
            var canManageHouseholdTasks = _canManageHouseholdTasks;
            _mine.IsVisible = true;
            _scope.IsVisible = canManageHouseholdTasks;
            _createdByMe.IsVisible = canManageHouseholdTasks;
            _history.IsVisible = true;
            _create.IsVisible = canManageHouseholdTasks && !_isToddlerMember;
            _routinesSection.IsVisible = canManageHouseholdTasks;
            if (!canManageHouseholdTasks)
            {
                _showFamilyTasks = false;
                _showCreatedByMe = false;
            }
            UpdateTaskViews();

            // Each view has a precise ownership meaning: assigned to me,
            // created by me, household-wide (adult only), or completed history.
            var tasks = _showFamilyTasks
                ? await _tasks.GetFamilyTasksAsync()
                : _showCreatedByMe
                    ? await _tasks.GetCreatedByMeTasksAsync()
                    : _showHistory
                        ? await GetHistoryTasksAsync()
                        : await _tasks.GetMyTasksAsync();

            tasks = tasks
                .Where(task => _showHistory ? IsHistoryStatus(task.Status) : !IsHistoryStatus(task.Status))
                .GroupBy(task => task.Id)
                .Select(group => group.OrderByDescending(task => task.CreatedAtUtc).First())
                .ToList();

            _heading.Text = _showFamilyTasks ? "Household tasks"
                : _showCreatedByMe ? "Created by me"
                : _showHistory && string.Equals(currentRole, "Child", StringComparison.OrdinalIgnoreCase) ? "Past chores"
                : _showHistory && string.Equals(currentRole, "Teen", StringComparison.OrdinalIgnoreCase) ? "Past responsibilities"
                : _showHistory ? "Task history"
                : _isToddlerMember ? "My picture chores"
                : string.Equals(currentRole, "Child", StringComparison.OrdinalIgnoreCase) ? "My chores"
                : string.Equals(currentRole, "Teen", StringComparison.OrdinalIgnoreCase) ? "My responsibilities"
                : "Assigned to me";

            List<RecurrenceDto> recurrences = new();
            string? recurrenceLoadError = null;
            try
            {
                if (canManageHouseholdTasks)
                    recurrences = await _tasks.GetRecurrencesAsync();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                recurrenceLoadError = UserErrorMessage.From(ex);
                _lastErrorDetails = ex.ToString();
                _copyErrorButton.IsVisible = true;
            }

            _items.Children.Clear();
            _recurrences.Children.Clear();
            foreach (var recurrence in recurrences)
                AddRecurrence(recurrence);
            if (recurrenceLoadError is not null)
                AddEmptyCard(_recurrences, "Recurring routines unavailable", "Your tasks are still available. Refresh to retry recurring routines.");
            else if (recurrences.Count == 0)
                AddEmptyCard(_recurrences, "No recurring routines", "Add a daily, weekly, or monthly household routine.");
            if (tasks.Count == 0)
            {
                var isChild = string.Equals(currentRole, "Child", StringComparison.OrdinalIgnoreCase);
                var isTeen = string.Equals(currentRole, "Teen", StringComparison.OrdinalIgnoreCase);
                var emptyTitle = _showHistory && isChild ? "No past chores yet"
                    : _showHistory && isTeen ? "No past responsibilities yet"
                    : _showHistory ? "No completed task history"
                    : _showCreatedByMe ? "You haven't created any tasks"
                    : _showFamilyTasks ? "No household tasks"
                    : isChild ? "No chores to do right now"
                    : isTeen ? "Nothing assigned right now" : "Nothing assigned to you";
                var emptyBody = _showHistory ? "Finished and cancelled work will be kept here."
                    : _showCreatedByMe ? "Tasks you create for other people will appear here."
                    : _showFamilyTasks ? "Create a task and assign it to a household member."
                    : isChild ? "When your family gives you a chore, you’ll see it here."
                    : isTeen ? "New responsibilities will show up here when they’re assigned to you."
                    : "Tasks assigned to you will appear here.";
                AddEmptyCard(_items, emptyTitle, emptyBody);
                _status.Text = "You're all caught up.";
            }
            else
            {
                var overdue = tasks.Count(t => t.IsOverdue);
                var taskNoun = string.Equals(currentRole, "Child", StringComparison.OrdinalIgnoreCase) ? "chore"
                    : string.Equals(currentRole, "Teen", StringComparison.OrdinalIgnoreCase) ? "responsibility" : "task";
                _status.Text = overdue > 0
                    ? $"{tasks.Count} {taskNoun}{(tasks.Count == 1 ? "" : "s")} · {overdue} overdue"
                    : _showFamilyTasks
                        ? $"{tasks.Count} household task{(tasks.Count == 1 ? "" : "s")}"
                        : $"{tasks.Count} {taskNoun}{(tasks.Count == 1 ? "" : "s")} for you";
                foreach (var task in tasks.OrderBy(t => t.IsOverdue ? 0 : 1).ThenBy(t => t.DueDate ?? DateTime.MaxValue))
                    AddTask(task);
            }
        }
        catch (OperationCanceledException)
        {
            _status.Text = "The request timed out. Pull to refresh and try again.";
        }
        catch (FamilyApiException ex)
        {
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _copyErrorButton.IsVisible = true;
            _status.Text = copied
                ? $"{UserErrorMessage.From(ex)} (full error details copied to clipboard; tap Copy error details to copy again)"
                : $"{UserErrorMessage.From(ex)} (clipboard copy failed; tap Copy error details to retry)";
        }
        catch (HttpRequestException ex)
        {
            _lastErrorDetails = ex.ToString();
            _copyErrorButton.IsVisible = true;
            var copied = await ErrorClipboard.TryCopyTextAsync(_lastErrorDetails);
            _status.Text = copied
                ? "FamilyOS could not be reached. Connection error details copied to clipboard."
                : "FamilyOS could not be reached. Tap Copy error details to retry.";
        }
        catch (Exception ex)
        {
            _lastErrorDetails = ex.ToString();
            _copyErrorButton.IsVisible = true;
            var copied = await ErrorClipboard.TryCopyTextAsync(_lastErrorDetails);
            _status.Text = copied
                ? "Something went wrong while loading your tasks. Error details copied to clipboard."
                : "Something went wrong while loading your tasks. Tap Copy error details to retry.";
        }
        finally
        {
            _loading = false;
            _refresh.IsEnabled = true;
            _create.IsEnabled = true;
        }
    }

    private async Task<List<FamilyTaskDto>> GetHistoryTasksAsync()
    {
        var visibleTasks = _canManageHouseholdTasks
            ? await _tasks.GetFamilyTasksAsync()
            : (await _tasks.GetMyTasksAsync())
                .Concat(await _tasks.GetCreatedByMeTasksAsync())
                .ToList();

        return visibleTasks
            .Where(task => IsHistoryStatus(task.Status))
            .GroupBy(task => task.Id)
            .Select(group => group.First())
            .OrderByDescending(task => task.CreatedAtUtc)
            .ToList();
    }

    private static bool IsHistoryStatus(string? status) =>
        NormalizeTaskStatus(status) is "Completed" or "Cancelled" or "Skipped" or "Declined";

    private void UpdateTaskViews()
    {
        _mine.Text = string.Equals(_currentRole, "Child", StringComparison.OrdinalIgnoreCase) ? "My chores"
            : string.Equals(_currentRole, "Teen", StringComparison.OrdinalIgnoreCase) ? "My responsibilities"
            : "Assigned to me";
        _mine.SetDynamicResource(VisualElement.StyleProperty,
            !_showFamilyTasks && !_showCreatedByMe && !_showHistory ? "FoPrimaryButtonStyle" : "FoGhostButtonStyle");
        _scope.Text = "Household";
        _scope.SetDynamicResource(VisualElement.StyleProperty,
            _showFamilyTasks ? "FoPrimaryButtonStyle" : "FoGhostButtonStyle");
        _createdByMe.SetDynamicResource(VisualElement.StyleProperty,
            _showCreatedByMe ? "FoPrimaryButtonStyle" : "FoGhostButtonStyle");
        _history.Text = string.Equals(_currentRole, "Child", StringComparison.OrdinalIgnoreCase) ? "Past chores" : "History";
        _history.SetDynamicResource(VisualElement.StyleProperty,
            _showHistory ? "FoPrimaryButtonStyle" : "FoGhostButtonStyle");
        _heading.Text = _showFamilyTasks ? "Household tasks"
            : _showCreatedByMe ? "Created by me"
            : _showHistory && string.Equals(_currentRole, "Child", StringComparison.OrdinalIgnoreCase) ? "Past chores"
            : _showHistory && string.Equals(_currentRole, "Teen", StringComparison.OrdinalIgnoreCase) ? "Past responsibilities"
            : _showHistory ? "Task history"
            : string.Equals(_currentRole, "Child", StringComparison.OrdinalIgnoreCase) ? "My chores"
            : string.Equals(_currentRole, "Teen", StringComparison.OrdinalIgnoreCase) ? "My responsibilities"
            : "Assigned to me";
    }

    private void AddEmptyCard(VerticalStackLayout host, string title, string body)
    {
        host.Children.Add(Ui.Empty(title, body));
    }

    private void AddTask(FamilyTaskDto task)
    {
        var isInProgress = string.Equals(NormalizeTaskStatus(task.Status), "InProgress", StringComparison.Ordinal);
        var content = new VerticalStackLayout { Spacing = 10 };

        if (isInProgress)
        {
            var activeLabel = new Label
            {
                Text = "●  YOUR ACTIVE TASK",
                FontSize = 11,
                FontAttributes = FontAttributes.Bold,
                CharacterSpacing = 1.1
            };
            activeLabel.SetDynamicResource(Label.TextColorProperty, "AccentGlow");
            content.Children.Add(activeLabel);
        }

        var title = new Label
        {
            Text = task.Title,
            FontSize = 17,
            FontAttributes = FontAttributes.Bold,
            LineBreakMode = LineBreakMode.WordWrap
        };
        title.SetDynamicResource(Label.TextColorProperty, "TextPrimary");

        var status = CreateTaskChip(FormatTaskStatus(task.Status), "BgGlow", "AccentPrimary");
        var header = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 10
        };
        header.Add(title, 0, 0);
        header.Add(status, 1, 0);
        content.Children.Add(header);

        var tags = new FlexLayout
        {
            Direction = FlexDirection.Row,
            Wrap = FlexWrap.Wrap,
            AlignItems = FlexAlignItems.Center
        };
        tags.Children.Add(CreateTaskChip(task.Priority, "BgSurfaceAlt", "TextPrimary"));
        if (task.RewardStars > 0)
            tags.Children.Add(CreateTaskChip($"{task.RewardStars} ★", "BgGlow", "AccentPrimary"));
        if (!string.IsNullOrWhiteSpace(task.Category))
            tags.Children.Add(CreateTaskChip(task.Category!, "BgSurfaceAlt", "TextPrimary"));
        if (task.IsOverdue)
            tags.Children.Add(CreateTaskChip("OVERDUE", "BgGlow", "AccentDanger"));
        content.Children.Add(tags);

        if (!string.IsNullOrWhiteSpace(task.Description))
        {
            var description = new Label
            {
                Text = task.Description,
                FontSize = 13,
                LineBreakMode = LineBreakMode.WordWrap,
                MaxLines = 3
            };
            description.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
            content.Children.Add(description);
        }

        var ownershipParts = new List<string>();
        var isChildView = string.Equals(_currentRole, "Child", StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(task.CreatedByName))
            ownershipParts.Add(_currentMemberId.HasValue && task.CreatedByMemberId == _currentMemberId
                ? (isChildView ? "Added by you" : "Created by you")
                : isChildView ? $"Added by {task.CreatedByName}" : $"Created by {task.CreatedByName}");
        if (!string.IsNullOrWhiteSpace(task.AssignedToName))
            ownershipParts.Add(_currentMemberId.HasValue && task.AssignedToMemberId == _currentMemberId
                ? (isChildView ? "For you" : "Assigned to you")
                : isChildView ? $"For {task.AssignedToName}" : $"Assigned to {task.AssignedToName}");
        if (ownershipParts.Count > 0)
        {
            var ownership = new Label { Text = string.Join(" · ", ownershipParts), FontSize = 12 };
            ownership.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
            content.Children.Add(ownership);
        }

        if (task.DueDate is { } due)
        {
            var dueLabel = new Label
            {
                Text = $"Due {due.ToLocalTime().ToString("ddd, MMM d \u00B7 h:mm tt", CultureInfo.CurrentCulture)}",
                FontSize = 12
            };
            dueLabel.SetDynamicResource(Label.TextColorProperty, "TextMuted");
            content.Children.Add(dueLabel);
        }

        var actions = new FlexLayout { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, AlignItems = FlexAlignItems.Center };
        var availableActions = ActionsFor(task.Status, task.RewardStars)
            .Where(action => action.action is "assign" or "approve"
                ? _canManageHouseholdTasks
                : _currentMemberId.HasValue && task.AssignedToMemberId == _currentMemberId)
            .Take(2);
        foreach (var (action, label, primary) in availableActions)
            actions.Children.Add(MakeActionButton(task, action, label, primary));
        if (_showHistory)
        {
            var historyButton = new Button { Text = "View activity", FontSize = 13, HeightRequest = 44 };
            historyButton.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
            historyButton.Clicked += async (_, _) => await ShowHistoryAsync(task.Id, task.Title);
            actions.Children.Add(historyButton);
        }
        else
        {
            actions.Children.Add(MakeMoreButton(task));
        }
        content.Children.Add(actions);

        var card = Ui.ListCard(content, isInProgress ? "info" : "muted", accent: isInProgress);
        if (card is Border border && isInProgress)
            border.SetDynamicResource(VisualElement.BackgroundColorProperty, "BgGlow");
        _items.Children.Add(card);
    }

    private void AddRecurrence(RecurrenceDto recurrence)
    {
        var title = new Label { Text = recurrence.Title, FontSize = 15, FontAttributes = FontAttributes.Bold };
        title.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var meta = new Label { Text = recurrence.Frequency ?? "Recurring", FontSize = 12 };
        meta.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        var card = Ui.ListCard(new VerticalStackLayout { Spacing = 4, Children = { title, meta } }, "muted");
        _recurrences.Children.Add(card);
    }

    private static string FormatTaskStatus(string status)
    {
        if (string.IsNullOrWhiteSpace(status)) return "UNKNOWN";
        var spaced = System.Text.RegularExpressions.Regex.Replace(status, "([a-z])([A-Z])", "$1 $2");
        return spaced.ToUpperInvariant();
    }

    private static Border CreateTaskChip(string text, string backgroundResource, string foregroundResource)
    {
        var label = new Label
        {
            Text = text,
            FontSize = 10,
            FontAttributes = FontAttributes.Bold,
            VerticalTextAlignment = TextAlignment.Center
        };
        label.SetDynamicResource(Label.TextColorProperty, foregroundResource);
        var chip = new Border
        {
            Padding = new Thickness(9, 5),
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            Content = label,
            Margin = new Thickness(0, 0, 4, 0)
        };
        chip.SetDynamicResource(VisualElement.BackgroundColorProperty, backgroundResource);
        return chip;
    }

    private static string NormalizeTaskStatus(string? status) =>
        System.Text.RegularExpressions.Regex.Replace(status?.Trim() ?? string.Empty, @"[\s_-]+", string.Empty);

    private static (string action, string label, bool primary)[] ActionsFor(string status, long rewardStars) =>
        NormalizeTaskStatus(status) switch
        {
            // Older/unassigned tasks stay in Created until an adult assigns them.
            "Created" => new[] { ("assign", "Assign Task", true) },
            "Assigned" or "Reassigned" => new[] { ("accept", "Accept Task", true), ("decline", "Decline", false) },
            "Accepted" when rewardStars > 0 => new[] { ("start", "Start Chore", true) },
            "Accepted" => new[] { ("start", "Start Task", true), ("complete", "Complete", false) },
            "InProgress" when rewardStars > 0 => new[] { ("submit", "Submit for approval", true), ("pause", "Pause", false) },
            "InProgress" => new[] { ("complete", "Complete Task", true), ("pause", "Pause", false) },
            "Paused" => new[] { ("resume", "Resume", true) },
            "Deferred" => new[] { ("start", "Start Task", true) },
            "AwaitingApproval" => new[] { ("approve", "Approve reward", true) },
            _ => Array.Empty<(string, string, bool)>()
        };

    private Button MakeActionButton(FamilyTaskDto task, string action, string label, bool primary)
    {
        var button = new Button
        {
            Text = label,
            FontSize = 13,
            HeightRequest = 36,
            Padding = new Thickness(14, 0),
            CornerRadius = 18
        };
        if (primary)
        {
            button.SetDynamicResource(Button.BackgroundColorProperty, "AccentPrimary");
            button.SetDynamicResource(Button.TextColorProperty, "TextOnAccent");
        }
        else
        {
            button.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        }
        button.Clicked += async (_, _) =>
        {
            if (action == "assign")
                await AssignTaskAsync(task);
            else
                await ExecuteAsync(task, action);
        };
        return button;
    }

    private Button MakeMoreButton(FamilyTaskDto task)
    {
        var button = new Button
        {
            Text = "More",
            FontSize = 13,
            HeightRequest = 36,
            Padding = new Thickness(12, 0)
        };
        button.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        button.Clicked += async (_, _) =>
        {
            var options = _canManageHouseholdTasks
                ? new[] { "History", "Cancel task", "Delete task" }
                : new[] { "History" };
            var pick = await DisplayActionSheet("Task activity", "Close", null, options);
            if (pick == "History") await ShowHistoryAsync(task.Id, task.Title);
            else if (pick == "Cancel task" && _canManageHouseholdTasks) await ExecuteAsync(task, "cancel");
            else if (pick == "Delete task" && _canManageHouseholdTasks) await DeleteTaskAsync(task);
        };
        return button;
    }

    private async Task AssignTaskAsync(FamilyTaskDto task)
    {
        try
        {
            var family = await _family.GetFamilyAsync();
            var members = family.Members
                .Where(member => member.IsActive)
                .OrderBy(member => member.DisplayName)
                .ToList();

            if (members.Count == 0)
            {
                await DisplayAlert("Assign task", "There are no active household members to assign this task to.", "OK");
                return;
            }

            var choices = members.Select(member => member.DisplayName).ToArray();
            var selected = await DisplayActionSheet("Assign task to", "Cancel", null, choices);
            var memberIndex = Array.IndexOf(choices, selected);
            if (memberIndex < 0)
                return;

            DateTime? dueDate = task.DueDate;
            if (!dueDate.HasValue)
            {
                var selectedDate = await PickTaskDueDateAsync(DateTime.Today.AddDays(1), isRequired: true);
                if (!selectedDate.HasValue)
                    return;

                dueDate = selectedDate.Value;
                await _tasks.UpdateDetailsAsync(task.Id, new UpdateTaskDetailsBody(DueDate: dueDate));
            }

            var assignee = members[memberIndex];
            await _tasks.AssignAsync(task.Id, assignee.Id);
            _status.Text = $"Task assigned to {assignee.DisplayName}.";
            await LoadAsync();
        }
        catch (FamilyApiException ex)
        {
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _status.Text = copied
                ? $"{UserErrorMessage.From(ex)} (full error details copied to clipboard)"
                : $"{UserErrorMessage.From(ex)} (clipboard copy failed; please retry)";
        }
        catch (Exception ex)
        {
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _copyErrorButton.IsVisible = true;
            await DisplayAlert("Assignment failed", copied
                ? $"{UserErrorMessage.From(ex)}\n\nFull error details copied to clipboard."
                : $"{UserErrorMessage.From(ex)}\n\nClipboard copy failed. Use Copy error details on the page to retry.", "OK");
        }
    }

    private async Task ExecuteAsync(FamilyTaskDto task, string action)
    {
        try
        {
            var updatedTask = action switch
            {
                "accept" => await _tasks.RunActionAsync(task.Id, "accept"),
                "submit" => await _tasks.SubmitForApprovalAsync(task.Id),
                "approve" => await _tasks.ApproveRewardAsync(task.Id),
                "decline" => await _tasks.DeclineAsync(task.Id),
                "start" => await _tasks.RunActionAsync(task.Id, "start"),
                "complete" => await _tasks.RunActionAsync(task.Id, "complete"),
                "pause" => await _tasks.RunActionAsync(task.Id, "pause"),
                "resume" => await _tasks.RunActionAsync(task.Id, "resume"),
                "cancel" => await _tasks.CancelAsync(task.Id),
                "defer" => await _tasks.DeferAsync(task.Id),
                "skip" => await _tasks.SkipAsync(task.Id),
                _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unsupported task action.")
            };

            var expectedStatus = action switch
            {
                "accept" => "Accepted",
                "decline" => "Declined",
                "start" or "resume" => "InProgress",
                "complete" or "approve" => "Completed",
                "submit" => "AwaitingApproval",
                "pause" => "Paused",
                "cancel" => "Cancelled",
                "defer" => "Deferred",
                "skip" => "Skipped",
                _ => null
            };
            if (expectedStatus is not null &&
                !string.Equals(updatedTask.Status, expectedStatus, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"The server returned task status '{updatedTask.Status}' after '{action}'; expected '{expectedStatus}'.");
            }

            _status.Text = $"Task updated · {updatedTask.Status}.";
            _pulseRefresh.RequestRefresh();
            await LoadAsync();
        }
        catch (Exception ex)
        {
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _copyErrorButton.IsVisible = true;
            await DisplayAlert("Task action failed", copied
                ? $"{UserErrorMessage.From(ex)}\n\nFull error details copied to clipboard."
                : $"{UserErrorMessage.From(ex)}\n\nClipboard copy failed. Use Copy error details on the page to retry.", "OK");
        }
    }

    private async Task DeleteTaskAsync(FamilyTaskDto task)
    {
        var confirm = await DisplayAlert(
            "Delete task?",
            "This removes the task from family task lists. Any linked calendar event will also be hidden.",
            "Delete",
            "Keep task");
        if (!confirm) return;

        try
        {
            await _tasks.DeleteAsync(task.Id);
            _pulseRefresh.RequestRefresh();
            _status.Text = "Task deleted.";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _copyErrorButton.IsVisible = true;
            await DisplayAlert("Could not delete task", copied
                ? $"{UserErrorMessage.From(ex)}\n\nFull error details copied to clipboard."
                : $"{UserErrorMessage.From(ex)}\n\nClipboard copy failed. Use Copy error details to retry.", "OK");
        }
    }

    private async Task ShowHistoryAsync(Guid taskId, string title)
    {
        try
        {
            var history = await _tasks.GetHistoryAsync(taskId);
            var lines = history.Select(h => $"{h.TimestampUtc.ToLocalTime():g} · {h.ActorName}: {h.Detail}").ToArray();
            await DisplayAlert(title, lines.Length == 0 ? "No history yet." : string.Join("\n", lines.Take(12)), "OK");
        }
        catch (Exception ex)
        {
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _copyErrorButton.IsVisible = true;
            await DisplayAlert("History", copied
                ? $"{UserErrorMessage.From(ex)}\n\nFull error details copied to clipboard."
                : $"{UserErrorMessage.From(ex)}\n\nClipboard copy failed. Use Copy error details on the page to retry.", "OK");
        }
    }
    private async Task<bool> CopyApiErrorToClipboardAsync(Exception exception)
    {
        _lastErrorDetails = exception.ToString();
        _copyErrorButton.IsVisible = true;
        return await ErrorClipboard.TryCopyTextAsync(_lastErrorDetails);
    }


}
