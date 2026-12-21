using Microsoft.Extensions.Logging;
using FamilyOS.Application.Common;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Conditions;
using FamilyOS.Domain.Notifications;
using FamilyOS.Domain.Finance;
using FamilyOS.Domain.Tasks;
using FamilyOS.Domain.TimeIntelligence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Application.Tasks;

public partial class TaskCommandHandlers :
    IRequestHandler<CreateTaskCommand, TaskDto>,
    IRequestHandler<CreateRecurrenceCommand, RecurrenceDto>,
    IRequestHandler<GetRecurrencesQuery, List<RecurrenceDto>>,
    IRequestHandler<DeactivateRecurrenceCommand, RecurrenceDto>,
    IRequestHandler<ResumeRecurrenceCommand, RecurrenceDto>,
    IRequestHandler<UpdateRecurrenceCommand, RecurrenceDto>,
    IRequestHandler<AssignTaskCommand, TaskDto>,
    IRequestHandler<AcceptTaskCommand, TaskDto>,
    IRequestHandler<DeclineTaskCommand, TaskDto>,
    IRequestHandler<StartTaskCommand, TaskDto>,
    IRequestHandler<PauseTaskCommand, TaskDto>,
    IRequestHandler<ResumeTaskCommand, TaskDto>,
    IRequestHandler<CompleteTaskCommand, TaskDto>,
    IRequestHandler<DeferTaskCommand, TaskDto>,
    IRequestHandler<CancelTaskCommand, TaskDto>,
    IRequestHandler<SkipTaskCommand, TaskDto>,
    IRequestHandler<ReassignTaskCommand, TaskDto>,
    IRequestHandler<GetTaskQuery, TaskDto>,
    IRequestHandler<GetMyTasksQuery, List<TaskDto>>,
    IRequestHandler<GetCreatedByMeTasksQuery, List<TaskDto>>,
    IRequestHandler<GetFamilyTasksQuery, List<TaskDto>>,
    IRequestHandler<GetTaskHistoryQuery, List<TaskHistoryDto>>,
    IRequestHandler<UpdateTaskDetailsCommand, TaskDto>,
    IRequestHandler<SetPlannedTimesCommand, TaskDto>
{
    public async Task<bool> Handle(DeleteTaskCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureCanAssign();

        var task = await GetTaskForFamily(cmd.TaskId, ct);
        if (task.CalendarEventId is Guid eventId)
        {
            var linkedEvent = await _db.CalendarEvents.FirstOrDefaultAsync(
                e => e.Id == eventId && e.FamilyId == _current.FamilyId, ct);
            if (linkedEvent is not null)
                linkedEvent.SoftDelete();
        }
        else
        {
            var linkedEvents = await _db.CalendarEvents
                .Where(e => e.LinkedTaskId == task.Id && e.FamilyId == _current.FamilyId)
                .ToListAsync(ct);
            foreach (var linkedEvent in linkedEvents)
                linkedEvent.SoftDelete();
        }

        task.SoftDelete();
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation(
            "Task deleted. TaskId={TaskId}; FamilyId={FamilyId}; DeletedByMemberId={MemberId}",
            task.Id, task.FamilyId, _current.MemberId);
        return true;
    }

    public async Task<TaskDto> Handle(PauseTaskCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        var task = await GetTaskForFamily(cmd.TaskId, ct);
        task.Pause(_current.MemberId!.Value);
        await _db.SaveChangesAsync(ct);
        return await ToDto(task, ct);
    }

    public async Task<TaskDto> Handle(ResumeTaskCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        var task = await GetTaskForFamily(cmd.TaskId, ct);
        task.Resume(_current.MemberId!.Value);
        await _db.SaveChangesAsync(ct);
        return await ToDto(task, ct);
    }

    public async Task<TaskDto> Handle(CompleteTaskCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        var task = await GetTaskForFamily(cmd.TaskId, ct);
        var historyBefore = task.History.Count;
        task.Complete(_current.MemberId!.Value);

        // Completion closes the active time segment and appends a history row.
        // Register the new history row explicitly, matching the accept/start paths.
        foreach (var entry in task.History.Skip(historyBefore))
            TrackNewTaskHistory(entry);

        var actualMinutes = task.TimeSegments
            .Where(s => s.EndedAtUtc.HasValue)
            .Sum(s => s.DurationMinutes);
        if (actualMinutes > 0)
        {
            var category = task.Category ?? "General";
            _db.TaskTimingRecords.Add(TaskTimingRecord.Create(
                _current.FamilyId!.Value, category, actualMinutes,
                _current.MemberId!.Value, task.Title.ToLowerInvariant(), task.Id));
        }

        await TrySpawnNextOccurrenceAsync(task, ct);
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
                    "Task complete concurrency conflict. Entity={EntityType}; State={EntityState}; Key={EntityKey}; TaskId={TaskId}; FamilyId={FamilyId}; MemberId={MemberId}",
                    entry.Metadata.ClrType.Name, entry.State, keyValues, task.Id, task.FamilyId, _current.MemberId);
            }
            throw;
        }
        return await ToDto(task, ct);
    }

    public async Task<TaskDto> Handle(SetTaskRewardCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        if (_current.Role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only an adult can configure chore rewards.");
        if (cmd.RewardStars < 0 || cmd.RewardStars > 1_000_000)
            throw new ValidationException("RewardStars", "Reward must be between 0 and 1,000,000 Stars.");
        var task = await GetTaskForFamily(cmd.TaskId, ct);
        if (task.AssigneeMemberId is not Guid assigneeId)
            throw new BusinessRuleException("Assign the chore before configuring its reward.");
        var assigneeRole = await _db.FamilyMembers.AsNoTracking()
            .Where(member => member.FamilyId == task.FamilyId && member.Id == assigneeId)
            .Select(member => (FamilyRole?)member.Role)
            .FirstOrDefaultAsync(ct);
        if (assigneeRole is not (FamilyRole.Child or FamilyRole.Teen))
            throw new BusinessRuleException("Star rewards can only be assigned to a child or teen.");
        task.SetRewardStars(cmd.RewardStars);
        await _db.SaveChangesAsync(ct);
        return await ToDto(task, ct);
    }

    public async Task<TaskDto> Handle(SubmitTaskForApprovalCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        var task = await GetTaskForFamily(cmd.TaskId, ct);
        var historyBefore = task.History.Count;
        task.SubmitForApproval(_current.MemberId!.Value);
        foreach (var entry in task.History.Skip(historyBefore))
            TrackNewTaskHistory(entry);

        var adultMemberIds = await _db.FamilyMembers.AsNoTracking()
            .Where(member => member.FamilyId == task.FamilyId && member.IsActive &&
                (member.Role == FamilyRole.Owner || member.Role == FamilyRole.Adult))
            .Select(member => member.Id)
            .ToListAsync(ct);
        foreach (var adultId in adultMemberIds)
        {
            _db.Notifications.Add(Notification.Create(
                task.FamilyId, adultId, NotificationType.Info,
                $"Chore needs approval: {task.Title}",
                $"A child submitted this chore for its {task.RewardStars}-Star reward.",
                task.Id, "Task"));
        }
        await _db.SaveChangesAsync(ct);
        foreach (var adultId in adultMemberIds)
            await TryPushAsync(adultId, $"Chore needs approval: {task.Title}",
                $"A child submitted this chore for its {task.RewardStars}-Star reward.", task.Id, "Task", ct);
        return await ToDto(task, ct);
    }

    public async Task<TaskDto> Handle(ApproveTaskRewardCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        if (_current.Role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only an adult can approve a chore reward.");

        var task = await GetTaskForFamily(cmd.TaskId, ct);
        if (task.AssigneeMemberId is not Guid childMemberId || task.RewardStars <= 0)
            throw new BusinessRuleException("This task has no assigned Star reward.");
        if (task.Status != FamilyTaskStatus.AwaitingApproval)
            throw new BusinessRuleException("This chore is not awaiting approval.");

        var wallet = await _db.BudgetEnvelopes
            .Include(envelope => envelope.Ledger)
            .FirstOrDefaultAsync(envelope =>
                envelope.FamilyId == _current.FamilyId &&
                envelope.OwnerMemberId == childMemberId &&
                envelope.Status == EnvelopeStatus.Active, ct);
        if (wallet is null || wallet.Currency != FinanceCurrency.Stars)
            throw new BusinessRuleException("The child's Star wallet is not available.");

        var historyBefore = task.History.Count;
        task.ApproveReward(_current.MemberId!.Value);
        foreach (var entry in task.History.Skip(historyBefore))
            TrackNewTaskHistory(entry);

        // The unique ledger ExternalRef is the final idempotency guard. Task
        // completion and the reward credit are persisted in the same SaveChanges
        // transaction, so a failed/duplicate credit cannot complete the chore.
        wallet.ReceiveTaskReward(task.RewardStars, _current.MemberId!.Value, task.Id);
        var actualMinutes = task.TimeSegments
            .Where(segment => segment.EndedAtUtc.HasValue)
            .Sum(segment => segment.DurationMinutes);
        if (actualMinutes > 0)
        {
            _db.TaskTimingRecords.Add(TaskTimingRecord.Create(
                task.FamilyId, task.Category ?? "General", actualMinutes,
                childMemberId, task.Title.ToLowerInvariant(), task.Id));
        }
        await TrySpawnNextOccurrenceAsync(task, ct);
        _db.Notifications.Add(Notification.Create(
            task.FamilyId, childMemberId, NotificationType.Info,
            $"Chore approved: {task.Title}",
            $"You earned {task.RewardStars} Stars!", task.Id, "Task"));
        await _db.SaveChangesAsync(ct);
        await TryPushAsync(childMemberId, $"Chore approved: {task.Title}",
            $"You earned {task.RewardStars} Stars!", task.Id, "Task", ct);
        return await ToDto(task, ct);
    }

    public async Task<TaskDto> Handle(DeferTaskCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        var task = await GetTaskForFamily(cmd.TaskId, ct);
        var newDue = DateTime.UtcNow.Date.AddDays(1);
        task.Defer(_current.MemberId!.Value, newDue, cmd.Note);
        await _db.SaveChangesAsync(ct);
        return await ToDto(task, ct);
    }

    public async Task<TaskDto> Handle(CancelTaskCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureCanAssign();
        var task = await GetTaskForFamily(cmd.TaskId, ct);
        task.Cancel(_current.MemberId!.Value, cmd.Reason);
        await _db.SaveChangesAsync(ct);
        return await ToDto(task, ct);
    }

    public async Task<TaskDto> Handle(SkipTaskCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuthenticated();
        var task = await GetTaskForFamily(cmd.TaskId, ct);
        var isAssignee = task.AssigneeMemberId == _current.MemberId;
        var isAdult = _current.Role is FamilyRole.Owner or FamilyRole.Adult;
        if (!isAssignee && !isAdult)
            throw new ForbiddenException("Only the assignee or an adult can skip a task occurrence.");
        task.Skip(_current.MemberId!.Value, cmd.Note);
        await TrySpawnNextOccurrenceAsync(task, ct);
        await _db.SaveChangesAsync(ct);
        return await ToDto(task, ct);
    }

    public async Task<TaskDto> Handle(ReassignTaskCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureCanAssign();
        var task = await GetTaskForFamily(cmd.TaskId, ct);
        if (task.DueDate is null)
            throw new ValidationException("DueDate", "Set a due date before reassigning this task.");
        await EnsureMemberInFamily(cmd.NewAssigneeMemberId, ct);
        task.Reassign(cmd.NewAssigneeMemberId, _current.MemberId!.Value);
        await _db.SaveChangesAsync(ct);
        return await ToDto(task, ct);
    }

    public async Task<TaskDto> Handle(GetTaskQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuthenticated();
        var task = await GetTaskForFamily(query.TaskId, ct);
        EnsureCanViewTask(task);
        return await ToDto(task, ct);
    }

    public async Task<List<TaskDto>> Handle(GetMyTasksQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuthenticated();
        var q = _db.Tasks.AsNoTracking().Where(t => t.FamilyId == _current.FamilyId && t.AssigneeMemberId == _current.MemberId);
        if (query.Status.HasValue) q = q.Where(t => t.Status == query.Status);
        var list = await q.OrderByDescending(t => t.CreatedAtUtc).ToListAsync(ct);
        var result = new List<TaskDto>();
        foreach (var t in list) result.Add(await ToDto(t, ct));
        return result;
    }

    public async Task<List<TaskDto>> Handle(GetCreatedByMeTasksQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuthenticated();
        var q = _db.Tasks.AsNoTracking()
            .Where(t => t.FamilyId == _current.FamilyId && t.CreatedByMemberId == _current.MemberId);
        if (query.Status.HasValue) q = q.Where(t => t.Status == query.Status);
        var list = await q.OrderByDescending(t => t.CreatedAtUtc).ToListAsync(ct);
        var result = new List<TaskDto>();
        foreach (var task in list) result.Add(await ToDto(task, ct));
        return result;
    }

    public async Task<List<TaskDto>> Handle(GetFamilyTasksQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuthenticated();
        if (_current.Role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only Adults/Owners can view household-wide tasks.");
        var q = _db.Tasks.AsNoTracking().Where(t => t.FamilyId == _current.FamilyId);
        if (query.Status.HasValue) q = q.Where(t => t.Status == query.Status);
        var list = await q.OrderByDescending(t => t.CreatedAtUtc).ToListAsync(ct);
        var result = new List<TaskDto>();
        foreach (var t in list) result.Add(await ToDto(t, ct));
        return result;
    }

    public async Task<List<TaskHistoryDto>> Handle(GetTaskHistoryQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuthenticated();
        var task = await GetTaskForFamily(query.TaskId, ct);
        EnsureCanViewTask(task);
        var actorIds = task.History.Select(h => h.ActorMemberId).Where(id => id != Guid.Empty).Distinct().ToList();
        var actorNames = await _db.FamilyMembers.AsNoTracking()
            .Where(m => m.FamilyId == _current.FamilyId && actorIds.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, m => m.DisplayName, ct);
        return task.History.OrderBy(h => h.TimestampUtc)
            .Select(h => new TaskHistoryDto(
                h.Id, h.Status, h.ActorMemberId,
                h.ActorMemberId == Guid.Empty ? "FamilyOS" :
                    actorNames.GetValueOrDefault(h.ActorMemberId, "Family member"),
                h.Detail, h.TimestampUtc))
            .ToList();
    }

    public async Task<TaskDto> Handle(UpdateTaskDetailsCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureCanAssign();
        var task = await GetTaskForFamily(cmd.TaskId, ct);
        task.UpdateDetails(cmd.Title, cmd.Description, cmd.Category);
        if (cmd.Priority.HasValue)
            task.SetPriority(cmd.Priority.Value);
        if (cmd.ClearDueDate)
        {
            if (task.AssigneeMemberId.HasValue)
                throw new ValidationException("DueDate", "A task must keep its due date while it is assigned. Unassign it before clearing the date.");
            task.SetDueDate(null);
        }
        else if (cmd.DueDate.HasValue)
            task.SetDueDate(cmd.DueDate);
        await _db.SaveChangesAsync(ct);
        return await ToDto(task, ct);
    }

    public async Task<TaskDto> Handle(SetPlannedTimesCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuthenticated();
        var task = await GetTaskForFamily(cmd.TaskId, ct);
        var canManageSchedule = _current.Role is FamilyRole.Owner or FamilyRole.Adult
            || task.AssigneeMemberId == _current.MemberId;
        if (!canManageSchedule)
            throw new ForbiddenException("Only Adults/Owners or the assigned member can change planned task times.");

        static DateTime? ParseTime(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            if (TimeOnly.TryParse(s, out var to))
                return DateTime.UtcNow.Date.Add(to.ToTimeSpan());
            if (DateTime.TryParse(s, out var dt))
                return DateTime.SpecifyKind(dt, DateTimeKind.Utc);
            return null;
        }
        task.SetPlannedTimes(ParseTime(cmd.PlannedStartTime), ParseTime(cmd.PlannedEndTime), cmd.EstimatedDurationMinutes);
        if (task.Status is FamilyTaskStatus.Accepted or FamilyTaskStatus.InProgress or FamilyTaskStatus.Paused or FamilyTaskStatus.Deferred)
            await EnsureTaskCalendarEventAsync(task, ct);
        await _db.SaveChangesAsync(ct);
        return await ToDto(task, ct);
    }

    private async Task TrySpawnNextOccurrenceAsync(TaskItem task, CancellationToken ct)
    {
        if (task.RecurrenceDefinitionId is not Guid rid) return;
        var def = await _db.RecurrenceDefinitions.FirstOrDefaultAsync(r => r.Id == rid && r.FamilyId == _current.FamilyId, ct);
        if (def is null || !def.IsActive) return;

        if (def.DefaultAssigneeMemberId is Guid defaultAssigneeId)
        {
            var assigneeIsActiveInFamily = await _db.FamilyMembers.AnyAsync(member =>
                member.Id == defaultAssigneeId
                && member.FamilyId == _current.FamilyId
                && member.IsActive, ct);
            if (!assigneeIsActiveInFamily)
                def.SetDefaultAssignee(null);
        }

        var next = def.GenerateInstance(_current.MemberId!.Value);
        _db.Tasks.Add(next);
        if (next.AssigneeMemberId is Guid aid && aid != _current.MemberId)
        {
            _db.Notifications.Add(Notification.Create(
                _current.FamilyId!.Value, aid, NotificationType.TaskAssigned,
                $"Assigned: {next.Title}", "Next occurrence of a recurring task.", next.Id, "Task"));
        }
    }

    /// <summary>
    /// Mutation paths need History and TimeSegments loaded so domain methods that
    /// append to the private collections do not confuse EF change tracking
    /// (empty unloaded collection + new children was producing Modified history
    /// rows and DbUpdateConcurrencyException on accept).
    /// </summary>
    private async Task<TaskItem> GetTaskForFamily(Guid taskId, CancellationToken ct) =>
        await _db.Tasks
            .Include(t => t.History)
            .Include(t => t.TimeSegments)
            .FirstOrDefaultAsync(t => t.Id == taskId && t.FamilyId == _current.FamilyId, ct)
        ?? throw new NotFoundException("Task", taskId);

    private void EnsureCanViewTask(TaskItem task)
    {
        if (_current.Role is not (FamilyRole.Owner or FamilyRole.Adult)
            && task.AssigneeMemberId != _current.MemberId
            && task.CreatedByMemberId != _current.MemberId)
        {
            throw new ForbiddenException("You can only view tasks assigned to you or created by you.");
        }
    }

    private async Task EnsureMemberInFamily(Guid memberId, CancellationToken ct)
    {
        var ok = await _db.FamilyMembers.AnyAsync(m => m.Id == memberId && m.FamilyId == _current.FamilyId && m.IsActive, ct);
        if (!ok) throw new NotFoundException("FamilyMember", memberId);
    }

    private void EnsureAuthenticated()
    {
        if (_current.MemberId is null || _current.FamilyId is null)
            throw new UnauthorizedException("Not authenticated.");
    }

    private void EnsureCanAssign()
    {
        EnsureAuthenticated();
        if (_current.Role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only Adults/Owners can assign tasks.");
    }

    private static RecurrenceDto ToRecurrenceDto(RecurrenceDefinition d) =>
        new(d.Id, d.Title, d.Description, d.Frequency, d.Interval, d.DayOfWeek,
            d.DefaultAssigneeMemberId, d.DeclinePolicy, d.IsActive, d.NextOccurrenceUtc, d.Category, d.PreferredTime,
            d.DayOfMonth);

    private async Task<TaskDto> ToDto(TaskItem t, CancellationToken ct)
    {
        string? assigneeName = null;
        if (t.AssigneeMemberId is Guid assigneeId)
        {
            assigneeName = await _db.FamilyMembers.AsNoTracking()
                .Where(member => member.FamilyId == t.FamilyId && member.Id == assigneeId)
                .Select(member => member.DisplayName)
                .FirstOrDefaultAsync(ct);
        }

        var familyId = t.FamilyId;
        var creatorId = t.CreatedByMemberId;
        var creatorName = await _db.FamilyMembers.AsNoTracking()
            .Where(member => member.FamilyId == familyId && member.Id == creatorId)
            .Select(member => member.DisplayName)
            .FirstOrDefaultAsync(ct);

        string? freq = null;
        bool isRecurring = t.RecurrenceDefinitionId.HasValue;
        if (t.RecurrenceDefinitionId is Guid rid)
        {
            var f = await _db.RecurrenceDefinitions.AsNoTracking()
                .Where(r => r.Id == rid)
                .Select(r => (RecurrenceFrequency?)r.Frequency)
                .FirstOrDefaultAsync(ct);
            freq = f?.ToString();
        }

        var actual = t.TimeSegments.Where(s => s.EndedAtUtc.HasValue).Sum(s => s.DurationMinutes);
        int? actualOrNull = actual > 0 ? actual : null;
        int? variance = null;
        if (t.EstimatedMinutes is int est && actualOrNull is int act)
            variance = act - est;
        string? plannedStart = t.PlannedStartUtc?.ToUniversalTime().ToString("O");
        string? plannedEnd = t.PlannedEndUtc?.ToUniversalTime().ToString("O");

        return new TaskDto(
            t.Id, t.Title, t.Description, t.Status, t.Priority,
            t.AssigneeMemberId, assigneeName, t.DueDate,
            t.EstimatedMinutes, actualOrNull, t.Category,
            t.CalendarBacked, t.CreatedAtUtc, t.IsOverdue(),
            plannedStart, plannedEnd, variance,
            t.RecurrenceDefinitionId, isRecurring, freq, t.CreatedByMemberId, creatorName, t.RewardStars);
    }
}
