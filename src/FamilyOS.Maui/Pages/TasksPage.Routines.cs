using System.Globalization;
using FamilyOS.Maui.Controls;
using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

/// <summary>Recurring routine cards: schedule, next run, pause/resume and edit.</summary>
public sealed partial class TasksPage
{
    private const string RoutineUpdateFailed = "The routine could not be updated. Check your connection and try again.";

    private View BuildRoutineCard(RecurrenceDto recurrence)
    {
        var title = new Label { Text = recurrence.Title, FontSize = 15, FontAttributes = FontAttributes.Bold };
        title.SetDynamicResource(Label.TextColorProperty, "TextPrimary");

        var schedule = new Label
        {
            Text = RecurrenceSummaryPolicy.DescribeSchedule(
                recurrence.Frequency, recurrence.Interval, recurrence.DayOfWeek, recurrence.DayOfMonth, recurrence.PreferredTime),
            FontSize = 12
        };
        schedule.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var status = new Label
        {
            Text = RecurrenceSummaryPolicy.DescribeStatus(recurrence.IsActive, recurrence.NextOccurrenceUtc),
            FontSize = 12
        };
        status.SetDynamicResource(Label.TextColorProperty, "TextMuted");

        var toggle = new Button
        {
            Text = recurrence.IsActive ? "Pause" : "Resume",
            FontSize = 13,
            HeightRequest = 44
        };
        toggle.SetDynamicResource(VisualElement.StyleProperty, recurrence.IsActive ? "FoSecondaryButtonStyle" : "FoPrimaryButtonStyle");
        SemanticProperties.SetDescription(toggle, $"{toggle.Text} routine {recurrence.Title}");
        toggle.Clicked += async (_, _) => await ToggleRoutineAsync(recurrence, toggle);

        var edit = new Button { Text = "Edit", FontSize = 13, HeightRequest = 44 };
        edit.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        SemanticProperties.SetDescription(edit, $"Edit routine {recurrence.Title}");
        edit.Clicked += async (_, _) => await EditRoutineAsync(recurrence);

        var actions = new HorizontalStackLayout { Spacing = 8, Children = { toggle, edit } };
        return Ui.ListCard(
            new VerticalStackLayout { Spacing = 4, Children = { title, schedule, status, actions } },
            recurrence.IsActive ? "muted" : "warning");
    }

