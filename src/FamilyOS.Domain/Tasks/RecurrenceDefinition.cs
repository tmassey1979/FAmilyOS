using FamilyOS.Domain.Common;

namespace FamilyOS.Domain.Tasks;

/// <summary>
/// Recurring task definition that generates independent task instances.
/// </summary>
public class RecurrenceDefinition : Entity
{
    public Guid FamilyId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public RecurrenceFrequency Frequency { get; private set; }
    public int Interval { get; private set; } = 1;
    public DayOfWeek? DayOfWeek { get; private set; }
    public int? DayOfMonth { get; private set; }
    public TimeOnly? PreferredTime { get; private set; }
    public Guid? DefaultAssigneeMemberId { get; private set; }
    public DeclinePolicy DeclinePolicy { get; private set; } = DeclinePolicy.NoChange;
    public bool IsActive { get; private set; } = true;
    public DateTime? NextOccurrenceUtc { get; private set; }
    public string? Category { get; private set; }

    private RecurrenceDefinition() { }

    public static RecurrenceDefinition Create(
        Guid familyId,
        string title,
        RecurrenceFrequency frequency,
        int interval = 1,
        DayOfWeek? dayOfWeek = null,
        Guid? defaultAssignee = null,
        string? category = null,
        string? description = null,
        DateTime? firstOccurrenceUtc = null,
        TimeOnly? preferredTime = null)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Title required.");
        if (frequency == RecurrenceFrequency.None)
            throw new ArgumentException("Frequency must not be None.", nameof(frequency));

        var first = firstOccurrenceUtc?.Date ?? DateTime.UtcNow.Date;
        if (frequency is RecurrenceFrequency.Weekly or RecurrenceFrequency.BiWeekly && dayOfWeek.HasValue)
        {
            while (first.DayOfWeek != dayOfWeek.Value)
                first = first.AddDays(1);
        }

