using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

public sealed partial class TasksPage
{
    private async Task CreateTaskAsync()
    {
        try
        {
            var family = await _family.GetMyFamilyAsync();
            var members = family.Members.Where(m => m.IsActive).OrderBy(m => m.DisplayName).ToList();
            string? title = null;
            string? notes = null;
            Guid? assigneeId = null;
            DateTime? due = null;
            long rewardStars = 0;
            var cancelled = false;

            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                title = await DisplayPromptAsync("New task", "Title", accept: "Next", cancel: "Cancel", maxLength: 120);
                if (cancelled || string.IsNullOrWhiteSpace(title)) return;
                notes = await DisplayPromptAsync("New task", "Notes (optional)", accept: "Next", cancel: "Skip", maxLength: 500);
                if (members.Count > 0)
                {
                    var names = members.Select(m => m.DisplayName).ToArray();
                    var pick = await DisplayActionSheet("Assign to", "Unassigned", null, names);
                    if (pick is not null && pick != "Unassigned")
                    {
                        var match = members.FirstOrDefault(m => m.DisplayName == pick);
                        assigneeId = match?.Id;
                    }
                }
                due = await PickTaskDueDateAsync(initialDate: null, isRequired: assigneeId.HasValue);
                if (assigneeId.HasValue && !due.HasValue)
                {
                    cancelled = true;
                    return;
                }
                var youthAssignee = members.FirstOrDefault(member => member.Id == assigneeId &&
                    (string.Equals(member.Role, "Child", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(member.Role, "Teen", StringComparison.OrdinalIgnoreCase)));
                if (youthAssignee is not null)
                {
                    var rewardText = await DisplayPromptAsync(
                        "Chore reward",
                        "Optional Star reward (whole Stars). Enter 0 for no reward.",
                        accept: "Save", cancel: "Skip", initialValue: "0", maxLength: 7,
                        keyboard: Keyboard.Numeric);
                    if (!string.IsNullOrWhiteSpace(rewardText) &&
                        (!long.TryParse(rewardText, out rewardStars) || rewardStars < 0 || rewardStars > 1_000_000))
                    {
                        await DisplayAlert("Invalid reward", "Enter a whole number from 0 to 1,000,000 Stars.", "OK");
                        cancelled = true;
                        return;
                    }
                }
            });

            if (cancelled || string.IsNullOrWhiteSpace(title)) return;
            await _tasks.CreateTaskAsync(new CreateTaskBody(title.Trim(), notes, AssignToMemberId: assigneeId, DueDate: due, RewardStars: rewardStars));
            _pulseRefresh.RequestRefresh();
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Could not create task", UserErrorMessage.From(ex), "OK");
        }
    }


    /// <summary>Uses the platform-native date selector for optional or required task due dates.</summary>
    private async Task<DateTime?> PickTaskDueDateAsync(DateTime? initialDate, bool isRequired)
    {
        var completion = new TaskCompletionSource<DateTime?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var datePicker = new DatePicker
        {
            Date = initialDate?.Date ?? DateTime.Today.AddDays(1),
            Format = "ddd, MMM d, yyyy"
        };
        var page = new ContentPage { Title = isRequired ? "Due date required" : "Task due date" };
        var cancel = new Button { Text = isRequired ? "Cancel" : "No due date" };
        cancel.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        cancel.Clicked += async (_, _) =>
        {
            completion.TrySetResult(null);
            await Navigation.PopModalAsync();
        };
        var save = new Button { Text = "Use date" };
        save.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        save.Clicked += async (_, _) =>
        {
            var localDue = DateTime.SpecifyKind(datePicker.Date.GetValueOrDefault(DateTime.Today).Date.AddHours(17), DateTimeKind.Local);
            completion.TrySetResult(localDue.ToUniversalTime());
            await Navigation.PopModalAsync();
        };
        page.Disappearing += (_, _) => completion.TrySetResult(null);
        page.Content = new VerticalStackLayout
        {
            Padding = 24,
            Spacing = 16,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label
                {
                    Text = isRequired ? "Assigned tasks need a due date." : "Choose a due date, or leave it unset.",
                    FontSize = 16
                },
                datePicker,
                new HorizontalStackLayout { Spacing = 10, Children = { cancel, save } }
            }
        };

        await Navigation.PushModalAsync(new NavigationPage(page));
        return await completion.Task;
    }

    private Button CreateRecurrenceButton()
    {
        var button = new Button { Text = "New recurring task", FontSize = 13, HeightRequest = 40 };
        button.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        button.Clicked += async (_, _) => await CreateRecurrenceAsync();
        return button;
    }

    private async Task CreateRecurrenceAsync()
    {
        try
        {
            var family = await _family.GetMyFamilyAsync();
            var children = family.Members
                .Where(member => member.IsActive &&
                    string.Equals(member.Role, "Child", StringComparison.OrdinalIgnoreCase))
                .OrderBy(member => member.DisplayName)
                .ToList();

            var title = await DisplayPromptAsync(
                "Picture routine",
                "What should the child do? Example: Brush teeth",
                accept: "Next",
                cancel: "Cancel",
                maxLength: 120);
            if (string.IsNullOrWhiteSpace(title)) return;

            var category = await DisplayActionSheet(
                "Choose a picture",
                "Skip",
                null,
                "Hygiene",
                "Meals",
                "Bedtime",
                "Potty",
                "Getting dressed",
                "Other");
            if (category == "Cancel") return;
            if (category == "Skip") category = null;

            var frequencyLabel = await DisplayActionSheet(
                "How often?",
                "Cancel",
                null,
                RecurrenceSummaryPolicy.ScheduleChoices.Select(x => x.Label).ToArray());
            var frequency = RecurrenceSummaryPolicy.ScheduleChoices.FirstOrDefault(x => x.Label == frequencyLabel).Frequency;
            if (frequency is null) return;

            var timeOfDay = await DisplayActionSheet(
                "When should this routine happen?",
                "Any time",
                null,
                "Morning (7:00 AM)",
                "Mid-morning (9:00 AM)",
                "Lunch (12:00 PM)",
                "Afternoon (3:00 PM)",
                "Evening (6:00 PM)");
            var preferredTime = timeOfDay switch
            {
                "Morning (7:00 AM)" => "07:00",
                "Mid-morning (9:00 AM)" => "09:00",
                "Lunch (12:00 PM)" => "12:00",
                "Afternoon (3:00 PM)" => "15:00",
                "Evening (6:00 PM)" => "18:00",
                _ => null
            };

            Guid? assigneeId = null;
            if (children.Count > 0)
            {
                var childNames = children.Select(member => member.DisplayName).ToArray();
                var selectedChild = await DisplayActionSheet(
                    "Who is this routine for?",
                    "No child yet",
                    null,
                    childNames);
                if (selectedChild is not null && selectedChild != "Cancel" && selectedChild != "No child yet")
                    assigneeId = children.FirstOrDefault(member => member.DisplayName == selectedChild)?.Id;
            }

            await _tasks.CreateRecurrenceAsync(new CreateRecurrenceBody(
                title.Trim(),
                frequency,
                DefaultAssigneeMemberId: assigneeId,
                Category: category,
                PreferredTime: preferredTime));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Could not create routine", UserErrorMessage.From(ex), "OK");
        }
    }
}
