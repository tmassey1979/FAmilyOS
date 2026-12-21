using FamilyOS.Maui.Services;
using FamilyOS.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;

namespace FamilyOS.Maui.Pages;

/// <summary>
/// First-class youth destination. The signed-in member's server-authoritative
/// household role selects a deliberately different Child, Teen, or guardian view.
/// </summary>
public sealed class YouthExperiencePage : ContentPage
{
    private readonly FamilyApiClient _familyApi;
    private readonly TasksApiClient _tasksApi;
    private readonly FinanceApiClient _financeApi;
    private readonly RequestsApiClient _requestsApi;
    private readonly MealsApiClient _mealsApi;
    private readonly VerticalStackLayout _content = new() { Spacing = 16, Padding = new Thickness(16, 16, 16, 24), HorizontalOptions = LayoutOptions.Fill };
    private bool _loading;

    public YouthExperiencePage(
        FamilyApiClient familyApi,
        TasksApiClient tasksApi,
        FinanceApiClient financeApi,
        RequestsApiClient requestsApi,
        MealsApiClient mealsApi)
    {
        _familyApi = familyApi;
        _tasksApi = tasksApi;
        _financeApi = financeApi;
        _requestsApi = requestsApi;
        _mealsApi = mealsApi;
        Title = "My Space";
        Content = new RefreshView
        {
            HorizontalOptions = LayoutOptions.Fill,
            Content = new ScrollView { Content = _content, Orientation = ScrollOrientation.Vertical, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill },
            Command = new Command(async () => await LoadAsync())
        };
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
        _content.Children.Clear();
        _content.Children.Add(Caption("YOUR FAMILY SPACE"));
        _content.Children.Add(Heading("Getting your space ready…"));
        try
        {
            var family = await _familyApi.GetMyFamilyAsync();
            var current = family.Members.FirstOrDefault(member => member.Id == family.CurrentMemberId);
            if (current is null)
            {
                ShowError("Your family profile could not be found.");
                return;
            }

            switch (current.Role.Trim().ToLowerInvariant())
            {
                case "child":
                    if (string.Equals(current.ExperienceBand, "Toddler", StringComparison.OrdinalIgnoreCase))
                        await BuildToddlerExperienceAsync(current.DisplayName, current.Id);
                    else
                        await BuildChildExperienceAsync(current.DisplayName, current.Id);
                    break;
                case "teen":
                    await BuildTeenExperienceAsync(current.DisplayName, current.Id);
                    break;
                default:
                    BuildGuardianExperience(family.Members.Where(member =>
                        member.IsActive && (member.Role.Equals("Child", StringComparison.OrdinalIgnoreCase)
                            || member.Role.Equals("Teen", StringComparison.OrdinalIgnoreCase))).ToList());
                    break;
            }
        }
        catch (FamilyApiException ex)
        {
            ShowError(UserErrorMessage.From(ex));
        }
        catch
        {
            ShowError("FamilyOS could not load this space. Pull down to try again.");
        }
        finally
        {
            _loading = false;
        }
    }

    private async Task BuildToddlerExperienceAsync(string displayName, Guid currentMemberId)
    {
        _content.Children.Clear();
        _content.Children.Add(Caption("MY SPACE · LITTLE EXPLORER"));
        _content.Children.Add(Heading($"Hi, {FirstName(displayName)}!"));
        _content.Children.Add(Body("Big pictures, little steps. Your grown-up helps choose what comes next."));

        var results = await LoadPersonalDataAsync();
        PottyChartDto? pottyChart = null;
        try { pottyChart = await _familyApi.GetPottyChartAsync(currentMemberId); }
        catch (Exception ex) when (ex is not OperationCanceledException) { /* Keep the rest of the toddler home usable. */ }
        var choresUnavailable = IsSectionUnavailable(results, "Chores");
        var openTasks = results.Tasks.Count(task => !IsFinished(task.Status));
        _content.Children.Add(ChildHeroCard("TODAY", choresUnavailable
            ? "Let’s try again together."
            : openTasks == 0 ? "All done for now!" : $"You have {openTasks} little steps.",
            "You can do one thing at a time."));

        AddToddlerPottyChart(pottyChart, currentMemberId);
        _content.Children.Add(Section("MY ROUTINES"));
        var routines = results.Tasks
            .Where(task => task.IsRecurring && !IsFinished(task.Status))
            .OrderBy(task => task.DueDate ?? DateTime.MaxValue)
            .Take(6)
            .ToList();
        if (routines.Count == 0)
            _content.Children.Add(EmptyCard("Your grown-up can add picture routines like brushing teeth, bedtime, or potty time."));
        else
            foreach (var routine in routines)
                AddToddlerRoutineCard(routine);

        _content.Children.Add(Section("MY CHORES"));
        AddTaskPreview(results.Tasks, currentMemberId, childFriendly: true, dataUnavailable: choresUnavailable, excludeRecurring: true);
        AddPrimaryButton("See my picture chores", async () => await Shell.Current.GoToAsync(nameof(TasksPage)));

        _content.Children.Add(Section("ASK MY FAMILY"));
        var askCard = new FoCard
        {
            MinimumHeightRequest = 76,
            Content = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
                ColumnSpacing = 12,
                Children =
                {
                    new Label { Text = "🙋", FontSize = 34, VerticalTextAlignment = TextAlignment.Center },
                    new VerticalStackLayout
                    {
                        VerticalOptions = LayoutOptions.Center,
                        Children = { HeadingSmall("I need help"), Body("Ask your grown-up to help with a request.") }
                    }
                }
            }
        };
        _content.Children.Add(askCard);

