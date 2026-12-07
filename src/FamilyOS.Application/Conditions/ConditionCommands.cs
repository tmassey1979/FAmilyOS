using FamilyOS.Application.Common;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Calendar;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Conditions;
using FamilyOS.Domain.Notifications;
using FamilyOS.Domain.Procurement;
using FamilyOS.Domain.Requests;
using FamilyOS.Domain.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Application.Conditions;

public record ConditionDto(
    Guid Id,
    Guid? RequestId,
    Guid? TaskId,
    string Name,
    string? Description,
    ConditionType Type,
    ConditionStatus Status,
    ConditionLogic LogicGroup,
    int GroupOrder,
    DateTime? DeadlineUtc,
    Guid? SatisfiedByMemberId,
    DateTime? SatisfiedAtUtc);

public record GetConditionsForRequestQuery(Guid RequestId) : IRequest<List<ConditionDto>>;
public record GetPendingConditionsQuery() : IRequest<List<ConditionDto>>;

public record CreateConditionCommand(
    string Name,
    ConditionType Type,
    Guid? RequestId,
    Guid? TaskId,
    string? Description,
    DateTime? DeadlineUtc,
    ConditionLogic LogicGroup,
    int GroupOrder) : IRequest<ConditionDto>;

public record SatisfyConditionCommand(Guid ConditionId) : IRequest<ConditionDto>;
public record FailConditionCommand(Guid ConditionId, string? Reason) : IRequest<ConditionDto>;
public record CancelConditionCommand(Guid ConditionId) : IRequest<ConditionDto>;

