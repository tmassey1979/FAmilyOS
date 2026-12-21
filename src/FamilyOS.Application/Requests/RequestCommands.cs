using FamilyOS.Application.Common;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Approvals;
using FamilyOS.Domain.Calendar;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Execution;
using FamilyOS.Domain.Family;
using FamilyOS.Domain.Notifications;
using FamilyOS.Domain.Procurement;
using FamilyOS.Domain.Requests;
using FamilyOS.Domain.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Application.Requests;

public record PendingQuestionDto(Guid Id, string QuestionText, bool IsAnswered, string? Answer);

public record RequestHistoryDto(
    Guid Id, RequestStatus Status, Guid ActorMemberId, string ActorName, string Detail, DateTime TimestampUtc);

public record RequestDto(
    Guid Id, RequestTypeCode Type, RequestStatus Status, string Title, string? Summary,
    decimal? Amount, DateTime? NeededByUtc, Guid RequesterMemberId, string RequesterName,
    Guid? CurrentApproverMemberId, string? DenialReason, DateTime CreatedAtUtc,
    Dictionary<string, object?> Answers, Guid? ExecutionPlanId,
    List<PendingQuestionDto> PendingQuestions,
    Guid? RecipientMemberId = null,
    string? RecipientName = null,
    string? CurrentApproverName = null);

public record RequestTypeDto(Guid Id, RequestTypeCode Code, string Name, string? Description, List<QuestionDefinition> Questions);

public record CreateRequestCommand(
    RequestTypeCode Type, string Title, Dictionary<string, object?> Answers,
    decimal? Amount, DateTime? NeededBy,
    Guid? RecipientMemberId = null
) : IRequest<RequestDto>;

public record UpdateDraftRequestCommand(
    Guid RequestId,
    string? Title,
    Dictionary<string, object?>? Answers,
    decimal? Amount,
    DateTime? NeededBy
) : IRequest<RequestDto>;

public record SubmitRequestCommand(Guid RequestId) : IRequest<RequestDto>;
public record AskQuestionCommand(Guid RequestId, string QuestionText) : IRequest<RequestDto>;
public record AnswerQuestionCommand(Guid RequestId, Guid QuestionId, string Answer) : IRequest<RequestDto>;
public record ApproveRequestCommand(Guid RequestId, bool Conditional = false) : IRequest<RequestDto>;
public record DenyRequestCommand(Guid RequestId, string Reason) : IRequest<RequestDto>;
public record CancelRequestCommand(Guid RequestId, string? Reason = null) : IRequest<RequestDto>;
public record GetRequestQuery(Guid RequestId) : IRequest<RequestDto>;
public record GetMyRequestsQuery() : IRequest<List<RequestDto>>;
/// <summary>Active requests addressed to the signed-in member (the recipient's inbox).</summary>
public record GetIncomingRequestsQuery() : IRequest<List<RequestDto>>;
public record GetRequestArchiveQuery() : IRequest<List<RequestDto>>;
public record GetApprovalQueueQuery() : IRequest<List<RequestDto>>;
public record GetRequestHistoryQuery(Guid RequestId) : IRequest<List<RequestHistoryDto>>;
public record GetRequestTypesQuery() : IRequest<List<RequestTypeDto>>;
public record EvaluatePolicyQuery(Guid RequestId) : IRequest<PolicyEvaluationResult>;

public record OverridePolicyCommand(
    Guid RequestId,
    bool Approve,
    string? Reason = null,
    bool Conditional = false
) : IRequest<RequestDto>;

public record GenerateExecutionPlanCommand(Guid RequestId) : IRequest<ExecutionPlanDto>;
public record GetExecutionPlanQuery(Guid PlanId) : IRequest<ExecutionPlanDto>;
public record CommitExecutionPlanCommand(Guid PlanId, List<Guid>? DeselectedItemIds) : IRequest<ExecutionPlanDto>;
public record ExecutionPlanDto(Guid Id, Guid RequestId, string Status, List<ExecutionItemDto> Items);
public record ExecutionItemDto(Guid Id, string Type, string Title, Guid? AssigneeMemberId, bool IsSelected, Guid? ResultingEntityId);

