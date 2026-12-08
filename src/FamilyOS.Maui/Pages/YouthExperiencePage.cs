using FamilyOS.Maui.Services;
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
    private readonly VerticalStackLayout _content = new() { Spacing = 16, Padding = new Thickness(18, 18, 18, 30) };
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
            Content = new ScrollView { Content = _content },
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
            ShowError(ex.Message);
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
        var balanceCurrencies = personalEnvelopes.Select(envelope => envelope.Currency).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var balanceSummary = personalEnvelopes.Count == 0 ? "Set up your allowance" : balanceCurrencies.Count == 1
            ? FormatMoney(personalEnvelopes.Sum(envelope => envelope.BalanceMinor / 100m), balanceCurrencies[0]) + " saved"
            : $"{personalEnvelopes.Count} savings envelopes";
        _content.Children.Add(ChildHeroCard("⭐", "YOUR DAY", choresUnavailable
            ? "Your chores couldn’t load just now."
            : taskCount == 0
                ? "You’re all caught up!"
                : $"You have {taskCount} chore{(taskCount == 1 ? "" : "s")} to work on.", "Let’s do one thing at a time."));
        _content.Children.Add(Section("WHAT I CAN DO"));

        var actions = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            ColumnSpacing = 10,
            RowSpacing = 10
        };
        AddYouthAction(actions, "🧹", "My chores", "See what I need to do", nameof(TasksPage), 0, 0);
        AddYouthAction(actions, "💰", "My money", balanceSummary + " · activity below", string.Empty, 1, 0);
        AddYouthAction(actions, "💡", "My requests", "Ask for something", nameof(RequestsPage), 0, 1);
        AddYouthAction(actions, "🍕", "Meals I want", "Suggest a family meal", nameof(MealsPage), 1, 1);
        AddYouthAction(actions, "🏆", "My goals", "See my progress", nameof(OutcomesPage), 0, 2);
        AddYouthAction(actions, "📅", "My week", "See what’s coming", nameof(CalendarPage), 1, 2);
        _content.Children.Add(actions);

        _content.Children.Add(Section("MY CHORES"));
        AddTaskPreview(results.Tasks, childFriendly: true, dataUnavailable: choresUnavailable);
        _content.Children.Add(Section("MY MONEY"));
        if (allowanceUnavailable)
            _content.Children.Add(EmptyCard("Your money information couldn’t be loaded. Pull down to retry."));
        else if (personalEnvelopes.Count == 0)
            _content.Children.Add(EmptyCard("Your personal money space is ready for your family to set up."));
        else
            AddEnvelopePreview(personalEnvelopes.Take(3).ToList(), "🪙");
        _content.Children.Add(Section("MEALS I WANT"));
        AddMealPreview(results.Meals, IsSectionUnavailable(results, "Meal ideas"));
        _content.Children.Add(Section("MY REQUESTS"));
        AddRequestPreview(results.Requests, IsSectionUnavailable(results, "Requests"));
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
        var pendingRequests = results.Requests.Count(request =>
            request.Status.Equals("Draft", StringComparison.OrdinalIgnoreCase)
            || request.Status.Equals("Submitted", StringComparison.OrdinalIgnoreCase)
            || request.Status.Equals("Pending", StringComparison.OrdinalIgnoreCase));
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
        AddYouthAction(_content, "📊", "Budget & savings", "Your personal envelopes and activity are below", string.Empty);
        AddYouthAction(_content, "✓", "Responsibilities", "Assigned and recurring tasks", nameof(TasksPage));
        AddYouthAction(_content, "✉", "Requests", $"{pendingRequests} awaiting a decision or update", nameof(RequestsPage));
        AddYouthAction(_content, "🍽", "Meal planning", "Share ideas and take part in the plan", nameof(MealsPage));
        AddYouthAction(_content, "🎯", "Goals & milestones", "Track progress toward what matters", nameof(OutcomesPage));
        AddYouthAction(_content, "▦", "Calendar", "Plan the week and see commitments", nameof(CalendarPage));

        _content.Children.Add(Section("UP NEXT"));
        AddTaskPreview(results.Tasks, childFriendly: false, dataUnavailable: choresUnavailable);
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
        catch (FamilyApiException ex) { return new SectionLoad<T>([], $"{section}: {ex.Message}"); }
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

    private void AddTaskPreview(IReadOnlyList<FamilyTaskDto> tasks, bool childFriendly, bool dataUnavailable = false)
    {
        if (dataUnavailable)
        {
            _content.Children.Add(EmptyCard("Chore information couldn’t be loaded. Pull down to retry."));
            return;
        }

        var active = tasks.Where(task => !IsFinished(task.Status))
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
                Children = { HeadingSmall(task.Title), Body(status), Caption(due) }
            };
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
                    FontSize = childFriendly ? 15 : 13,
                    HeightRequest = childFriendly ? 44 : 38,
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
                        await DisplayAlertAsync("Could not update chore", ex.Message, "OK");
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
            var card = new Border
            {
                Padding = new Thickness(14),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                Content = new HorizontalStackLayout
                {
                    Spacing = 12,
                    Children =
                    {
                        new Label { Text = childFriendly ? "⭐" : "•", FontSize = childFriendly ? 26 : 20, VerticalTextAlignment = TextAlignment.Center },
                        cardContent
                    }
                }
            };
            card.SetDynamicResource(Border.BackgroundColorProperty, "BgSurface");
            card.SetDynamicResource(Border.StrokeProperty, "BorderSubtle");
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
                FontSize = 12,
                HorizontalOptions = LayoutOptions.Start,
                Padding = new Thickness(12, 6)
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
                    await DisplayAlertAsync("Activity unavailable", ex.Message, "OK");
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

    private void AddMealPreview(IReadOnlyList<MealNominationDto> nominations, bool dataUnavailable = false)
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
                ? $"{nomination.VoteCount} vote{(nomination.VoteCount == 1 ? "" : "s")} · voting open"
                : nomination.Status.Equals("Selected", StringComparison.OrdinalIgnoreCase)
                    ? "Added to this week's plan"
                    : "Not selected this week";
            _content.Children.Add(InfoCard("🍽", nomination.Title, status, nomination.Note ?? "Family meal idea"));
        }

        AddSecondaryButton("Open meal planning", async () => await Shell.Current.GoToAsync(nameof(MealsPage)));
    }

    private void AddRequestPreview(IReadOnlyList<FamilyRequestDto> requests, bool dataUnavailable = false)
    {
        if (dataUnavailable)
        {
            _content.Children.Add(EmptyCard("Your requests couldn’t be loaded. Pull down to retry."));
            return;
        }

        var latest = requests.OrderByDescending(request => request.CreatedAtUtc).Take(3).ToList();
        if (latest.Count == 0)
        {
            _content.Children.Add(EmptyCard("When you ask your family for something, you’ll be able to follow it here."));
            return;
        }

        foreach (var request in latest)
            _content.Children.Add(InfoCard("💡", request.Title, request.Status, request.Type));
    }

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
        var icon = new Label { Text = glyph, FontSize = vertical ? 28 : 22, VerticalTextAlignment = TextAlignment.Center };
        icon.SetDynamicResource(Label.TextColorProperty, "AccentPrimary");
        var name = new Label { Text = title, FontSize = vertical ? 14 : 15, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap };
        name.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var note = new Label { Text = subtitle, FontSize = 11, LineBreakMode = LineBreakMode.WordWrap };
        note.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        View layout = vertical
            ? new VerticalStackLayout { Spacing = 5, Children = { icon, name, note } }
            : new HorizontalStackLayout { Spacing = 12, Children = { icon, new VerticalStackLayout { Spacing = 2, Children = { name, note } } } };
        var card = new Border
        {
            Padding = new Thickness(14),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = vertical ? 18 : 16 },
            Content = layout
        };
        card.SetDynamicResource(Border.BackgroundColorProperty, "BgSurface");
        card.SetDynamicResource(Border.StrokeProperty, "BorderSubtle");
        return card;
    }

    private View ChildHeroCard(string glyph, string eyebrow, string title, string subtitle)
    {
        var card = new Border
        {
            Padding = new Thickness(20),
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 24 },
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    new Label { Text = glyph, FontSize = 36 },
                    Caption(eyebrow),
                    new Label { Text = title, FontSize = 23, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label { Text = subtitle, FontSize = 13, TextColor = Colors.White, Opacity = 0.9 }
                }
            }
        };
        card.Background = new LinearGradientBrush(
            new GradientStopCollection
            {
                new( Color.FromArgb("#386C9B"), 0f),
                new( Color.FromArgb("#4D9C91"), 1f)
            },
            new Point(0, 0), new Point(1, 1));
        return card;
    }

    private View MetricCard(string label, string value, string detail)
    {
        var content = new VerticalStackLayout
        {
            Spacing = 5,
            Children =
            {
                Caption(label),
                new Label { Text = value, FontSize = 25, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#4D9C91") },
                Body(detail)
            }
        };
        var card = new Border { Padding = new Thickness(14), StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 18 }, Content = content };
        card.SetDynamicResource(Border.BackgroundColorProperty, "BgSurface");
        card.SetDynamicResource(Border.StrokeProperty, "BorderSubtle");
        return card;
    }

    private View InfoCard(string glyph, string title, string value, string detail)
    {
        var text = new VerticalStackLayout
        {
            Spacing = 3,
            Children = { HeadingSmall(title), Body(value), Caption(detail) }
        };
        var card = new Border
        {
            Padding = new Thickness(14),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Content = new HorizontalStackLayout
            {
                Spacing = 12,
                Children = { new Label { Text = glyph, FontSize = 24, VerticalTextAlignment = TextAlignment.Center }, text }
            }
        };
        card.SetDynamicResource(Border.BackgroundColorProperty, "BgSurface");
        card.SetDynamicResource(Border.StrokeProperty, "BorderSubtle");
        return card;
    }

    private View EmptyCard(string message)
    {
        var card = new Border
        {
            Padding = new Thickness(16),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Content = Body(message)
        };
        card.SetDynamicResource(Border.BackgroundColorProperty, "BgSurfaceAlt");
        card.SetDynamicResource(Border.StrokeProperty, "BorderSubtle");
        return card;
    }

    private void AddPrimaryButton(string text, Func<Task> action)
    {
        var button = new Button { Text = text };
        button.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        button.Clicked += async (_, _) => await action();
        _content.Children.Add(button);
    }

    private void AddSecondaryButton(string text, Func<Task> action)
    {
        var button = new Button { Text = text };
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
        var label = new Label { Text = text, FontSize = 26, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap };
        label.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        return label;
    }

    private static Label HeadingSmall(string text)
    {
        var label = new Label { Text = text, FontSize = 15, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap };
        label.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        return label;
    }

    private static Label Body(string text)
    {
        var label = new Label { Text = text, FontSize = 13, LineBreakMode = LineBreakMode.WordWrap };
        label.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        return label;
    }

    private static Label Caption(string text)
    {
        var label = new Label { Text = text, FontSize = 11, FontAttributes = FontAttributes.Bold, CharacterSpacing = 1.1 };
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
        || status.Equals("Skipped", StringComparison.OrdinalIgnoreCase);

    private static string FirstName(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;

    private static string FormatMoney(decimal amount, string currency)
    {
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