    private async Task ToggleRoutineAsync(RecurrenceDto recurrence, Button button)
    {
        button.IsEnabled = false;
        try
        {
            if (recurrence.IsActive)
            {
                var confirm = await DisplayAlert(
                    "Pause routine?",
                    $"No new \"{recurrence.Title}\" tasks will be created until you resume it. The current task stays as it is.",
                    "Pause",
                    "Keep running");
                if (!confirm) return;
                await _tasks.DeactivateRecurrenceAsync(recurrence.Id);
            }
            else
            {
                await _tasks.ResumeRecurrenceAsync(recurrence.Id);
            }

            await LoadAsync();
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            await DisplayAlert("Could not update routine", RoutineFailureMessage(failure), "OK");
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private async Task EditRoutineAsync(RecurrenceDto recurrence)
    {
        try
        {
            var choice = await DisplayActionSheet(
                recurrence.Title, "Cancel", null,
                "Rename", "Change how often", "Change time", "Change who does it");

            UpdateRecurrenceBody? update = choice switch
            {
                "Rename" => await PromptRoutineNameAsync(recurrence),
                "Change how often" => await PromptRoutineScheduleAsync(recurrence),
                "Change time" => await PromptRoutineTimeAsync(),
                "Change who does it" => await PromptRoutineAssigneeAsync(),
                _ => null
            };
            if (update is null) return;

            await _tasks.UpdateRecurrenceAsync(recurrence.Id, update);
            await LoadAsync();
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            await DisplayAlert("Could not update routine", RoutineFailureMessage(failure), "OK");
        }
    }

    private async Task<UpdateRecurrenceBody?> PromptRoutineNameAsync(RecurrenceDto recurrence)
    {
        var name = await DisplayPromptAsync("Rename routine", "New name", "Save", "Cancel",
            initialValue: recurrence.Title, maxLength: 120);
        return string.IsNullOrWhiteSpace(name) || name.Trim() == recurrence.Title
            ? null
            : new UpdateRecurrenceBody(Title: name.Trim());
    }

    private async Task<UpdateRecurrenceBody?> PromptRoutineScheduleAsync(RecurrenceDto recurrence)
    {
        var labels = RecurrenceSummaryPolicy.ScheduleChoices.Select(x => x.Label).ToArray();
        var picked = await DisplayActionSheet("How often?", "Cancel", null, labels);
        var choice = RecurrenceSummaryPolicy.ScheduleChoices.FirstOrDefault(x => x.Label == picked);
        if (choice.Frequency is null) return null;

        string? dayOfWeek = null;
        int? dayOfMonth = null;
        if (choice.Frequency is "Weekly" or "BiWeekly")
        {
            var days = CultureInfo.CurrentCulture.DateTimeFormat.DayNames;
            var day = await DisplayActionSheet("Which day?", "Cancel", null, days);
            var index = Array.IndexOf(days, day);
            if (index < 0) return null;
            dayOfWeek = ((DayOfWeek)index).ToString();
        }
        else if (choice.Frequency == "Monthly")
        {
            var options = Enumerable.Range(1, 31).Select(RecurrenceSummaryPolicy.Ordinal).ToArray();
            var day = await DisplayActionSheet("Which day of the month?", "Cancel", null, options);
            var index = Array.IndexOf(options, day);
            if (index < 0) return null;
            dayOfMonth = index + 1;
        }

        return new UpdateRecurrenceBody(
            Frequency: choice.Frequency,
            Interval: choice.Interval,
            DayOfWeek: dayOfWeek,
            DayOfMonth: dayOfMonth);
    }

    private async Task<UpdateRecurrenceBody?> PromptRoutineTimeAsync()
    {
        var picked = await DisplayActionSheet("When should it happen?", "Cancel", null,
            "Any time", "7:00 AM", "9:00 AM", "12:00 PM", "3:00 PM", "6:00 PM", "8:00 PM");
        return picked switch
        {
            "Any time" => new UpdateRecurrenceBody(ClearPreferredTime: true),
            "7:00 AM" => new UpdateRecurrenceBody(PreferredTime: "07:00"),
            "9:00 AM" => new UpdateRecurrenceBody(PreferredTime: "09:00"),
            "12:00 PM" => new UpdateRecurrenceBody(PreferredTime: "12:00"),
            "3:00 PM" => new UpdateRecurrenceBody(PreferredTime: "15:00"),
            "6:00 PM" => new UpdateRecurrenceBody(PreferredTime: "18:00"),
            "8:00 PM" => new UpdateRecurrenceBody(PreferredTime: "20:00"),
            _ => null
        };
    }

    private async Task<UpdateRecurrenceBody?> PromptRoutineAssigneeAsync()
    {
        var family = await _family.GetMyFamilyAsync();
        var members = family.Members.Where(m => m.IsActive).OrderBy(m => m.DisplayName).ToList();
        var names = members.Select(m => m.DisplayName).Prepend("Nobody yet").ToArray();
        var picked = await DisplayActionSheet("Who does it?", "Cancel", null, names);
        if (picked is null or "Cancel") return null;
        if (picked == "Nobody yet") return new UpdateRecurrenceBody(ClearDefaultAssignee: true);
        var member = members.FirstOrDefault(m => m.DisplayName == picked);
        return member is null ? null : new UpdateRecurrenceBody(DefaultAssigneeMemberId: member.Id);
    }

    /// <summary>API validation messages are written for users; anything else gets a fixed message.</summary>
    private static string RoutineFailureMessage(Exception failure)
        => failure is FamilyApiException api && !string.IsNullOrWhiteSpace(api.Message)
            ? api.Message
            : RoutineUpdateFailed;
}