        _content.Children.Add(Section("MY FAMILY"));
        AddYouthAction(_content, "⚙", "Grown-up settings", "Your grown-up can change your routines", nameof(SettingsPage));
        AddLoadWarnings(results);
    }

    private void AddToddlerPottyChart(PottyChartDto? chart, Guid memberId)
    {
        _content.Children.Add(Section("MY POTTY CHART"));
        _content.Children.Add(Body("Every try counts. You never lose stars or points for learning."));
        if (chart is null)
        {
            _content.Children.Add(EmptyCard("Your potty chart is ready when your grown-up can connect."));
            return;
        }

        var summary = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8
        };
        summary.Add(MetricCard("TRIES THIS WEEK", chart.TriesThisWeek.ToString(), "You gave it a try"), 0, 0);
        summary.Add(MetricCard("POTTY WINS", chart.UsedPottyThisWeek.ToString(), "Celebrate each one"), 1, 0);
        _content.Children.Add(summary);

        var actions = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8
        };
        var tried = new Button { Text = "⭐\nI tried!", HeightRequest = 72, FontSize = 16, CornerRadius = 16 };
        tried.SetDynamicResource(Button.BackgroundColorProperty, "BgSurface");
        tried.SetDynamicResource(Button.TextColorProperty, "TextPrimary");
        SemanticProperties.SetDescription(tried, "Record a potty try. Every try counts.");
        tried.Clicked += async (_, _) => await RecordToddlerPottyAttemptAsync(memberId, "Tried");
        var used = new Button { Text = "🎉\nI used the potty!", HeightRequest = 72, FontSize = 15, CornerRadius = 16 };
        used.SetDynamicResource(Button.BackgroundColorProperty, "BgSurface");
        used.SetDynamicResource(Button.TextColorProperty, "TextPrimary");
        SemanticProperties.SetDescription(used, "Celebrate using the potty.");
        used.Clicked += async (_, _) => await RecordToddlerPottyAttemptAsync(memberId, "UsedPotty");
        actions.Add(tried, 0, 0);
        actions.Add(used, 1, 0);
        _content.Children.Add(actions);

        var recent = chart.Days.TakeLast(7).Where(day => day.Tries > 0 || day.UsedPotty > 0).ToList();
        if (recent.Count > 0)
        {
            var rows = new VerticalStackLayout { Spacing = 4 };
            foreach (var day in recent)
                rows.Children.Add(Caption($"{day.Date:ddd}: {day.Tries} tries · {day.UsedPotty} potty wins"));
            _content.Children.Add(new FoCard { Content = rows });
        }
    }

    private async Task RecordToddlerPottyAttemptAsync(Guid memberId, string kind)
    {
        try
        {
            await _familyApi.RecordPottyAttemptAsync(kind, memberId);
            await LoadAsync();
        }
        catch (FamilyApiException ex)
        {
            await DisplayAlert("Potty chart", UserErrorMessage.From(ex), "Okay");
        }
        catch (Exception)
        {
            await DisplayAlert("Potty chart", "That try could not be saved. Please ask your grown-up to help.", "Okay");
        }
    }

    private void AddToddlerRoutineCard(FamilyTaskDto routine)
    {
        var title = routine.Title;
        var picture = GetToddlerRoutinePicture(routine.Category, title);
        var status = routine.Status switch
        {
            "InProgress" or "Started" => "You’re doing it!",
            "AwaitingApproval" => "Your grown-up will check",
            "Completed" => "All done!",
            _ => "Ready when you are"
        };
        var subtitle = string.IsNullOrWhiteSpace(routine.RecurrenceFrequency)
            ? status
            : $"{routine.RecurrenceFrequency} · {status}";
        var details = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 12,
            HorizontalOptions = LayoutOptions.Fill,
            Children =
            {
                new Label { Text = picture, FontSize = 38, VerticalTextAlignment = TextAlignment.Center },
                new VerticalStackLayout
                {
                    Spacing = 5,
                    VerticalOptions = LayoutOptions.Center,
                    Children = { HeadingSmall(title), Caption(subtitle) }
                }
            }
        };
        var cardContent = new VerticalStackLayout { Spacing = 10, Children = { details } };
        var action = GetToddlerRoutineAction(routine);
        if (action is not null)
        {
            var button = new Button
            {
                Text = action.Value.Label,
                FontSize = 15,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 48,
                CornerRadius = 16,
                HorizontalOptions = LayoutOptions.Fill
            };
            button.SetDynamicResource(Button.BackgroundColorProperty, "AccentPrimary");
            button.SetDynamicResource(Button.TextColorProperty, "TextOnAccent");
            button.Clicked += async (_, _) => await RunToddlerRoutineActionAsync(routine, action.Value.Action, button);
            cardContent.Children.Add(button);
        }

        var card = new FoCard { MinimumHeightRequest = 88, Content = cardContent };
        SemanticProperties.SetDescription(card, $"{title}. {subtitle}. Ask your grown-up if you need help.");
        _content.Children.Add(card);
    }

    private static (string Action, string Label)? GetToddlerRoutineAction(FamilyTaskDto task)
    {
        var status = task.Status?.Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal);
        return status switch
        {
            "Assigned" or "Reassigned" => ("accept", "✓  I can do this"),
            "Accepted" or "Deferred" => ("start", "▶  Let's start"),
            "InProgress" when task.RewardStars > 0 => ("submit", "🎉  I finished"),
            "InProgress" => ("complete", "🎉  I finished"),
            "Paused" => ("resume", "▶  Keep going"),
            _ => null
        };
    }

    private async Task RunToddlerRoutineActionAsync(FamilyTaskDto task, string action, Button button)
    {
        button.IsEnabled = false;
        button.Text = "Saving…";
        try
        {
            if (action == "submit")
                await _tasksApi.SubmitForApprovalAsync(task.Id);
            else
                await _tasksApi.RunActionAsync(task.Id, action);
            await LoadAsync();
        }
        catch (FamilyApiException ex)
        {
            button.IsEnabled = true;
            button.Text = "Try again";
            await DisplayAlert("Routine", UserErrorMessage.From(ex), "Okay");
        }
        catch (Exception)
        {
            button.IsEnabled = true;
            button.Text = "Try again";
            await DisplayAlert("Routine", "That step could not be saved. Ask your grown-up to help.", "Okay");
        }
    }

    private static string GetToddlerRoutinePicture(string? category, string title)
    {
        var value = $"{category} {title}".ToLowerInvariant();
        if (value.Contains("tooth") || value.Contains("brush") || value.Contains("hygiene")) return "🪥";
        if (value.Contains("bed") || value.Contains("sleep") || value.Contains("night")) return "🌙";
        if (value.Contains("potty") || value.Contains("toilet") || value.Contains("bathroom")) return "🚽";
        if (value.Contains("wash") || value.Contains("bath")) return "🫧";
        if (value.Contains("dress") || value.Contains("clothes")) return "👕";
        if (value.Contains("meal") || value.Contains("eat") || value.Contains("food")) return "🍎";
        return "⭐";
    }

    private async Task BuildChildExperienceAsync(string displayName, Guid currentMemberId)
    {
        _content.Children.Clear();
        _content.Children.Add(Caption("MY SPACE · CHILD"));
        _content.Children.Add(Heading($"Hey, {FirstName(displayName)}!"));
        _content.Children.Add(Body("Your own place to see what’s next, earn, save, and ask your family."));

        var results = await LoadPersonalDataAsync();
        var choresUnavailable = IsSectionUnavailable(results, "Chores");
        var allowanceUnavailable = IsSectionUnavailable(results, "Allowance");
        var taskCount = results.Tasks.Count(task => !IsFinished(task.Status));
        var personalEnvelopes = results.Envelopes.Where(envelope => envelope.OwnerMemberId == currentMemberId).ToList();
        _content.Children.Add(ChildHeroCard("YOUR DAY", choresUnavailable
            ? "Your chores couldn’t load just now."
            : taskCount == 0
                ? "You’re all caught up!"
                : $"You have {taskCount} chore{(taskCount == 1 ? "" : "s")} to work on.", "Let’s do one thing at a time."));
        _content.Children.Add(Section("WHAT I CAN DO"));

        AddChildAction("chores", "My chores", "See what I need to do", nameof(TasksPage));
        AddChildAction("requests", "My requests", "Ask for something", nameof(RequestsPage));

        _content.Children.Add(Section("MY CHORES"));
        AddTaskPreview(results.Tasks, currentMemberId, childFriendly: true, dataUnavailable: choresUnavailable);
        _content.Children.Add(Section("MY MONEY"));
        AddChildAction("money", "Open my money", "See what I have earned and saved", nameof(MyMoneyPage));
        if (allowanceUnavailable)
            _content.Children.Add(EmptyCard("Your money information couldn’t be loaded. Pull down to retry."));
        else if (personalEnvelopes.Count == 0)
            _content.Children.Add(EmptyCard("Your personal money space is ready for your family to set up."));
        else
            AddEnvelopePreview(personalEnvelopes.Take(3).ToList(), "🪙");
        _content.Children.Add(Section("MEALS I WANT"));
        AddMealPreview(results.Meals, IsSectionUnavailable(results, "Meal ideas"), childFriendly: true);
        _content.Children.Add(Section("MY REQUESTS"));
        AddRequestPreview(results.Requests, IsSectionUnavailable(results, "Requests"), childFriendly: true);
        _content.Children.Add(Section("MORE"));
        AddYouthAction(_content, "📅", "My week", "See what’s coming up", nameof(CalendarPage));
        AddYouthAction(_content, "☰", "Settings", "Manage my preferences", nameof(SettingsPage));
        AddLoadWarnings(results);
    }

    private async Task BuildTeenExperienceAsync(string displayName, Guid currentMemberId)
    {
        _content.Children.Clear();
        _content.Children.Add(Caption("MY SPACE · TEEN"));
        _content.Children.Add(Heading($"Good to see you, {FirstName(displayName)}."));
        _content.Children.Add(Body("Your responsibilities, money, plans, and requests—organized in one place."));

        var results = await LoadPersonalDataAsync();
        var choresUnavailable = IsSectionUnavailable(results, "Chores");
        var allowanceUnavailable = IsSectionUnavailable(results, "Allowance");
        var openTasks = results.Tasks.Count(task => !IsFinished(task.Status));
        var pendingRequests = results.Requests.Count(request => !IsFinishedRequest(request.Status));
        var personalEnvelopes = results.Envelopes.Where(envelope => envelope.OwnerMemberId == currentMemberId).ToList();
        var balanceCurrencies = personalEnvelopes.Select(envelope => envelope.Currency).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var totalBalanceSummary = personalEnvelopes.Count == 0 ? "No personal envelopes" : balanceCurrencies.Count == 1
            ? FormatMoney(personalEnvelopes.Sum(envelope => envelope.BalanceMinor / 100m), balanceCurrencies[0])
            : $"{personalEnvelopes.Count} personal envelopes";

        var summary = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 10
        };
        summary.Add(MetricCard("AVAILABLE", allowanceUnavailable ? "Unavailable" : totalBalanceSummary, allowanceUnavailable ? "Money data couldn’t load" : "Across my envelopes"), 0, 0);
        summary.Add(MetricCard("RESPONSIBILITIES", choresUnavailable ? "Unavailable" : openTasks.ToString(), choresUnavailable ? "Task data couldn’t load" : "Still to complete"), 1, 0);
        _content.Children.Add(summary);
        _content.Children.Add(Section("MY DASHBOARD"));
        var actions = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            ColumnSpacing = 12,
            RowSpacing = 12
        };
        AddYouthAction(actions, "✓", "Responsibilities", "Tasks and commitments", nameof(TasksPage), 0, 0);
        AddYouthAction(actions, "↗", "Requests", $"{pendingRequests} awaiting a decision or update", nameof(RequestsPage), 1, 0);
        AddYouthAction(actions, "▦", "Calendar", "Plan the week ahead", nameof(CalendarPage), 0, 1);
        _content.Children.Add(actions);
        _content.Children.Add(Section("MORE"));
        AddYouthAction(_content, "🪙", "My money", "Balances and activity", nameof(MyMoneyPage));
        AddYouthAction(_content, "◷", "Meal planning", "Share ideas and take part in the plan", nameof(MealsPage));
        AddYouthAction(_content, "☰", "Settings", "Manage my preferences", nameof(SettingsPage));

        _content.Children.Add(Section("UP NEXT"));
        AddTaskPreview(results.Tasks, currentMemberId, childFriendly: false, dataUnavailable: choresUnavailable);
        _content.Children.Add(Section("MY ENVELOPES"));
        if (allowanceUnavailable)
            _content.Children.Add(EmptyCard("Your money information couldn’t be loaded. Pull down to retry."));
        else if (personalEnvelopes.Count == 0)
            _content.Children.Add(EmptyCard("No personal envelopes are available yet. Ask a family adult to help set up your budget."));
        else
            AddEnvelopePreview(personalEnvelopes.Take(5).ToList(), "▣");
        _content.Children.Add(Section("MEAL PLANNING"));
        AddMealPreview(results.Meals, IsSectionUnavailable(results, "Meal ideas"));
        _content.Children.Add(Section("REQUEST ACTIVITY"));
        AddRequestPreview(results.Requests, IsSectionUnavailable(results, "Requests"));
        AddLoadWarnings(results);
    }

    private void BuildGuardianExperience(IReadOnlyList<FamilyMemberDto> youthMembers)
    {
        _content.Children.Clear();
        _content.Children.Add(Caption("FAMILY · CHILD & TEEN"));
        _content.Children.Add(Heading("Growing up, together."));
        _content.Children.Add(Body("Child and Teen spaces are designed around each member’s age and independence. Members sign in with their own account to see their private, age-appropriate dashboard."));
        _content.Children.Add(Section("YOUNG FAMILY MEMBERS"));
        if (youthMembers.Count == 0)
        {
            _content.Children.Add(EmptyCard("Add a Child or Teen from Family → Create invite. Their My Space experience will appear here once they join."));
        }
        else
        {
            foreach (var member in youthMembers.OrderBy(member => member.Role).ThenBy(member => member.DisplayName))
            {
                var child = member.Role.Equals("Child", StringComparison.OrdinalIgnoreCase);
                _content.Children.Add(InfoCard(child ? "🌈" : "🚀", member.DisplayName,
                    child ? "Child experience" : "Teen experience",
                    child ? "Simple, visual, guided daily actions" : "Independent planning, budgeting and responsibilities"));
            }
        }

        _content.Children.Add(Section("PARENT CONTROLS"));
        _content.Children.Add(InfoCard("🧹", "Chores & responsibilities", "Set expectations", "Assign tasks and approve completion."));
        _content.Children.Add(InfoCard("💰", "Allowance & compensation", "Coming next", "Per-chore pay and fixed allowance rules are planned; compensation settings are not available yet."));
        _content.Children.Add(InfoCard("🛡", "Permissions & privacy", "Keep the right boundaries", "Manage roles, consent and access from Family and Settings."));
        AddPrimaryButton("Manage family members", async () => await Shell.Current.GoToAsync("//family"));
        AddSecondaryButton("Open chores", async () => await Shell.Current.GoToAsync(nameof(TasksPage)));
        AddSecondaryButton("Open family budget", async () => await Shell.Current.GoToAsync(nameof(BudgetPage)));
    }

    private async Task<PersonalData> LoadPersonalDataAsync()
    {
        var tasksTask = LoadSectionAsync(() => _tasksApi.GetMyTasksAsync(), "Chores");
        var envelopesTask = LoadSectionAsync(() => _financeApi.ListEnvelopesAsync(), "Allowance");
        var requestsTask = LoadSectionAsync(() => _requestsApi.GetMineAsync(), "Requests");
        var mealsTask = LoadSectionAsync(() => _mealsApi.GetNominationsAsync(CurrentWeekStartUtc()), "Meal ideas");
        await Task.WhenAll(tasksTask, envelopesTask, requestsTask, mealsTask);
        var warnings = new[] { tasksTask.Result.Error, envelopesTask.Result.Error, requestsTask.Result.Error, mealsTask.Result.Error }
            .Where(error => !string.IsNullOrWhiteSpace(error)).Select(error => error!).ToList();
        return new PersonalData(tasksTask.Result.Items, envelopesTask.Result.Items,
            requestsTask.Result.Items, mealsTask.Result.Items, warnings);
    }

    private static async Task<SectionLoad<T>> LoadSectionAsync<T>(Func<Task<List<T>>> load, string section)
    {
        try { return new SectionLoad<T>(await load(), null); }
        catch (FamilyApiException ex) { return new SectionLoad<T>([], $"{section}: {UserErrorMessage.From(ex)}"); }
        catch (HttpRequestException) { return new SectionLoad<T>([], $"{section}: couldn't reach FamilyOS. Check your connection."); }
        catch { return new SectionLoad<T>([], $"{section}: couldn't be loaded. Pull down to retry."); }
    }

    private static bool IsSectionUnavailable(PersonalData data, string section) =>
        data.Warnings.Any(warning => warning.StartsWith(section + ":", StringComparison.OrdinalIgnoreCase));

    private void AddLoadWarnings(PersonalData data)
    {
        if (data.Warnings.Count == 0) return;
        _content.Children.Add(EmptyCard("Some information is unavailable right now:\n" + string.Join("\n", data.Warnings)));
    }

    private void AddTaskPreview(IReadOnlyList<FamilyTaskDto> tasks, Guid currentMemberId, bool childFriendly, bool dataUnavailable = false, bool excludeRecurring = false)
    {
        if (dataUnavailable)
        {
            _content.Children.Add(EmptyCard("Chore information couldn’t be loaded. Pull down to retry."));
            return;
        }

        var active = tasks.Where(task => !IsFinished(task.Status) && (!excludeRecurring || !task.IsRecurring))
            .OrderBy(task => task.DueDate ?? DateTime.MaxValue).Take(4).ToList();
        if (active.Count == 0)
        {
            _content.Children.Add(EmptyCard(childFriendly ? "No chores waiting. Nice work!" : "No open responsibilities. You’re clear for now."));
            return;
        }

        foreach (var task in active)
        {
            var due = task.DueDate is null ? "No due date" : $"Due {task.DueDate.Value.ToLocalTime():ddd, MMM d}";
            var status = task.Status.Replace('_', ' ');
            var details = new VerticalStackLayout
            {
                Spacing = 3,
                Children = { HeadingSmall(task.Title), Body(status) }
            };
            var ownership = new List<string>();
            if (!string.IsNullOrWhiteSpace(task.CreatedByName))
                ownership.Add(task.CreatedByMemberId == currentMemberId ? "Created by you" : $"Created by {task.CreatedByName}");
            if (!string.IsNullOrWhiteSpace(task.AssignedToName))
                ownership.Add(task.AssignedToMemberId == currentMemberId ? "Assigned to you" : $"Assigned to {task.AssignedToName}");
            if (ownership.Count > 0)
                details.Children.Add(Caption(string.Join(" · ", ownership)));
            details.Children.Add(Caption(due));
            var cardContent = new VerticalStackLayout { Spacing = 9, Children = { details } };
            (string Label, string Action)? action = task.Status.ToLowerInvariant() switch
            {
                "created" or "assigned" or "reassigned" => ("Accept", "accept"),
                "accepted" or "deferred" => ("Start", "start"),
                "inprogress" => (childFriendly ? "I finished!" : "Complete", "complete"),
                "paused" => ("Resume", "resume"),
                _ => null
            };
            if (action is { } nextAction)
            {
                var button = new Button
                {
                    Text = nextAction.Label,
                    FontSize = childFriendly ? 16 : 15,
                    MinimumHeightRequest = 52,
                    HorizontalOptions = LayoutOptions.Start,
                    Padding = new Thickness(18, 0)
                };
                button.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
                button.Clicked += async (_, _) =>
                {
                    button.IsEnabled = false;
                    try
                    {
                        await _tasksApi.RunActionAsync(task.Id, nextAction.Action);
                        await LoadAsync();
                    }
                    catch (FamilyApiException ex)
                    {
                        await DisplayAlertAsync("Could not update chore", UserErrorMessage.From(ex), "OK");
                    }
                    catch
                    {
                        await DisplayAlertAsync("Could not update chore", "Try again in a moment.", "OK");
                    }
                    finally
                    {
                        button.IsEnabled = true;
                    }
                };
                cardContent.Children.Add(button);
            }
            cardContent.HorizontalOptions = LayoutOptions.Fill;
            var taskRow = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
                ColumnSpacing = 10,
                HorizontalOptions = LayoutOptions.Fill
            };
            taskRow.Add(new Label { Text = childFriendly ? "⭐" : "•", FontSize = childFriendly ? 25 : 22, VerticalTextAlignment = TextAlignment.Center }, 0, 0);
            taskRow.Add(cardContent, 1, 0);
            var card = new FoCard { Content = taskRow };
            _content.Children.Add(card);
        }
        AddSecondaryButton("See all responsibilities", async () => await Shell.Current.GoToAsync(nameof(TasksPage)));
    }

    private void AddEnvelopePreview(IReadOnlyList<BudgetEnvelopeDto> envelopes, string glyph)
    {
        foreach (var envelope in envelopes)
        {
            var card = new VerticalStackLayout { Spacing = 8 };
            card.Children.Add(InfoCard(glyph, envelope.Name,
                FormatMoney(envelope.BalanceMinor / 100m, envelope.Currency),
                envelope.Category ?? "Personal savings"));
            var activity = new Button
            {
                Text = "View money activity",
                FontSize = 14,
                MinimumHeightRequest = 52,
                HorizontalOptions = LayoutOptions.Start,
                Padding = new Thickness(16, 8)
            };
            activity.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
            activity.Clicked += async (_, _) =>
            {
                activity.IsEnabled = false;
                try
                {
                    var entries = await _financeApi.GetLedgerAsync(envelope.Id, take: 12);
                    var summary = entries.Count == 0
                        ? "No money activity yet."
                        : string.Join("\n", entries.Select(entry =>
                            $"{entry.OccurredAtUtc.ToLocalTime():MMM d} · {entry.Kind} · {FormatMoney(entry.AmountMinor / 100m, envelope.Currency)}{(string.IsNullOrWhiteSpace(entry.Memo) ? "" : $" · {entry.Memo}")}"));
                    await DisplayAlertAsync($"{envelope.Name} activity", summary, "Close");
                }
                catch (FamilyApiException ex)
                {
                    await DisplayAlertAsync("Activity unavailable", UserErrorMessage.From(ex), "OK");
                }
                catch
                {
                    await DisplayAlertAsync("Activity unavailable", "Try again when your connection is available.", "OK");
                }
                finally
                {
                    activity.IsEnabled = true;
                }
            };
            card.Children.Add(activity);
            _content.Children.Add(card);
        }
    }

    private void AddMealPreview(IReadOnlyList<MealNominationDto> nominations, bool dataUnavailable = false, bool childFriendly = false)
    {
        if (dataUnavailable)
        {
            _content.Children.Add(EmptyCard("Meal ideas couldn’t be loaded. Pull down to retry."));
            return;
        }

        var visible = nominations.OrderByDescending(item => item.VoteCount).Take(3).ToList();
        if (visible.Count == 0)
        {
            _content.Children.Add(EmptyCard("No family meal ideas yet. Open Meals to suggest something for the week."));
            return;
        }

        foreach (var nomination in visible)
        {
            var status = nomination.Status.Equals("Open", StringComparison.OrdinalIgnoreCase)
                ? childFriendly ? "You can vote for this meal" : $"{nomination.VoteCount} vote{(nomination.VoteCount == 1 ? "" : "s")} · voting open"
                : nomination.Status.Equals("Selected", StringComparison.OrdinalIgnoreCase)
                    ? "Added to this week's plan"
                    : childFriendly ? "Maybe another week" : "Not selected this week";
            _content.Children.Add(InfoCard("🍽", nomination.Title, status, nomination.Note ?? "Family meal idea"));
        }

        AddSecondaryButton("Open meal planning", async () => await Shell.Current.GoToAsync(nameof(MealsPage)));
    }

    private void AddRequestPreview(IReadOnlyList<FamilyRequestDto> requests, bool dataUnavailable = false, bool childFriendly = false)
    {
        if (dataUnavailable)
        {
            _content.Children.Add(EmptyCard("Your requests couldn’t be loaded. Pull down to retry."));
            return;
        }

        var latest = requests
            .Where(request => !IsFinishedRequest(request.Status))
            .OrderByDescending(request => request.CreatedAtUtc)
            .Take(3)
            .ToList();
        if (latest.Count == 0)
        {
            _content.Children.Add(EmptyCard("No active requests. When you ask your family for something, you can follow it here."));
            return;
        }

        foreach (var request in latest)
            _content.Children.Add(InfoCard("💡", request.Title,
                FormatYouthRequestStatus(request.Status, childFriendly),
                $"{request.Type} · {(childFriendly ? "You asked" : "Requested by you")}"));
    }

    private static string FormatYouthRequestStatus(string status, bool childFriendly) => status switch
    {
        "Draft" => childFriendly ? "Not sent yet" : "Draft",
        "Submitted" or "PendingApproval" or "UnderReview" => childFriendly ? "Waiting for your family" : "Waiting for review",
        "WaitingForInformation" => childFriendly ? "Your family has a question" : "Needs your answer",
        "ConditionallyApproved" => childFriendly ? "Approved with a few steps" : "Approved with conditions",
        "Approved" => "Approved",
        "Denied" => childFriendly ? "Not approved" : "Declined",
        "Completed" => "Done",
        "Cancelled" => "Cancelled",
        _ => status.Replace('_', ' ')
    };

    private void AddYouthAction(VerticalStackLayout host, string glyph, string title, string subtitle, string route)
    {
        var row = ActionCard(glyph, title, subtitle);
        if (!string.IsNullOrWhiteSpace(route))
        {
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await Shell.Current.GoToAsync(route);
            row.GestureRecognizers.Add(tap);
        }
        host.Children.Add(row);
    }

    private void AddYouthAction(Grid host, string glyph, string title, string subtitle, string route, int column, int rowIndex)
    {
        var card = ActionCard(glyph, title, subtitle, vertical: true);
        if (!string.IsNullOrWhiteSpace(route))
        {
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await Shell.Current.GoToAsync(route);
            card.GestureRecognizers.Add(tap);
        }
        host.Add(card, column, rowIndex);
    }

    private View ActionCard(string glyph, string title, string subtitle, bool vertical = false)
    {
        var icon = new Label { Text = glyph, FontSize = vertical ? 30 : 26, VerticalTextAlignment = TextAlignment.Center };
        icon.SetDynamicResource(Label.TextColorProperty, "AccentPrimary");
        var name = new Label { Text = title, FontSize = vertical ? 16 : 17, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap, HorizontalOptions = LayoutOptions.Fill };
        name.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var note = new Label { Text = subtitle, FontSize = 14, LineBreakMode = LineBreakMode.WordWrap, HorizontalOptions = LayoutOptions.Fill };
        note.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        View layout;
        if (vertical)
        {
            layout = new VerticalStackLayout { Spacing = 7, HorizontalOptions = LayoutOptions.Fill, Children = { icon, name, note } };
        }
        else
        {
            var details = new VerticalStackLayout { Spacing = 3, HorizontalOptions = LayoutOptions.Fill, Children = { name, note } };
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 10, HorizontalOptions = LayoutOptions.Fill };
            row.Add(icon, 0, 0);
            row.Add(details, 1, 0);
            layout = row;
        }
        var card = new FoCard
        {
            MinimumHeightRequest = vertical ? 124 : 76,
            Content = layout
        };
        SemanticProperties.SetDescription(card, $"{title}. {subtitle}");
        SemanticProperties.SetHint(card, "Double-tap to open");
        return card;
    }

    private View ChildHeroCard(string eyebrow, string title, string subtitle)
    {
        var details = new VerticalStackLayout
        {
            Spacing = 6,
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Fill,
            Children = { Caption(eyebrow), new Label { Text = title, FontSize = 22, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap, HorizontalOptions = LayoutOptions.Fill }, Body(subtitle) }
        };
        var content = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 10,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Center
        };
        content.Add(CreateChildMascot(), 0, 0);
        content.Add(details, 1, 0);
        return new FoCard { Tone = FoCardTone.Accent, Content = content };
    }

    private void AddChildAction(string kind, string title, string subtitle, string route)
    {
        var details = new VerticalStackLayout
        {
            Spacing = 4,
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Fill,
            Children = { HeadingSmall(title), Body(subtitle) }
        };
        var content = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 12,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Center
        };
        content.Add(CreateChildCategoryIllustration(kind), 0, 0);
        content.Add(details, 1, 0);
        var card = new FoCard { MinimumHeightRequest = 92, Content = content };
        SemanticProperties.SetDescription(card, $"{title}. {subtitle}");
        if (!string.IsNullOrWhiteSpace(route))
        {
            SemanticProperties.SetHint(card, "Double-tap to open");
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await Shell.Current.GoToAsync(route);
            card.GestureRecognizers.Add(tap);
        }
        _content.Children.Add(card);
    }

    private static View CreateChildMascot()
    {
        // A rounded, layered baby-dragon illustration keeps the Child space warm and playful.
        // Build it from theme-aware MAUI shapes so it stays crisp at every display scale.
        Border Part(double width, double height, double radius, string colorKey, double rotation = 0)
        {
            var part = new Border
            {
                WidthRequest = width,
                HeightRequest = height,
                Rotation = rotation,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(radius) },
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center
            };
            part.SetDynamicResource(VisualElement.BackgroundColorProperty, colorKey);
            return part;
        }

        var art = new Grid { WidthRequest = 92, HeightRequest = 92, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        var leftWing = Part(28, 36, 15, "AccentSkySoft", -28);
        leftWing.HorizontalOptions = LayoutOptions.Start;
        leftWing.Margin = new Thickness(2, 28, 0, 0);
        var rightWing = Part(28, 36, 15, "AccentSkySoft", 28);
        rightWing.HorizontalOptions = LayoutOptions.End;
        rightWing.Margin = new Thickness(0, 28, 2, 0);
        var tail = Part(27, 14, 7, "AccentSecondary", 24);
        tail.HorizontalOptions = LayoutOptions.Start;
        tail.VerticalOptions = LayoutOptions.End;
        tail.Margin = new Thickness(7, 0, 0, 17);
        var body = Part(42, 43, 21, "AccentSecondary");
        body.VerticalOptions = LayoutOptions.End;
        body.Margin = new Thickness(0, 0, 0, 3);
        var belly = Part(24, 29, 12, "AccentSunshineSoft");
        belly.VerticalOptions = LayoutOptions.End;
        belly.Margin = new Thickness(0, 0, 0, 8);
        var leftHorn = Part(10, 17, 5, "HeroAccent", -18);
        leftHorn.HorizontalOptions = LayoutOptions.Start;
        leftHorn.VerticalOptions = LayoutOptions.Start;
        leftHorn.Margin = new Thickness(18, 3, 0, 0);
        var rightHorn = Part(10, 17, 5, "HeroAccent", 18);
        rightHorn.HorizontalOptions = LayoutOptions.End;
        rightHorn.VerticalOptions = LayoutOptions.Start;
        rightHorn.Margin = new Thickness(0, 3, 18, 0);

        var face = new Grid
        {
            Padding = new Thickness(10, 13, 10, 1),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) },
            ColumnSpacing = 9,
            RowSpacing = 0
        };
        var leftEye = Part(16, 20, 8, "BgSurface");
        leftEye.Content = Part(7, 11, 4, "TextPrimary");
        var rightEye = Part(16, 20, 8, "BgSurface");
        rightEye.Content = Part(7, 11, 4, "TextPrimary");
        face.Add(leftEye, 0, 0);
        face.Add(rightEye, 1, 0);
        var smile = new Label { Text = "⌣", FontSize = 19, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center, HeightRequest = 18 };
        smile.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        face.Add(smile, 0, 1);
        Grid.SetColumnSpan(smile, 2);

        var head = Part(62, 57, 28, "AccentSecondary");
        head.Content = face;
        head.Margin = new Thickness(0, 13, 0, 0);
        art.Children.Add(leftWing);
        art.Children.Add(rightWing);
        art.Children.Add(tail);
        art.Children.Add(body);
        art.Children.Add(belly);
        art.Children.Add(leftHorn);
        art.Children.Add(rightHorn);
        art.Children.Add(head);
        SemanticProperties.SetDescription(art, "A cheerful baby dragon helper with big friendly eyes, little wings and a smiling face.");
        return art;
    }

    private static View CreateChildCategoryIllustration(string kind)
    {
        var art = new Grid { WidthRequest = 68, HeightRequest = 68 };
        var tile = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(20) },
            Content = art
        };
        tile.SetDynamicResource(VisualElement.BackgroundColorProperty, kind switch
        {
            "chores" => "AccentPrimarySoft",
            "money" => "AccentSunshineSoft",
            _ => "AccentSkySoft"
        });

        switch (kind)
        {
            case "chores":
                var handle = new BoxView { WidthRequest = 6, HeightRequest = 39, Rotation = 28, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
                handle.SetDynamicResource(VisualElement.BackgroundColorProperty, "AccentPrimary");
                var brush = new BoxView { WidthRequest = 25, HeightRequest = 9, Rotation = 28, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.End, Margin = new Thickness(0, 0, 0, 13) };
                brush.SetDynamicResource(VisualElement.BackgroundColorProperty, "AccentSecondary");
                art.Children.Add(handle);
                art.Children.Add(brush);
                break;
            case "money":
                var coinBack = new Border
                {
                    WidthRequest = 42,
                    HeightRequest = 42,
                    HorizontalOptions = LayoutOptions.Center,
                    VerticalOptions = LayoutOptions.Center,
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(21) }
                };
                coinBack.SetDynamicResource(VisualElement.BackgroundColorProperty, "AccentSunshineSoft");
                var coinMark = new Label { Text = "$", FontSize = 22, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
                coinMark.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
                art.Children.Add(coinBack);
                art.Children.Add(coinMark);
                break;
            default:
                var bubble = new Border
                {
                    WidthRequest = 42,
                    HeightRequest = 34,
                    StrokeThickness = 2,
                    StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(12) },
                    HorizontalOptions = LayoutOptions.Center,
                    VerticalOptions = LayoutOptions.Center,
                    Content = new Label { Text = "?", FontSize = 24, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center }
                };
                bubble.SetDynamicResource(VisualElement.BackgroundColorProperty, "BgSurface");
                ((Label)bubble.Content).SetDynamicResource(Label.TextColorProperty, "AccentPrimary");
                art.Children.Add(bubble);
                break;
        }
        return tile;
    }

    private View MetricCard(string label, string value, string detail)
    {
        var content = new VerticalStackLayout
        {
            Spacing = 7,
            Children = { Caption(label), HeadingSmall(value), Body(detail) }
        };
        return new FoCard { Content = content };
    }

    private View InfoCard(string glyph, string title, string value, string detail)
    {
        var text = new VerticalStackLayout
        {
            Spacing = 5,
            HorizontalOptions = LayoutOptions.Fill,
            Children = { HeadingSmall(title), Body(value), Caption(detail) }
        };
        var content = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 12,
            HorizontalOptions = LayoutOptions.Fill
        };
        content.Add(new Label { Text = glyph, FontSize = 26, VerticalTextAlignment = TextAlignment.Center }, 0, 0);
        content.Add(text, 1, 0);
        return new FoCard { Content = content };
    }

    private View EmptyCard(string message)
    {
        return new FoCard { Content = Body(message) };
    }

    private void AddPrimaryButton(string text, Func<Task> action)
    {
        var button = new Button { Text = text, MinimumHeightRequest = 52, FontSize = 15 };
        button.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        button.Clicked += async (_, _) => await action();
        _content.Children.Add(button);
    }

    private void AddSecondaryButton(string text, Func<Task> action)
    {
        var button = new Button { Text = text, MinimumHeightRequest = 52, FontSize = 15 };
        button.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        button.Clicked += async (_, _) => await action();
        _content.Children.Add(button);
    }

    private void ShowError(string message)
    {
        _content.Children.Clear();
        _content.Children.Add(Heading("My Space is unavailable"));
        _content.Children.Add(Body(message));
        AddSecondaryButton("Try again", LoadAsync);
    }

    private static Label Heading(string text)
    {
        var label = new Label { Text = text, FontSize = 25, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap, HorizontalOptions = LayoutOptions.Fill };
        label.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        return label;
    }

    private static Label HeadingSmall(string text)
    {
        var label = new Label { Text = text, FontSize = 17, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap };
        label.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        return label;
    }

    private static Label Body(string text)
    {
        var label = new Label { Text = text, FontSize = 15, LineBreakMode = LineBreakMode.WordWrap };
        label.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        return label;
    }

    private static Label Caption(string text)
    {
        var label = new Label { Text = text, FontSize = 12, FontAttributes = FontAttributes.Bold, CharacterSpacing = 1.0 };
        label.SetDynamicResource(Label.TextColorProperty, "AccentSecondary");
        return label;
    }

    private static Label Section(string text)
    {
        var label = Caption(text);
        label.Margin = new Thickness(0, 8, 0, 0);
        return label;
    }

    private static bool IsFinished(string status) =>
        status.Equals("Completed", StringComparison.OrdinalIgnoreCase)
        || status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase)
        || status.Equals("Skipped", StringComparison.OrdinalIgnoreCase)
        || status.Equals("Declined", StringComparison.OrdinalIgnoreCase);

    private static bool IsFinishedRequest(string status) =>
        status.Equals("Completed", StringComparison.OrdinalIgnoreCase)
        || status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase)
        || status.Equals("Denied", StringComparison.OrdinalIgnoreCase);

    private static string FirstName(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;

    private static string FormatMoney(decimal amount, string currency)
    {
        if (string.Equals(currency, "Stars", StringComparison.OrdinalIgnoreCase))
            return $"⭐ {amount * 100m:N0} Stars";
        return $"{amount:N2} {currency.ToUpperInvariant()}";
    }

    private static DateTime CurrentWeekStartUtc()
    {
        var today = DateTime.UtcNow.Date;
        return today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
    }

    private sealed record SectionLoad<T>(List<T> Items, string? Error);

    private sealed record PersonalData(
        List<FamilyTaskDto> Tasks,
        List<BudgetEnvelopeDto> Envelopes,
        List<FamilyRequestDto> Requests,
        List<MealNominationDto> Meals,
        List<string> Warnings);
}