public class RequestCommandHandlers :
    IRequestHandler<CreateRequestCommand, RequestDto>,
    IRequestHandler<UpdateDraftRequestCommand, RequestDto>,
    IRequestHandler<SubmitRequestCommand, RequestDto>,
    IRequestHandler<AskQuestionCommand, RequestDto>,
    IRequestHandler<AnswerQuestionCommand, RequestDto>,
    IRequestHandler<ApproveRequestCommand, RequestDto>,
    IRequestHandler<DenyRequestCommand, RequestDto>,
    IRequestHandler<CancelRequestCommand, RequestDto>,
    IRequestHandler<GetRequestQuery, RequestDto>,
    IRequestHandler<GetMyRequestsQuery, List<RequestDto>>,
    IRequestHandler<GetIncomingRequestsQuery, List<RequestDto>>,
    IRequestHandler<GetRequestArchiveQuery, List<RequestDto>>,
    IRequestHandler<GetApprovalQueueQuery, List<RequestDto>>,
    IRequestHandler<GetRequestHistoryQuery, List<RequestHistoryDto>>,
    IRequestHandler<GetRequestTypesQuery, List<RequestTypeDto>>,
    IRequestHandler<EvaluatePolicyQuery, PolicyEvaluationResult>,
    IRequestHandler<OverridePolicyCommand, RequestDto>,
    IRequestHandler<GenerateExecutionPlanCommand, ExecutionPlanDto>,
    IRequestHandler<GetExecutionPlanQuery, ExecutionPlanDto>,
    IRequestHandler<CommitExecutionPlanCommand, ExecutionPlanDto>
{
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserService _current;

    public RequestCommandHandlers(IFamilyOsDbContext db, ICurrentUserService current)
    {
        _db = db;
        _current = current;
    }

    public async Task<RequestDto> Handle(CreateRequestCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();
        await EnsureToddlerRequestIsPresetAsync(cmd.Type, cmd.Title, cmd.Answers, ct);
        if (cmd.RecipientMemberId is Guid recipientId)
        {
            if (recipientId == _current.MemberId)
                throw new ValidationException("RecipientMemberId", "Choose someone else to send this request to.");
            // Never reveal whether a member exists in another household.
            var recipientIsActiveFamilyMember = await _db.FamilyMembers.AsNoTracking()
                .AnyAsync(m => m.Id == recipientId && m.FamilyId == _current.FamilyId && m.IsActive, ct);
            if (!recipientIsActiveFamilyMember)
                throw new ValidationException("RecipientMemberId", "Choose an active member of your family to send this request to.");
        }
        var request = Request.Create(_current.FamilyId!.Value, _current.MemberId!.Value,
            cmd.Type, cmd.Title, cmd.Answers, cmd.Amount, cmd.NeededBy, cmd.RecipientMemberId);
        _db.Requests.Add(request);
        await _db.SaveChangesAsync(ct);
        return await ToDto(request, ct);
    }

    public async Task<RequestDto> Handle(UpdateDraftRequestCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();
        var request = await GetRequest(cmd.RequestId, ct);
        await EnsureToddlerRequestIsPresetAsync(request.Type, cmd.Title ?? request.Title, cmd.Answers ?? request.GetAnswers(), ct);
        var historyBefore = request.History.Count;
        request.UpdateDraft(
            _current.MemberId!.Value,
            title: cmd.Title,
            answers: cmd.Answers,
            amount: cmd.Amount,
            neededBy: cmd.NeededBy);
        TrackNewRequestHistory(request, historyBefore);
        await _db.SaveChangesAsync(ct);
        return await ToDto(request, ct);
    }

    public async Task<RequestDto> Handle(SubmitRequestCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        var request = await GetRequest(cmd.RequestId, ct);
        await EnsureToddlerRequestIsPresetAsync(request.Type, request.Title, request.GetAnswers(), ct);
        var historyBefore = request.History.Count;
        request.Submit(_current.MemberId!.Value);
        TrackNewRequestHistory(request, historyBefore);

        var approvers = await _db.FamilyMembers.AsNoTracking()
            .Where(m => m.FamilyId == _current.FamilyId
                        && m.IsActive
                        && m.Id != request.RequesterMemberId
                        && (m.Role == FamilyRole.Owner || m.Role == FamilyRole.Adult))
            .Select(m => m.Id)
            .ToListAsync(ct);

        // The recipient gets one "sent to you" notification even when they are also a reviewer.
        var recipientIsActive = request.RecipientMemberId is Guid recipientMemberId
            && await _db.FamilyMembers.AsNoTracking()
                .AnyAsync(m => m.Id == recipientMemberId && m.FamilyId == _current.FamilyId && m.IsActive, ct);
        if (recipientIsActive)
        {
            var requesterName = await _db.FamilyMembers.AsNoTracking()
                .Where(m => m.Id == request.RequesterMemberId)
                .Select(m => m.DisplayName)
                .FirstOrDefaultAsync(ct) ?? "A family member";
            _db.Notifications.Add(Notification.Create(
                _current.FamilyId!.Value,
                request.RecipientMemberId!.Value,
                NotificationType.RequestReceived,
                $"New request for you: {request.Title}",
                $"{requesterName} sent you a {request.Type} request.",
                request.Id,
                "Request"));
        }

        foreach (var mid in approvers.Where(id => !recipientIsActive || id != request.RecipientMemberId))
        {
            _db.Notifications.Add(Notification.Create(
                _current.FamilyId!.Value,
                mid,
                NotificationType.RequestSubmitted,
                $"Request needs review: {request.Title}",
                $"{request.Type} submitted and waiting for approval.",
                request.Id,
                "Request"));
        }

        await _db.SaveChangesAsync(ct);
        return await ToDto(request, ct);
    }

    public async Task<RequestDto> Handle(AskQuestionCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();
        var request = await GetRequest(cmd.RequestId, ct);
        var historyBefore = request.History.Count;
        var questionsBefore = request.PendingQuestions.Count;
        request.AskQuestion(_current.MemberId!.Value, cmd.QuestionText);
        TrackNewRequestHistory(request, historyBefore);
        TrackNewRequestQuestions(request, questionsBefore);

        if (request.RequesterMemberId != _current.MemberId)
        {
            _db.Notifications.Add(Notification.Create(
                _current.FamilyId!.Value,
                request.RequesterMemberId,
                NotificationType.RequestQuestionAsked,
                $"Question on: {request.Title}",
                cmd.QuestionText.Length > 120 ? cmd.QuestionText[..117] + "…" : cmd.QuestionText,
                request.Id,
                "Request"));
        }

        await _db.SaveChangesAsync(ct);
        return await ToDto(request, ct);
    }

    public async Task<RequestDto> Handle(AnswerQuestionCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        var request = await GetRequest(cmd.RequestId, ct);
        var historyBefore = request.History.Count;
        request.AnswerQuestion(_current.MemberId!.Value, cmd.QuestionId, cmd.Answer);
        TrackNewRequestHistory(request, historyBefore);
        await _db.SaveChangesAsync(ct);
        return await ToDto(request, ct);
    }

    public async Task<RequestDto> Handle(ApproveRequestCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();
        var request = await GetRequest(cmd.RequestId, ct);
        var historyBefore = request.History.Count;
        request.Approve(_current.MemberId!.Value, cmd.Conditional);
        TrackNewRequestHistory(request, historyBefore);

        if (request.RequesterMemberId != _current.MemberId)
        {
            var label = cmd.Conditional ? "Conditionally approved" : "Approved";
            _db.Notifications.Add(Notification.Create(
                _current.FamilyId!.Value,
                request.RequesterMemberId,
                NotificationType.RequestApproved,
                $"{label}: {request.Title}",
                cmd.Conditional
                    ? "Your request was conditionally approved — check conditions."
                    : "Your request was approved.",
                request.Id,
                "Request"));
        }

        if (!cmd.Conditional)
        {
            EnqueueProcurementFromRequest(request);
            ScheduleCalendarFromRequest(request);
        }

        await _db.SaveChangesAsync(ct);
        return await ToDto(request, ct);
    }

    public async Task<RequestDto> Handle(DenyRequestCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();
        var request = await GetRequest(cmd.RequestId, ct);
        var historyBefore = request.History.Count;
        request.Deny(_current.MemberId!.Value, cmd.Reason);
        TrackNewRequestHistory(request, historyBefore);

        if (request.RequesterMemberId != _current.MemberId)
        {
            _db.Notifications.Add(Notification.Create(
                _current.FamilyId!.Value,
                request.RequesterMemberId,
                NotificationType.RequestDenied,
                $"Denied: {request.Title}",
                string.IsNullOrWhiteSpace(cmd.Reason) ? "Your request was denied." : cmd.Reason,
                request.Id,
                "Request"));
        }

        await _db.SaveChangesAsync(ct);
        return await ToDto(request, ct);
    }

    public async Task<RequestDto> Handle(CancelRequestCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();
        var request = await GetRequest(cmd.RequestId, ct);
        var historyBefore = request.History.Count;
        var isOwner = _current.Role == FamilyRole.Owner;
        request.Cancel(_current.MemberId!.Value, isOwner, cmd.Reason);
        TrackNewRequestHistory(request, historyBefore);
        await _db.SaveChangesAsync(ct);
        return await ToDto(request, ct);
    }

    public async Task<RequestDto> Handle(GetRequestQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();
        var request = await GetRequest(query.RequestId, ct);
        EnsureCanViewRequest(request);
        return await ToDto(request, ct);
    }

    public async Task<List<RequestDto>> Handle(GetMyRequestsQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();
        var list = await _db.Requests.AsNoTracking()
            .Include(r => r.PendingQuestions)
            .Where(r => r.FamilyId == _current.FamilyId && r.RequesterMemberId == _current.MemberId
                && r.Status != RequestStatus.Completed
                && r.Status != RequestStatus.Denied
                && r.Status != RequestStatus.Cancelled)
            .OrderByDescending(r => r.CreatedAtUtc)
            .ToListAsync(ct);
        var result = new List<RequestDto>();
        foreach (var r in list) result.Add(await ToDto(r, ct));
        return result;
    }

    public async Task<List<RequestDto>> Handle(GetIncomingRequestsQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();
        // Drafts are private to their requester until submitted.
        var list = await _db.Requests.AsNoTracking()
            .Include(r => r.PendingQuestions)
            .Where(r => r.FamilyId == _current.FamilyId
                && r.RecipientMemberId == _current.MemberId
                && r.RequesterMemberId != _current.MemberId
                && r.Status != RequestStatus.Draft
                && r.Status != RequestStatus.Completed
                && r.Status != RequestStatus.Denied
                && r.Status != RequestStatus.Cancelled)
            .OrderByDescending(r => r.CreatedAtUtc)
            .ToListAsync(ct);
        var result = new List<RequestDto>();
        foreach (var r in list) result.Add(await ToDto(r, ct));
        return result;
    }

    public async Task<List<RequestDto>> Handle(GetRequestArchiveQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();
        var requests = _db.Requests.AsNoTracking()
            .Include(request => request.PendingQuestions)
            .Where(request => request.FamilyId == _current.FamilyId
                && (request.Status == RequestStatus.Completed
                    || request.Status == RequestStatus.Cancelled
                    || request.Status == RequestStatus.Denied));

        // Youth history is strictly personal. Adults and Owners can review the
        // household archive, while each record still retains its requester.
        if (_current.Role is not (FamilyRole.Owner or FamilyRole.Adult))
            requests = requests.Where(request => request.RequesterMemberId == _current.MemberId
                || request.RecipientMemberId == _current.MemberId);

        var list = await requests.OrderByDescending(request => request.CreatedAtUtc).ToListAsync(ct);
        var result = new List<RequestDto>();
        foreach (var request in list) result.Add(await ToDto(request, ct));
        return result;
    }

    public async Task<List<RequestDto>> Handle(GetApprovalQueueQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();
        // A reviewer's own requests belong in My Requests, never in their review queue.
        var list = await _db.Requests.AsNoTracking()
            .Include(r => r.PendingQuestions)
            .Where(r => r.FamilyId == _current.FamilyId && r.RequesterMemberId != _current.MemberId &&
                        (r.Status == RequestStatus.Submitted
                         || r.Status == RequestStatus.PendingApproval
                         || r.Status == RequestStatus.UnderReview
                         || r.Status == RequestStatus.WaitingForInformation
                         || r.Status == RequestStatus.Approved
                         || r.Status == RequestStatus.ConditionallyApproved
                         || r.Status == RequestStatus.Executable
                         || r.Status == RequestStatus.InExecution))
            .OrderBy(r => r.Status == RequestStatus.Submitted
                       || r.Status == RequestStatus.PendingApproval
                       || r.Status == RequestStatus.UnderReview
                       || r.Status == RequestStatus.WaitingForInformation ? 0 : 1)
            .ThenBy(r => r.CreatedAtUtc)
            .ToListAsync(ct);
        var result = new List<RequestDto>();
        foreach (var r in list) result.Add(await ToDto(r, ct));
        return result;
    }

    public async Task<List<RequestHistoryDto>> Handle(GetRequestHistoryQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();
        var request = await GetRequest(query.RequestId, ct);
        EnsureCanViewRequest(request);
        var actorIds = request.History.Select(h => h.ActorMemberId).Where(id => id != Guid.Empty).Distinct().ToArray();
        var actorNames = await _db.FamilyMembers.AsNoTracking()
            .Where(m => m.FamilyId == _current.FamilyId && actorIds.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, m => m.DisplayName, ct);
        return request.History
            .OrderBy(h => h.TimestampUtc)
            .Select(h => new RequestHistoryDto(h.Id, h.Status, h.ActorMemberId,
                h.ActorMemberId == Guid.Empty ? "FamilyOS" : actorNames.GetValueOrDefault(h.ActorMemberId, "Family member"),
                h.Detail, h.TimestampUtc))
            .ToList();
    }

    public async Task<List<RequestTypeDto>> Handle(GetRequestTypesQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        // Older databases may contain duplicate seeded definitions for the same
        // request code. Return one deterministic option per code so the mobile
        // picker cannot show duplicate entries or submit an ambiguous selection.
        var types = await _db.RequestTypeDefinitions.AsNoTracking()
            .Where(t => t.IsEnabled)
            .OrderBy(t => t.SortOrder)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);
        return types
            .GroupBy(t => t.Code)
            .Select(group => group.First())
            .OrderBy(t => t.SortOrder)
            .ThenBy(t => t.Name)
            .Select(t => new RequestTypeDto(t.Id, t.Code, t.Name, t.Description, t.GetQuestions()))
            .ToList();
    }

    public async Task<PolicyEvaluationResult> Handle(EvaluatePolicyQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();
        var request = await GetRequest(query.RequestId, ct);
        EnsureCanViewRequest(request);
        var policy = await _db.ApprovalPolicies.AsNoTracking()
            .Where(p => p.FamilyId == _current.FamilyId && p.IsActive &&
                        (p.AppliesToType == null || p.AppliesToType == request.Type))
            .OrderByDescending(p => p.Priority)
            .FirstOrDefaultAsync(ct);

        if (policy == null)
            return PolicyEvaluationResult.RequireApproval("No policy configured; require adult approval.");

        return policy.Evaluate(_current.Role ?? FamilyRole.Child, _current.MemberId!.Value,
            request.RequesterMemberId, request.Amount, request.Type);
    }

    public async Task<RequestDto> Handle(OverridePolicyCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();
        if (_current.Role != FamilyRole.Owner)
            throw new ForbiddenException("Only the family Owner can override policy.");

        var request = await GetRequest(cmd.RequestId, ct);
        if (request.Status is RequestStatus.Completed or RequestStatus.Cancelled or RequestStatus.Denied)
            throw new InvalidOperationException($"Cannot override a request in status {request.Status}.");

        var policy = await _db.ApprovalPolicies.AsNoTracking()
            .Where(p => p.FamilyId == _current.FamilyId && p.IsActive &&
                        (p.AppliesToType == null || p.AppliesToType == request.Type))
            .OrderByDescending(p => p.Priority)
            .FirstOrDefaultAsync(ct);

        var evaluation = policy == null
            ? PolicyEvaluationResult.RequireApproval("No policy configured.")
            : policy.Evaluate(_current.Role ?? FamilyRole.Owner, _current.MemberId!.Value,
                request.RequesterMemberId, request.Amount, request.Type);

        var original = evaluation.RequiresOwner
            ? $"RequiresOwner: {evaluation.Explanation}"
            : evaluation.IsAllowed
                ? $"Allowed: {evaluation.Explanation}"
                : evaluation.AutoApproved
                    ? $"AutoApproved: {evaluation.Explanation}"
                    : $"Denied/Blocked: {evaluation.Explanation}";

        var decision = cmd.Approve
            ? (cmd.Conditional ? "ConditionallyApproved" : "Approved")
            : "Denied";

        _db.PolicyOverrides.Add(PolicyOverride.Create(
            _current.FamilyId!.Value,
            request.Id,
            _current.MemberId!.Value,
            original,
            decision,
            cmd.Reason));

        var historyBefore = request.History.Count;
        if (cmd.Approve)
        {
            request.Approve(_current.MemberId!.Value, cmd.Conditional);
            if (!cmd.Conditional)
            {
                EnqueueProcurementFromRequest(request);
                ScheduleCalendarFromRequest(request);
            }
        }
        else
            request.Deny(_current.MemberId!.Value, cmd.Reason ?? "Owner policy override — denied");

        TrackNewRequestHistory(request, historyBefore);

        if (request.RequesterMemberId != _current.MemberId)
        {
            _db.Notifications.Add(Notification.Create(
                _current.FamilyId!.Value,
                request.RequesterMemberId,
                cmd.Approve ? NotificationType.RequestApproved : NotificationType.RequestDenied,
                cmd.Approve ? $"Approved (owner override): {request.Title}" : $"Denied (owner override): {request.Title}",
                cmd.Reason ?? (cmd.Approve ? "Owner overrode policy and approved." : "Owner overrode policy and denied."),
                request.Id,
                "Request"));
        }

        await _db.SaveChangesAsync(ct);
        return await ToDto(request, ct);
    }

    public async Task<ExecutionPlanDto> Handle(GenerateExecutionPlanCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();
        var request = await GetRequest(cmd.RequestId, ct);
        if (request.ExecutionPlanId is Guid existingPlanId)
        {
            var existingPlan = await _db.ExecutionPlans.Include(p => p.Items)
                .FirstOrDefaultAsync(p => p.Id == existingPlanId && p.FamilyId == _current.FamilyId, ct);
            if (existingPlan is not null) return ToPlanDto(existingPlan);
        }
        if (request.Status is not (RequestStatus.Approved or RequestStatus.Executable))
            throw new BusinessRuleException("Request must be approved before generating a plan.");

        var plan = ExecutionPlan.Create(_current.FamilyId!.Value, request.Id, _current.MemberId!.Value);
        plan.AddItem(ExecutionItemType.Task, $"Execute: {request.Title}", _current.MemberId);

        _db.ExecutionPlans.Add(plan);
        var historyBefore = request.History.Count;
        request.LinkExecutionPlan(plan.Id);
        TrackNewRequestHistory(request, historyBefore);
        await _db.SaveChangesAsync(ct);
        return ToPlanDto(plan);
    }

    public async Task<ExecutionPlanDto> Handle(GetExecutionPlanQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();
        var plan = await _db.ExecutionPlans.AsNoTracking().Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == query.PlanId && p.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("ExecutionPlan", query.PlanId);
        return ToPlanDto(plan);
    }

    public async Task<ExecutionPlanDto> Handle(CommitExecutionPlanCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();
        var plan = await _db.ExecutionPlans
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == cmd.PlanId && p.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("ExecutionPlan", cmd.PlanId);

        // A retried commit (double tap, offline replay, lost response) must not create a
        // second set of tasks/events. Return the committed plan as-is instead of failing.
        if (plan.Status == ExecutionPlanStatus.Committed)
            return ToPlanDto(plan);

        if (cmd.DeselectedItemIds != null)
            foreach (var id in cmd.DeselectedItemIds)
                plan.RemoveItem(id);

        plan.Commit(_current.MemberId!.Value);

        var request = await _db.Requests.FirstOrDefaultAsync(r =>
            r.Id == plan.RequestId && r.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("Request", plan.RequestId);

        foreach (var assigneeId in plan.Items
                     .Where(item => item.IsSelected && item.AssigneeMemberId.HasValue)
                     .Select(item => item.AssigneeMemberId!.Value)
                     .Distinct())
        {
            var assigneeIsActiveInFamily = await _db.FamilyMembers.AnyAsync(member =>
                member.Id == assigneeId
                && member.FamilyId == _current.FamilyId
                && member.IsActive, ct);
            if (!assigneeIsActiveInFamily)
                throw new NotFoundException("Family member", assigneeId);
        }
        foreach (var item in plan.Items.Where(i => i.IsSelected))
        {
            switch (item.Type)
            {
                case ExecutionItemType.Task:
                {
                    var task = TaskItem.Create(
                        plan.FamilyId,
                        item.Title,
                        _current.MemberId!.Value,
                        description: request is null ? null : $"Created from request: {request.Title}",
                        dueDate: request?.NeededByUtc);
                    task.Assign(item.AssigneeMemberId ?? _current.MemberId!.Value, _current.MemberId!.Value);
                    _db.Tasks.Add(task);
                    item.LinkResult(task.Id);
                    break;
                }
                case ExecutionItemType.CalendarEvent:
                {
                    var start = request?.NeededByUtc ?? DateTime.UtcNow.AddHours(2);
                    var ev = CalendarEvent.Create(
                        plan.FamilyId,
                        item.Title,
                        start,
                        _current.MemberId!.Value,
                        endUtc: start.AddHours(1),
                        allDay: false,
                        location: null,
                        linkedTaskId: null,
                        linkedRequestId: plan.RequestId);
                    _db.CalendarEvents.Add(ev);
                    item.LinkResult(ev.Id);
                    break;
                }
                case ExecutionItemType.ProcurementItem:
                {
                    var procurementItem = ProcurementItem.Create(
                        plan.FamilyId,
                        item.Title,
                        _current.MemberId!.Value,
                        requestId: plan.RequestId,
                        category: "Purchase",
                        quantity: 1);
                    _db.ProcurementItems.Add(procurementItem);
                    item.LinkResult(procurementItem.Id);
                    break;
                }
            }
        }

        await _db.SaveChangesAsync(ct);
        return ToPlanDto(plan);
    }

    private void ScheduleCalendarFromRequest(Request request)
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
            _current.MemberId!.Value,
            endUtc: end,
            allDay: false,
            location: location,
            linkedTaskId: null,
            linkedRequestId: request.Id));

        if (request.RequesterMemberId != _current.MemberId)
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

    private void EnqueueProcurementFromRequest(Request request)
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
                _current.MemberId!.Value,
                requestId: request.Id,
                category: category,
                quantity: 1,
                estimatedPrice: est,
                preferredStore: store));
        }

        if (request.RequesterMemberId != _current.MemberId)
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

    /// <summary>
    /// Domain methods append history rows to a private aggregate collection.
    /// Explicitly mark those new rows Added before SaveChanges; otherwise EF
    /// relationship fix-up can infer Modified and issue an UPDATE for a row
    /// that has never existed in the database (zero rows affected).
    /// </summary>
    private void TrackNewRequestHistory(Request request, int historyBefore)
    {
        foreach (var entry in request.History.Skip(historyBefore))
        {
            var tracked = _db.RequestHistory.Local.FirstOrDefault(h => h.Id == entry.Id);
            if (tracked is not null)
                _db.RequestHistory.Remove(tracked);
            _db.RequestHistory.Add(entry);
        }
    }

    /// <summary>
    /// New question rows are also appended to a private navigation collection.
    /// Register them explicitly as Added for the same change-tracking reason.
    /// </summary>
    private void TrackNewRequestQuestions(Request request, int questionsBefore)
    {
        foreach (var question in request.PendingQuestions.Skip(questionsBefore))
        {
            var tracked = _db.RequestQuestions.Local.FirstOrDefault(q => q.Id == question.Id);
            if (tracked is not null)
                _db.RequestQuestions.Remove(tracked);
            _db.RequestQuestions.Add(question);
        }
    }

    private async Task<Request> GetRequest(Guid id, CancellationToken ct)
    {
        EnsureAuth();
        return await _db.Requests
            .Include(r => r.History)
            .Include(r => r.PendingQuestions)
            .FirstOrDefaultAsync(r => r.Id == id && r.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("Request", id);
    }

    private async Task EnsureToddlerRequestIsPresetAsync(
        RequestTypeCode type,
        string title,
        Dictionary<string, object?> answers,
        CancellationToken ct)
    {
        var member = await _db.FamilyMembers.AsNoTracking()
            .Where(item => item.Id == _current.MemberId && item.FamilyId == _current.FamilyId)
            .Select(item => new { item.Role, item.DateOfBirth })
            .SingleOrDefaultAsync(ct);
        if (member is null || member.Role != FamilyRole.Child || member.DateOfBirth is null)
            return;

        var dateOfBirth = member.DateOfBirth;

        var timeZoneId = await _db.Families.AsNoTracking()
            .Where(family => family.Id == _current.FamilyId)
            .Select(family => family.TimeZone)
            .SingleOrDefaultAsync(ct);
        TimeZoneInfo timeZone;
        try
        {
            timeZone = string.IsNullOrWhiteSpace(timeZoneId)
                ? TimeZoneInfo.Utc
                : TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            timeZone = TimeZoneInfo.Utc;
        }
        catch (InvalidTimeZoneException)
        {
            timeZone = TimeZoneInfo.Utc;
        }

        var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone).DateTime);
        if (!string.Equals(AgeBasedExperiencePolicy.GetExperienceBand(dateOfBirth, localDate), "Toddler", StringComparison.Ordinal))
            return;

        if (!ToddlerRequestPresetPolicy.IsAllowed(type, title, answers))
            throw new ForbiddenException("Little Explorer requests must use one of the picture choices.");
    }

    private void EnsureAuth()
    {
        if (!_current.IsAuthenticated || !_current.FamilyId.HasValue || !_current.MemberId.HasValue)
            throw new ForbiddenException("Not authenticated.");
    }

    private void EnsureCanViewRequest(Request request)
    {
        var isRecipientOfSubmittedRequest = request.RecipientMemberId == _current.MemberId
            && request.Status != RequestStatus.Draft;
        if (request.RequesterMemberId != _current.MemberId
            && !isRecipientOfSubmittedRequest
            && _current.Role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new NotFoundException("Request", request.Id);
    }

    private void EnsureAdult()
    {
        EnsureAuth();
        if (_current.Role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only Adults and Owners can perform this action.");
    }

    private async Task<RequestDto> ToDto(Request r, CancellationToken ct)
    {
        var memberIds = new[] { r.RequesterMemberId, r.RecipientMemberId, r.CurrentApproverMemberId }
            .OfType<Guid>()
            .Distinct()
            // A List (not an array) keeps EF translating Contains on newer C# versions,
            // where array.Contains binds to the span overload.
            .ToList();
        var names = await _db.FamilyMembers.AsNoTracking()
            .Where(m => m.FamilyId == r.FamilyId && memberIds.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, m => m.DisplayName, ct);
        var name = names.GetValueOrDefault(r.RequesterMemberId, "Member");
        string? recipientName = r.RecipientMemberId is Guid recipientId
            ? names.GetValueOrDefault(recipientId, "Family member")
            : null;
        string? approverName = r.CurrentApproverMemberId is Guid approverId
            ? names.GetValueOrDefault(approverId, "Family reviewer")
            : null;

        var questions = r.PendingQuestions
            .Select(q => new PendingQuestionDto(q.Id, q.QuestionText, q.IsAnswered, q.AnswerText))
            .ToList();
        return new RequestDto(r.Id, r.Type, r.Status, r.Title, r.Summary, r.Amount, r.NeededByUtc,
            r.RequesterMemberId, name, r.CurrentApproverMemberId, r.DenialReason, r.CreatedAtUtc, r.GetAnswers(),
            r.ExecutionPlanId, questions, r.RecipientMemberId, recipientName, approverName);
    }

    private static ExecutionPlanDto ToPlanDto(ExecutionPlan plan) =>
        new(plan.Id, plan.RequestId, plan.Status.ToString(),
            plan.Items.Select(i => new ExecutionItemDto(i.Id, i.Type.ToString(), i.Title, i.AssigneeMemberId, i.IsSelected, i.ResultingEntityId)).ToList());
}
