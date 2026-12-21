using FamilyOS.Application.Common;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Calendar;
using FamilyOS.Domain.Conditions;
using FamilyOS.Domain.Notifications;
using FamilyOS.Domain.Tasks;
using FamilyOS.Domain.TimeIntelligence;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FamilyOS.Application.Tasks;

public partial class TaskCommandHandlers :
    IRequestHandler<CreateTaskCommand, TaskDto>,
    IRequestHandler<CreateRecurrenceCommand, RecurrenceDto>,
    IRequestHandler<GetRecurrencesQuery, List<RecurrenceDto>>,
    IRequestHandler<DeactivateRecurrenceCommand, RecurrenceDto>,
    IRequestHandler<AssignTaskCommand, TaskDto>,
    IRequestHandler<AcceptTaskCommand, TaskDto>,
    IRequestHandler<DeleteTaskCommand, bool>,
    IRequestHandler<DeclineTaskCommand, TaskDto>,
    IRequestHandler<StartTaskCommand, TaskDto>,
    IRequestHandler<PauseTaskCommand, TaskDto>,
    IRequestHandler<ResumeTaskCommand, TaskDto>,
    IRequestHandler<CompleteTaskCommand, TaskDto>,
    IRequestHandler<SubmitTaskForApprovalCommand, TaskDto>,
    IRequestHandler<ApproveTaskRewardCommand, TaskDto>,
    IRequestHandler<SetTaskRewardCommand, TaskDto>,
    IRequestHandler<DeferTaskCommand, TaskDto>,
    IRequestHandler<CancelTaskCommand, TaskDto>,
    IRequestHandler<SkipTaskCommand, TaskDto>,
    IRequestHandler<ReassignTaskCommand, TaskDto>,
    IRequestHandler<GetTaskQuery, TaskDto>,
    IRequestHandler<GetMyTasksQuery, List<TaskDto>>,
    IRequestHandler<GetFamilyTasksQuery, List<TaskDto>>,
    IRequestHandler<GetTaskHistoryQuery, List<TaskHistoryDto>>,
    IRequestHandler<UpdateTaskDetailsCommand, TaskDto>,
    IRequestHandler<SetPlannedTimesCommand, TaskDto>
{
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserService _current;
    private readonly IPushNotificationSender _push;
    private readonly ILogger<TaskCommandHandlers> _logger;

    public TaskCommandHandlers(IFamilyOsDbContext db, ICurrentUserService current, IPushNotificationSender push, ILogger<TaskCommandHandlers> logger)
    {
        _db = db;
        _current = current;
        _push = push;
        _logger = logger;
    }

    private async Task TryPushAsync(
        Guid memberId, string title, string body,
        Guid? relatedEntityId, string? relatedEntityType, CancellationToken ct)
    {
        try
        {
            var data = new Dictionary<string, string>();
            if (relatedEntityId.HasValue)
                data["relatedEntityId"] = relatedEntityId.Value.ToString();
            if (!string.IsNullOrWhiteSpace(relatedEntityType))
                data["relatedEntityType"] = relatedEntityType!;
            await _push.SendToMemberAsync(memberId, title, body, data, ct);
        }
        catch
        {
            /* never fail the API on push */
        }
    }

    public async Task<TaskDto> Handle(CreateTaskCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuthenticated();

        RecurrenceDefinition? recurrence = null;
        if (cmd.Frequency is { } freq && freq != RecurrenceFrequency.None)
        {
            // Match the dedicated recurrence endpoint: only Adults/Owners may
            // create recurring definitions through the task-creation shortcut.
            EnsureCanAssign();
            recurrence = RecurrenceDefinition.Create(
                _current.FamilyId!.Value,
                cmd.Title,
                freq,
                cmd.Interval,
                cmd.DayOfWeek,
                cmd.AssignToMemberId,
                cmd.Category,
                cmd.Description,
                cmd.DueDate);
            _db.RecurrenceDefinitions.Add(recurrence);
        }

        var task = TaskItem.Create(
            _current.FamilyId!.Value, cmd.Title, _current.MemberId!.Value,
            cmd.Description, cmd.Priority, cmd.DueDate ?? recurrence?.NextOccurrenceUtc, cmd.Category,
            recurrenceDefinitionId: recurrence?.Id);

        if (cmd.RewardStars != 0)
        {
            EnsureCanAssign();
            if (!cmd.AssignToMemberId.HasValue)
                throw new ValidationException("AssignToMemberId", "A rewarded chore must be assigned to a child or teen.");
            var youthAssignee = await _db.FamilyMembers.AsNoTracking().FirstOrDefaultAsync(
                member => member.Id == cmd.AssignToMemberId.Value && member.FamilyId == _current.FamilyId, ct);
            if (youthAssignee?.Role is not (FamilyRole.Child or FamilyRole.Teen))
                throw new ValidationException("AssignToMemberId", "Star rewards can only be assigned to a child or teen.");
            task.SetRewardStars(cmd.RewardStars);
        }

        var plannedStart = ParseTaskDateTime(cmd.PlannedStartTime);
        var plannedEnd = ParseTaskDateTime(cmd.PlannedEndTime);
        if (plannedStart.HasValue || plannedEnd.HasValue || cmd.EstimatedDurationMinutes.HasValue)
            task.SetPlannedTimes(plannedStart, plannedEnd, cmd.EstimatedDurationMinutes);

        if (cmd.AssignToMemberId.HasValue)
        {
            if (cmd.AssignToMemberId.Value != _current.MemberId)
                EnsureCanAssign();
            if (task.DueDate is null)
                throw new ValidationException("DueDate", "A due date is required before assigning a task.");
            await EnsureMemberInFamily(cmd.AssignToMemberId.Value, ct);
            task.Assign(cmd.AssignToMemberId.Value, _current.MemberId!.Value);
            if (cmd.AssignToMemberId.Value != _current.MemberId)
            {
                _db.Notifications.Add(Notification.Create(
                    _current.FamilyId!.Value,
                    cmd.AssignToMemberId.Value,
                    NotificationType.TaskAssigned,
                    $"Assigned: {task.Title}",
                    "You have a new task to accept.",
                    task.Id,
                    "Task"));
            }
        }

        _db.Tasks.Add(task);

        if (recurrence is not null)
        {
            var from = (task.DueDate ?? DateTime.UtcNow).Date;
            AdvanceDefinition(recurrence, from);
        }

        await _db.SaveChangesAsync(ct);
        if (cmd.AssignToMemberId.HasValue && cmd.AssignToMemberId.Value != _current.MemberId)
            await TryPushAsync(cmd.AssignToMemberId.Value, $"Assigned: {task.Title}", "You have a new task to accept.", task.Id, "Task", ct);
        return await ToDto(task, ct);
    }

    private static DateTime? ParseTaskDateTime(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed))
            return parsed.UtcDateTime;
        throw new ValidationException("PlannedTime", "Planned start and end must be valid date/time values.");
    }

    private static void AdvanceDefinition(RecurrenceDefinition def, DateTime from)
    {
        // Placeholder: domain advances via GenerateInstance on complete/skip.
    }

    public async Task<RecurrenceDto> Handle(CreateRecurrenceCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureCanAssign();

        if (cmd.DefaultAssigneeMemberId.HasValue)
            await EnsureMemberInFamily(cmd.DefaultAssigneeMemberId.Value, ct);

        var def = RecurrenceDefinition.Create(
            _current.FamilyId!.Value,
            cmd.Title,
            cmd.Frequency,
            cmd.Interval,
            cmd.DayOfWeek,
            cmd.DefaultAssigneeMemberId,
            cmd.Category,
            cmd.Description);

        if (!string.IsNullOrWhiteSpace(cmd.PreferredTime))
        {
            if (!TimeOnly.TryParse(cmd.PreferredTime, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var preferredTime))
                throw new ValidationException("PreferredTime", "Choose a valid time of day for this routine.");
            def.SetPreferredTime(preferredTime);
        }

        def.SetDeclinePolicy(cmd.DeclinePolicy);
        _db.RecurrenceDefinitions.Add(def);

        if (cmd.GenerateFirstInstance)
        {
            var instance = def.GenerateInstance(_current.MemberId!.Value);
            _db.Tasks.Add(instance);
            if (instance.AssigneeMemberId is Guid aid && aid != _current.MemberId)
            {
                _db.Notifications.Add(Notification.Create(
                    _current.FamilyId!.Value, aid, NotificationType.TaskAssigned,
                    $"Assigned: {instance.Title}", "Recurring task — first occurrence.", instance.Id, "Task"));
            }
        }

        await _db.SaveChangesAsync(ct);
        return ToRecurrenceDto(def);
    }

    public async Task<List<RecurrenceDto>> Handle(GetRecurrencesQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuthenticated();
        if (_current.Role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only Adults/Owners can view household recurring routines.");
        var list = await _db.RecurrenceDefinitions.AsNoTracking()
            .Where(r => r.FamilyId == _current.FamilyId)
            .OrderByDescending(r => r.IsActive)
            .ThenBy(r => r.Title)
            .ToListAsync(ct);
        return list.Select(ToRecurrenceDto).ToList();
    }

    public async Task<RecurrenceDto> Handle(DeactivateRecurrenceCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureCanAssign();
        var def = await _db.RecurrenceDefinitions
            .FirstOrDefaultAsync(r => r.Id == cmd.RecurrenceId && r.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("RecurrenceDefinition", cmd.RecurrenceId);
        def.Deactivate();
        await _db.SaveChangesAsync(ct);
        return ToRecurrenceDto(def);
    }

    public async Task<RecurrenceDto> Handle(ResumeRecurrenceCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureCanAssign();
        var def = await _db.RecurrenceDefinitions
            .FirstOrDefaultAsync(r => r.Id == cmd.RecurrenceId && r.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("RecurrenceDefinition", cmd.RecurrenceId);
        if (def.IsActive)
            return ToRecurrenceDto(def);

        def.Resume(DateTime.UtcNow.Date);

        // Occurrences spawn when the previous one finishes. If it finished while the series
        // was paused, nothing is open, so create the next one now or the series stays idle.
        var hasOpenOccurrence = await _db.Tasks.AnyAsync(t =>
            t.RecurrenceDefinitionId == def.Id
            && t.FamilyId == _current.FamilyId
            && t.Status != FamilyTaskStatus.Completed
            && t.Status != FamilyTaskStatus.Cancelled
            && t.Status != FamilyTaskStatus.Skipped, ct);
        if (!hasOpenOccurrence)
        {
            if (def.DefaultAssigneeMemberId is Guid assigneeId
                && !await _db.FamilyMembers.AnyAsync(m => m.Id == assigneeId && m.FamilyId == _current.FamilyId && m.IsActive, ct))
                def.SetDefaultAssignee(null);

            var instance = def.GenerateInstance(_current.MemberId!.Value);
            _db.Tasks.Add(instance);
            if (instance.AssigneeMemberId is Guid aid && aid != _current.MemberId)
            {
                _db.Notifications.Add(Notification.Create(
                    _current.FamilyId!.Value, aid, NotificationType.TaskAssigned,
                    $"Assigned: {instance.Title}", "A recurring task has resumed.", instance.Id, "Task"));
            }
        }

        await _db.SaveChangesAsync(ct);
        return ToRecurrenceDto(def);
    }

    public async Task<RecurrenceDto> Handle(UpdateRecurrenceCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureCanAssign();
        var def = await _db.RecurrenceDefinitions
            .FirstOrDefaultAsync(r => r.Id == cmd.RecurrenceId && r.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("RecurrenceDefinition", cmd.RecurrenceId);

        if (cmd.Title is not null && string.IsNullOrWhiteSpace(cmd.Title))
            throw new ValidationException("Title", "Give this routine a name.");
        if (cmd.Interval is < 1 or > 52)
            throw new ValidationException("Interval", "Repeat every 1 to 52 periods.");
        if (cmd.DayOfMonth is < 1 or > 31)
            throw new ValidationException("DayOfMonth", "Choose a day of the month from 1 to 31.");
        if (cmd.Frequency == RecurrenceFrequency.None)
            throw new ValidationException("Frequency", "Choose how often this routine repeats.");

        if (cmd.Title is not null || cmd.Description is not null || cmd.Category is not null)
            def.UpdateDetails(cmd.Title ?? def.Title, cmd.Description ?? def.Description, cmd.Category ?? def.Category);

        if (cmd.Frequency is not null || cmd.Interval is not null || cmd.DayOfWeek is not null || cmd.DayOfMonth is not null)
        {
            var frequency = cmd.Frequency ?? def.Frequency;
            def.Reschedule(
                frequency,
                cmd.Interval ?? def.Interval,
                cmd.DayOfWeek ?? def.DayOfWeek,
                cmd.DayOfMonth ?? (frequency == def.Frequency ? def.DayOfMonth : null),
                DateTime.UtcNow.Date);
        }

        if (cmd.ClearPreferredTime)
            def.SetPreferredTime(null);
        else if (!string.IsNullOrWhiteSpace(cmd.PreferredTime))
        {
            if (!TimeOnly.TryParse(cmd.PreferredTime, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var preferredTime))
                throw new ValidationException("PreferredTime", "Choose a valid time of day for this routine.");
            def.SetPreferredTime(preferredTime);
        }

        if (cmd.ClearDefaultAssignee)
            def.SetDefaultAssignee(null);
        else if (cmd.DefaultAssigneeMemberId is Guid assignee)
        {
            await EnsureMemberInFamily(assignee, ct);
            def.SetDefaultAssignee(assignee);
        }

        await _db.SaveChangesAsync(ct);
        return ToRecurrenceDto(def);
    }

    public async Task<TaskDto> Handle(AssignTaskCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureCanAssign();
        var task = await GetTaskForFamily(cmd.TaskId, ct);
        if (task.DueDate is null)
            throw new ValidationException("DueDate", "Set a due date before assigning this task.");
        await EnsureMemberInFamily(cmd.AssignToMemberId, ct);
        task.Assign(cmd.AssignToMemberId, _current.MemberId!.Value);

        string? asTitle = null;
        string? asBody = null;
        if (cmd.AssignToMemberId != _current.MemberId)
        {
            asTitle = $"Assigned: {task.Title}";
            asBody = "You have a new task to accept.";
            _db.Notifications.Add(Notification.Create(
                _current.FamilyId!.Value,
                cmd.AssignToMemberId,
                NotificationType.TaskAssigned,
                asTitle,
                asBody,
                task.Id,
                "Task"));
        }

        await _db.SaveChangesAsync(ct);
        if (asTitle is not null && asBody is not null)
            await TryPushAsync(cmd.AssignToMemberId, asTitle, asBody, task.Id, "Task", ct);
        return await ToDto(task, ct);
    }

    public async Task<TaskDto> Handle(AcceptTaskCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        var task = await GetTaskForFamily(cmd.TaskId, ct);
        var memberId = _current.MemberId!.Value;

        // Accept is an idempotent action. A double tap, retry after a slow
        // response, or two devices accepting at once must not turn the
        // successful first request into a user-visible failure.
        if (task.AssigneeMemberId != memberId)
            throw new UnauthorizedAccessException("Only the assignee can accept this task.");

        if (task.Status == FamilyTaskStatus.Accepted)
            return await EnsureAcceptedCalendarAndGetDtoAsync(task, ct);

        // Due dates are recommended, but not required to accept legacy or
        // intentionally unscheduled tasks. Calendar backing uses an all-day
        // placeholder when no planned time or due date exists.
        var historyBefore = task.History.Count;
        task.Accept(memberId);

        // Explicitly register new history rows as Added. Unloaded/private
        // collection appends have been observed to land as Modified with no
        // matching DB row, which throws DbUpdateConcurrencyException.
        foreach (var entry in task.History.Skip(historyBefore))
            TrackNewTaskHistory(entry);

        // Persist the core workflow transition independently. Calendar
        // backing is a secondary side effect and must never roll back acceptance.
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            foreach (var entry in ex.Entries)
            {
                var key = entry.Metadata.FindPrimaryKey();
                var keyValues = key is null
                    ? "unknown"
                    : string.Join(", ", key.Properties.Select(p =>
                        $"{p.Name}={entry.Property(p.Name).CurrentValue ?? entry.Property(p.Name).OriginalValue ?? "null"}"));
                _logger.LogError(ex,
                    "Task accept concurrency conflict. Entity={EntityType}; State={EntityState}; Key={EntityKey}; TaskId={TaskId}; FamilyId={FamilyId}; MemberId={MemberId}",
                    entry.Metadata.ClrType.Name, entry.State, keyValues, task.Id, task.FamilyId, memberId);

                // Drop the conflicting entry from the tracker so a clean reload can proceed.
                entry.State = EntityState.Detached;
            }

            // If another request won the race, reload the persisted task. A
            // completed first acceptance is success, not a conflict for the
            // second caller. Other state changes remain genuine conflicts.
            var persistedTask = await _db.Tasks.AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == task.Id && t.FamilyId == task.FamilyId, ct);
            if (persistedTask is not null &&
                persistedTask.AssigneeMemberId == memberId &&
                persistedTask.Status == FamilyTaskStatus.Accepted)
                return await ToDto(persistedTask, ct);

            // Still Assigned (or similar): one clean retry with a fresh graph.
            if (persistedTask is not null &&
                persistedTask.AssigneeMemberId == memberId &&
                persistedTask.Status is FamilyTaskStatus.Assigned or FamilyTaskStatus.Reassigned)
            {
                var fresh = await GetTaskForFamily(cmd.TaskId, ct);
                if (fresh.Status == FamilyTaskStatus.Accepted)
                    return await ToDto(fresh, ct);

                var beforeRetry = fresh.History.Count;
                fresh.Accept(memberId);
                foreach (var entry in fresh.History.Skip(beforeRetry))
                    TrackNewTaskHistory(entry);
                await _db.SaveChangesAsync(ct);
                return await EnsureAcceptedCalendarAndGetDtoAsync(fresh, ct);
            }

            throw;
        }
        return await EnsureAcceptedCalendarAndGetDtoAsync(task, ct);
    }

    /// <summary>
    /// A history item is added to the aggregate's private navigation collection
    /// before EF has necessarily detected the relationship change. Normalize its
    /// state explicitly so SaveChanges inserts it rather than issuing an UPDATE
    /// against a row that does not exist yet.
    /// </summary>
    private void TrackNewTaskHistory(TaskHistoryEntry entry)
    {
        var tracked = _db.TaskHistory.Local.FirstOrDefault(h => h.Id == entry.Id);
        if (tracked is not null)
        {
            // The entity is new and has no database row. Reset any state inferred
            // from the navigation fix-up before marking it Added.
            _db.TaskHistory.Remove(tracked);
        }

        _db.TaskHistory.Add(entry);
    }

    /// <summary>
    /// Persist calendar backing after the task acceptance has committed. If the
    /// optional calendar write fails, keep the accepted task and return its
    /// persisted state; a later accept retry can attempt calendar backing again.
    /// </summary>
    private async Task<TaskDto> EnsureAcceptedCalendarAndGetDtoAsync(TaskItem task, CancellationToken ct)
    {
        try
        {
            await EnsureTaskCalendarEventAsync(task, ct);
            await _db.SaveChangesAsync(ct);
            return await ToDto(task, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex,
                "Task accepted but calendar backing could not be saved. TaskId={TaskId}; FamilyId={FamilyId}; MemberId={MemberId}",
                task.Id, task.FamilyId, _current.MemberId);

            // Do not return in-memory calendar flags from a failed save. Read
            // the committed task row so the client sees the authoritative status.
            var persisted = await _db.Tasks.AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == task.Id && t.FamilyId == task.FamilyId, ct);
            if (persisted is null)
                throw;
            return await ToDto(persisted, ct);
        }
    }


    /// <summary>
    /// Every accepted task has a native calendar entry linked back to the task.
    /// A planned time is preferred; otherwise use the due date as an all-day placeholder.
    /// </summary>
    private async Task EnsureTaskCalendarEventAsync(TaskItem task, CancellationToken ct)
    {
        var start = task.PlannedStartUtc ?? task.DueDate?.Date ?? DateTime.UtcNow.Date;
        var allDay = !task.PlannedStartUtc.HasValue;
        var end = task.PlannedEndUtc ??
            (task.PlannedStartUtc.HasValue
                ? task.PlannedStartUtc.Value.AddMinutes(task.EstimatedMinutes ?? 60)
                : (DateTime?)null);

        var ev = task.CalendarEventId is Guid eventId
            ? await _db.CalendarEvents.FirstOrDefaultAsync(e => e.Id == eventId && e.FamilyId == task.FamilyId, ct)
            : await _db.CalendarEvents.FirstOrDefaultAsync(e => e.LinkedTaskId == task.Id && e.FamilyId == task.FamilyId && !e.IsCancelled, ct);

        if (ev is null)
        {
            ev = CalendarEvent.Create(
                task.FamilyId, task.Title, start, _current.MemberId!.Value,
                end, allDay, linkedTaskId: task.Id, description: task.Description);
            _db.CalendarEvents.Add(ev);
        }
        else
        {
            ev.Update(task.Title, start, end, allDay, null, task.Description);
        }

        task.EnableCalendarBacking(ev.Id);
    }

    public async Task<TaskDto> Handle(DeclineTaskCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        var task = await GetTaskForFamily(cmd.TaskId, ct);
        task.Decline(_current.MemberId!.Value, cmd.ReasonId, cmd.Note);

        string? dlTitle = null;
        string? dlBody = null;
        if (task.CreatedByMemberId != _current.MemberId)
        {
            dlTitle = $"Declined: {task.Title}";
            dlBody = string.IsNullOrWhiteSpace(cmd.Note) ? "Task was declined." : cmd.Note;
            _db.Notifications.Add(Notification.Create(
                _current.FamilyId!.Value,
                task.CreatedByMemberId,
                NotificationType.TaskDeclined,
                dlTitle,
                dlBody,
                task.Id,
                "Task"));
        }

        await _db.SaveChangesAsync(ct);
        if (dlTitle is not null && dlBody is not null)
            await TryPushAsync(task.CreatedByMemberId, dlTitle, dlBody, task.Id, "Task", ct);
        return await ToDto(task, ct);
    }

    public async Task<TaskDto> Handle(StartTaskCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        var task = await GetTaskForFamily(cmd.TaskId, ct);

        // Starting work appends BOTH a history row and a time segment to the
        // aggregate's private collections. Register those rows explicitly so
        // EF cannot interpret either new child as an UPDATE to a missing row.
        var historyBefore = task.History.Count;
        var segmentsBefore = task.TimeSegments.Count;
        task.Start(_current.MemberId!.Value);

        foreach (var entry in task.History.Skip(historyBefore))
            TrackNewTaskHistory(entry);
        foreach (var segment in task.TimeSegments.Skip(segmentsBefore))
            TrackNewTaskTimeSegment(segment);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            foreach (var entry in ex.Entries)
            {
                var key = entry.Metadata.FindPrimaryKey();
                var keyValues = key is null
                    ? "unknown"
                    : string.Join(", ", key.Properties.Select(p =>
                        $"{p.Name}={entry.Property(p.Name).CurrentValue ?? entry.Property(p.Name).OriginalValue ?? "null"}"));
                _logger.LogError(ex,
                    "Task start concurrency conflict. Entity={EntityType}; State={EntityState}; Key={EntityKey}; TaskId={TaskId}; FamilyId={FamilyId}; MemberId={MemberId}",
                    entry.Metadata.ClrType.Name, entry.State, keyValues, task.Id, task.FamilyId, _current.MemberId);
            }
            throw;
        }

        return await ToDto(task, ct);
    }

    private void TrackNewTaskTimeSegment(TaskTimeSegment segment)
    {
        var tracked = _db.TaskTimeSegments.Local.FirstOrDefault(s => s.Id == segment.Id);
        if (tracked is not null)
            _db.TaskTimeSegments.Remove(tracked);
        _db.TaskTimeSegments.Add(segment);
    }

}