public class ConditionHandlers :
    IRequestHandler<GetConditionsForRequestQuery, List<ConditionDto>>,
    IRequestHandler<GetPendingConditionsQuery, List<ConditionDto>>,
    IRequestHandler<CreateConditionCommand, ConditionDto>,
    IRequestHandler<SatisfyConditionCommand, ConditionDto>,
    IRequestHandler<FailConditionCommand, ConditionDto>,
    IRequestHandler<CancelConditionCommand, ConditionDto>
{
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserService _current;

    public ConditionHandlers(IFamilyOsDbContext db, ICurrentUserService current)
    {
        _db = db;
        _current = current;
    }

    public async Task<List<ConditionDto>> Handle(GetConditionsForRequestQuery query, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        var request = await _db.Requests.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == query.RequestId && r.FamilyId == familyId, ct)
            ?? throw new NotFoundException("Request", query.RequestId);
        if (request.RequesterMemberId != memberId && role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new NotFoundException("Request", query.RequestId);

        var list = await _db.Conditions.AsNoTracking()
            .Where(c => c.FamilyId == familyId && c.RequestId == query.RequestId)
            .OrderBy(c => c.GroupOrder).ThenBy(c => c.CreatedAtUtc)
            .ToListAsync(ct);
        return list.Select(ToDto).ToList();
    }

    public async Task<List<ConditionDto>> Handle(GetPendingConditionsQuery query, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        var queryable = _db.Conditions.AsNoTracking()
            .Where(c => c.FamilyId == familyId && c.Status == ConditionStatus.Pending);

        if (role is FamilyRole.Child or FamilyRole.Teen)
        {
            queryable = queryable.Where(c =>
                (c.RequestId.HasValue && _db.Requests.Any(r =>
                    r.Id == c.RequestId.Value && r.FamilyId == familyId && r.RequesterMemberId == memberId))
                || (c.TaskId.HasValue && _db.Tasks.Any(t =>
                    t.Id == c.TaskId.Value && t.FamilyId == familyId && t.AssigneeMemberId == memberId)));
        }

        var list = await queryable
            .OrderBy(c => c.DeadlineUtc).ThenBy(c => c.CreatedAtUtc)
            .ToListAsync(ct);
        return list.Select(ToDto).ToList();
    }

    public async Task<ConditionDto> Handle(CreateConditionCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        if (role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only Adults/Owners can create conditions.");

        if (cmd.RequestId.HasValue)
        {
            var exists = await _db.Requests.AnyAsync(
                r => r.Id == cmd.RequestId && r.FamilyId == familyId, ct);
            if (!exists) throw new NotFoundException("Request", cmd.RequestId.Value);
        }

        if (cmd.Type == ConditionType.TaskCompletion && !cmd.TaskId.HasValue)
            throw new ValidationException("TaskId", "A task-completion condition must reference a task.");

        if (cmd.TaskId.HasValue)
        {
            var taskExists = await _db.Tasks.AnyAsync(
                t => t.Id == cmd.TaskId.Value && t.FamilyId == familyId, ct);
            if (!taskExists) throw new NotFoundException("Task", cmd.TaskId.Value);
        }

        var condition = Condition.Create(
            familyId,
            cmd.Name,
            cmd.Type,
            cmd.RequestId,
            cmd.TaskId,
            cmd.Description,
            cmd.DeadlineUtc,
            cmd.LogicGroup,
            cmd.GroupOrder);

        _db.Conditions.Add(condition);
        await _db.SaveChangesAsync(ct);
        return ToDto(condition);
    }

    public async Task<ConditionDto> Handle(SatisfyConditionCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        var condition = await GetOwned(cmd.ConditionId, familyId, ct);

        if (condition.Type == ConditionType.Approval
            && role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only Adults/Owners can satisfy approval conditions.");

        if (condition.Type == ConditionType.TaskCompletion)
        {
            if (!condition.TaskId.HasValue)
                throw new ValidationException("TaskId", "A task-completion condition must reference a task.");

            var task = await _db.Tasks.FirstOrDefaultAsync(
                t => t.Id == condition.TaskId.Value && t.FamilyId == familyId, ct)
                ?? throw new NotFoundException("Task", condition.TaskId.Value);

            if (task.Status != FamilyTaskStatus.Completed)
                throw new ForbiddenException("The linked task must be completed before this condition can be satisfied.");

            var isAdult = role is FamilyRole.Owner or FamilyRole.Adult;
            if (!isAdult && task.AssigneeMemberId != memberId)
                throw new ForbiddenException("Only the assigned member or an Adult/Owner can satisfy this task-completion condition.");
        }

        condition.Satisfy(memberId);

        if (condition.RequestId.HasValue)
        {
            var requestId = condition.RequestId.Value;
            var linkedConditions = await _db.Conditions
                .Where(c => c.RequestId == requestId && c.FamilyId == familyId)
                .OrderBy(c => c.GroupOrder)
                .ThenBy(c => c.CreatedAtUtc)
                .ToListAsync(ct);

            // Each GroupOrder is a condition group. Groups are ANDed together;
            // conditions inside an Any group are ORed, otherwise all must pass.
            var allGroupsSatisfied = linkedConditions.Count > 0 && linkedConditions
                .GroupBy(c => c.GroupOrder)
                .All(group => group.First().LogicGroup == ConditionLogic.Any
                    ? group.Any(x => x.Status == ConditionStatus.Satisfied)
                    : group.All(x => x.Status == ConditionStatus.Satisfied));

            if (allGroupsSatisfied)
            {
                var request = await _db.Requests
                    .Include(r => r.History)
                    .FirstOrDefaultAsync(r => r.Id == requestId && r.FamilyId == familyId, ct);
                if (request is { Status: RequestStatus.ConditionallyApproved })
                {
                    request.PromoteFromConditions(memberId);
                    EnqueueProcurementFromRequest(request, memberId);
                    ScheduleCalendarFromRequest(request, memberId);
                }
            }
        }

        await _db.SaveChangesAsync(ct);
        return ToDto(condition);
    }

    public async Task<ConditionDto> Handle(FailConditionCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        if (role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only Adults/Owners can fail conditions.");

        var condition = await GetOwned(cmd.ConditionId, familyId, ct);
        condition.Fail(cmd.Reason);
        await _db.SaveChangesAsync(ct);
        return ToDto(condition);
    }

    public async Task<ConditionDto> Handle(CancelConditionCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        if (role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only Adults/Owners can cancel conditions.");

        var condition = await GetOwned(cmd.ConditionId, familyId, ct);
        condition.Cancel();
        await _db.SaveChangesAsync(ct);
        return ToDto(condition);
    }

    private void ScheduleCalendarFromRequest(Request request, Guid actorMemberId)
    {
        if (request.Type is not (RequestTypeCode.Ride or RequestTypeCode.School or RequestTypeCode.Medical))
            return;

        var answers = request.GetAnswers();
        string? location = null;
        if (answers.TryGetValue("location", out var loc) && loc is not null)
            location = loc.ToString();
        else if (answers.TryGetValue("where", out var wh) && wh is not null)
            location = wh.ToString();
        else if (answers.TryGetValue("pickup", out var pu) && pu is not null)
            location = pu.ToString();

        var start = request.NeededByUtc ?? DateTime.UtcNow.AddHours(2);
        if (answers.TryGetValue("when", out var whenObj) && whenObj is not null
            && DateTime.TryParse(whenObj.ToString(), out var parsed))
            start = parsed.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(parsed, DateTimeKind.Utc)
                : parsed.ToUniversalTime();

        var end = start.AddHours(request.Type == RequestTypeCode.Ride ? 1 : 2);
        var titlePrefix = request.Type switch
        {
            RequestTypeCode.Ride => "Ride: ",
            RequestTypeCode.School => "School: ",
            RequestTypeCode.Medical => "Medical: ",
            _ => ""
        };

        _db.CalendarEvents.Add(CalendarEvent.Create(
            request.FamilyId,
            titlePrefix + request.Title,
            start,
            actorMemberId,
            endUtc: end,
            allDay: false,
            location: location,
            linkedTaskId: null,
            linkedRequestId: request.Id));

        if (request.RequesterMemberId != actorMemberId)
        {
            _db.Notifications.Add(Notification.Create(
                request.FamilyId,
                request.RequesterMemberId,
                NotificationType.CalendarReminder,
                $"On calendar: {request.Title}",
                $"Scheduled for {start:u}" + (location is null ? "" : $" · {location}"),
                request.Id,
                "Calendar"));
        }
    }

    private void EnqueueProcurementFromRequest(Request request, Guid actorMemberId)
    {
        if (request.Type is not (RequestTypeCode.Grocery or RequestTypeCode.Purchase or RequestTypeCode.SnackFood))
            return;

        var category = request.Type switch
        {
            RequestTypeCode.Grocery => "Grocery",
            RequestTypeCode.SnackFood => "Snack",
            _ => "Purchase"
        };

        var answers = request.GetAnswers();
        string? store = null;
        if (answers.TryGetValue("store", out var storeObj) && storeObj is not null)
            store = storeObj.ToString();
        else if (answers.TryGetValue("preferredStore", out var ps) && ps is not null)
            store = ps.ToString();

        var itemNames = new List<string>();
        if (answers.TryGetValue("items", out var itemsObj) && itemsObj is not null)
        {
            var raw = itemsObj.ToString() ?? "";
            foreach (var part in raw.Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (!string.IsNullOrWhiteSpace(part))
                    itemNames.Add(part);
        }

        if (itemNames.Count == 0)
        {
            foreach (var part in request.Title.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (!string.IsNullOrWhiteSpace(part))
                    itemNames.Add(part);
        }

        if (itemNames.Count == 0)
            itemNames.Add(request.Title);

        for (var i = 0; i < itemNames.Count; i++)
        {
            var name = itemNames[i];
            var est = i == 0 ? request.Amount : null;
            _db.ProcurementItems.Add(ProcurementItem.Create(
                request.FamilyId,
                name,
                actorMemberId,
                requestId: request.Id,
                category: category,
                quantity: 1,
                estimatedPrice: est,
                preferredStore: store));
        }

        if (request.RequesterMemberId != actorMemberId)
        {
            _db.Notifications.Add(Notification.Create(
                request.FamilyId,
                request.RequesterMemberId,
                NotificationType.ProcurementChanged,
                $"On shopping list: {request.Title}",
                $"{itemNames.Count} item(s) added to the family procurement queue.",
                request.Id,
                "Procurement"));
        }
    }

    private async Task<Condition> GetOwned(Guid id, Guid familyId, CancellationToken ct) =>
        await _db.Conditions.FirstOrDefaultAsync(c => c.Id == id && c.FamilyId == familyId, ct)
        ?? throw new NotFoundException("Condition", id);

    private static ConditionDto ToDto(Condition c) =>
        new(c.Id, c.RequestId, c.TaskId, c.Name, c.Description, c.Type, c.Status,
            c.LogicGroup, c.GroupOrder, c.DeadlineUtc, c.SatisfiedByMemberId, c.SatisfiedAtUtc);
}