        return new RecurrenceDefinition
        {
            FamilyId = familyId,
            Title = title.Trim(),
            Description = description?.Trim(),
            Frequency = frequency,
            Interval = Math.Max(1, interval),
            DayOfWeek = dayOfWeek,
            // Monthly series remember their day so Jan 31 -> Feb 28 -> Mar 31 does not drift.
            DayOfMonth = frequency == RecurrenceFrequency.Monthly ? first.Day : null,
            DefaultAssigneeMemberId = defaultAssignee,
            Category = category,
            PreferredTime = preferredTime,
            NextOccurrenceUtc = first
        };
    }

    /// <summary>
    /// Create the next open task instance and advance the schedule cursor.
    /// </summary>
    public TaskItem GenerateInstance(Guid createdByMemberId, DateTime? occurrenceDate = null)
    {
        if (!IsActive)
            throw new InvalidOperationException("Cannot generate instances from an inactive recurrence.");

        var when = (occurrenceDate ?? NextOccurrenceUtc ?? DateTime.UtcNow).Date;
        if (PreferredTime.HasValue)
            when = when.Add(PreferredTime.Value.ToTimeSpan());

        var task = TaskItem.Create(
            FamilyId,
            Title,
            createdByMemberId,
            Description,
            category: Category,
            dueDate: when,
            recurrenceDefinitionId: Id);

        if (DefaultAssigneeMemberId.HasValue)
            task.Assign(DefaultAssigneeMemberId.Value, createdByMemberId);

        AdvanceSchedule(from: when.Date);
        return task;
    }

    public static DateTime ComputeNext(
        DateTime from,
        RecurrenceFrequency frequency,
        int interval,
        DayOfWeek? dayOfWeek = null,
        int? dayOfMonth = null)
    {
        interval = Math.Max(1, interval);
        var next = frequency switch
        {
            RecurrenceFrequency.Daily => from.AddDays(interval),
            RecurrenceFrequency.Weekly => from.AddDays(7 * interval),
            RecurrenceFrequency.BiWeekly => from.AddDays(14),
            RecurrenceFrequency.Monthly => AddMonthsClamped(from, interval, dayOfMonth),
            RecurrenceFrequency.Yearly => from.AddYears(interval),
            _ => from.AddDays(interval)
        };

        if (frequency is RecurrenceFrequency.Weekly or RecurrenceFrequency.BiWeekly && dayOfWeek.HasValue)
        {
            var guard = 0;
            while (next.DayOfWeek != dayOfWeek.Value && guard++ < 7)
                next = next.AddDays(1);
        }

        return next.Date;
    }

    /// <summary>Advance NextOccurrenceUtc without creating a task (e.g. after manually creating the first instance).</summary>
    public void AdvanceSchedule(DateTime? from = null)
    {
        var cursor = from ?? NextOccurrenceUtc?.Date ?? DateTime.UtcNow.Date;
        NextOccurrenceUtc = ComputeNext(cursor, Frequency, Interval, DayOfWeek, DayOfMonth);
        MarkUpdated();
    }

    /// <summary>Adds months and lands on the anchored day, clamped to the month's length.</summary>
    private static DateTime AddMonthsClamped(DateTime from, int months, int? dayOfMonth)
    {
        var target = from.Date.AddMonths(months);
        if (dayOfMonth is not int anchor)
            return target;
        var day = Math.Clamp(anchor, 1, DateTime.DaysInMonth(target.Year, target.Month));
        return new DateTime(target.Year, target.Month, day, 0, 0, 0, target.Kind);
    }

    /// <summary>Rename or re-describe the series. Future occurrences use the new text.</summary>
    public void UpdateDetails(string title, string? description, string? category)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Title required.", nameof(title));
        Title = title.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        Category = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
        MarkUpdated();
    }

    /// <summary>
    /// Change how often the series repeats. The next occurrence stays on or after the date
    /// already scheduled (never earlier than <paramref name="today"/>), moved forward to the
    /// first date that matches the new schedule, so a change never creates a back-dated task.
    /// </summary>
    public void Reschedule(
        RecurrenceFrequency frequency,
        int interval,
        DayOfWeek? dayOfWeek,
        int? dayOfMonth,
        DateTime today)
    {
        if (frequency == RecurrenceFrequency.None)
            throw new ArgumentException("Frequency must not be None.", nameof(frequency));
        if (dayOfMonth is < 1 or > 31)
            throw new ArgumentOutOfRangeException(nameof(dayOfMonth), "Day of month must be between 1 and 31.");

        var cursor = NextOccurrenceUtc?.Date ?? today.Date;
        if (cursor < today.Date)
            cursor = today.Date;

        Frequency = frequency;
        Interval = Math.Max(1, interval);
        DayOfWeek = frequency is RecurrenceFrequency.Weekly or RecurrenceFrequency.BiWeekly ? dayOfWeek : null;
        DayOfMonth = frequency == RecurrenceFrequency.Monthly ? dayOfMonth ?? cursor.Day : null;
        NextOccurrenceUtc = AlignOnOrAfter(cursor);
        MarkUpdated();
    }

    private DateTime AlignOnOrAfter(DateTime date)
    {
        if (DayOfWeek is { } weekday)
        {
            while (date.DayOfWeek != weekday)
                date = date.AddDays(1);
            return date;
        }

        if (DayOfMonth is int anchor)
        {
            var day = Math.Clamp(anchor, 1, DateTime.DaysInMonth(date.Year, date.Month));
            var candidate = new DateTime(date.Year, date.Month, day, 0, 0, 0, date.Kind);
            return candidate >= date ? candidate : AddMonthsClamped(candidate, 1, anchor);
        }

        return date;
    }

    public void SetDeclinePolicy(DeclinePolicy policy)
    {
        DeclinePolicy = policy;
        MarkUpdated();
    }

    public void SetPreferredTime(TimeOnly? preferredTime)
    {
        PreferredTime = preferredTime;
        MarkUpdated();
    }

    public void SetDefaultAssignee(Guid? memberId)
    {
        DefaultAssigneeMemberId = memberId;
        MarkUpdated();
    }

    public void Deactivate()
    {
        IsActive = false;
        MarkUpdated();
    }

    public void Activate()
    {
        IsActive = true;
        if (!NextOccurrenceUtc.HasValue)
            NextOccurrenceUtc = DateTime.UtcNow.Date;
        MarkUpdated();
    }

    /// <summary>
    /// Resume a paused series. Occurrences missed while paused are not back-filled: the next
    /// occurrence moves to today or later, aligned to the schedule.
    /// </summary>
    public void Resume(DateTime today)
    {
        IsActive = true;
        var cursor = NextOccurrenceUtc?.Date ?? today.Date;
        if (cursor < today.Date)
            cursor = today.Date;
        NextOccurrenceUtc = AlignOnOrAfter(cursor);
        MarkUpdated();
    }
}
