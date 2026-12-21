using FamilyOS.Domain.Common;
using System.Text.Json;

namespace FamilyOS.Domain.Requests;

public class Request : Entity
{
    public Guid FamilyId { get; private set; }
    public Guid RequesterMemberId { get; private set; }
    public RequestTypeCode Type { get; private set; }
    public RequestStatus Status { get; private set; } = RequestStatus.Draft;
    public string Title { get; private set; } = string.Empty;
    public string? Summary { get; private set; }
    public decimal? Amount { get; private set; }
    public DateTime? NeededByUtc { get; private set; }
    public string? AnswersJson { get; private set; }
    /// <summary>
    /// Optional member the request is addressed to. Distinct from the requester (creator)
    /// and from <see cref="CurrentApproverMemberId"/> (the assigned reviewer).
    /// </summary>
    public Guid? RecipientMemberId { get; private set; }
    public Guid? CurrentApproverMemberId { get; private set; }
    public string? DenialReason { get; private set; }
    public Guid? ExecutionPlanId { get; private set; }

    private readonly List<RequestHistoryEntry> _history = new();
    public IReadOnlyCollection<RequestHistoryEntry> History => _history.AsReadOnly();

    private readonly List<RequestQuestionInstance> _pendingQuestions = new();
    public IReadOnlyCollection<RequestQuestionInstance> PendingQuestions => _pendingQuestions.AsReadOnly();

    private Request() { }

    public static Request Create(
        Guid familyId,
        Guid requesterMemberId,
        RequestTypeCode type,
        string title,
        Dictionary<string, object?>? answers = null,
        decimal? amount = null,
        DateTime? neededBy = null,
        Guid? recipientMemberId = null)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Title required.");
        if (recipientMemberId == Guid.Empty)
            throw new ArgumentException("Recipient must be a family member.", nameof(recipientMemberId));
        if (recipientMemberId == requesterMemberId)
            throw new ArgumentException("A request cannot be addressed to its own requester.", nameof(recipientMemberId));

        var request = new Request
        {
            FamilyId = familyId,
            RequesterMemberId = requesterMemberId,
            Type = type,
            Title = title.Trim(),
            Amount = amount,
            NeededByUtc = neededBy,
            RecipientMemberId = recipientMemberId,
            Status = RequestStatus.Draft,
            AnswersJson = answers != null ? JsonSerializer.Serialize(answers) : null
        };

        request.AddHistory(RequestStatus.Draft, requesterMemberId, "Request created");
        return request;
    }

    public void Submit(Guid memberId)
    {
        if (RequesterMemberId != memberId)
            throw new UnauthorizedAccessException("Only the requester can submit.");
        if (Status != RequestStatus.Draft && Status != RequestStatus.WaitingForInformation)
            throw new InvalidOperationException($"Cannot submit from status {Status}.");

        Status = RequestStatus.Submitted;
        AddHistory(RequestStatus.Submitted, memberId, "Request submitted");
        MarkUpdated();
    }

    public void MoveToReview(Guid reviewerMemberId)
    {
        Status = RequestStatus.UnderReview;
        CurrentApproverMemberId = reviewerMemberId;
        AddHistory(RequestStatus.UnderReview, reviewerMemberId, "Under review");
        MarkUpdated();
    }

    public void AskQuestion(Guid askerMemberId, string questionText)
    {
        if (Status is not (RequestStatus.Submitted or RequestStatus.PendingApproval or RequestStatus.UnderReview or RequestStatus.WaitingForInformation))
            throw new InvalidOperationException($"Cannot ask question in status {Status}.");

        var q = RequestQuestionInstance.Create(Id, askerMemberId, questionText);
        _pendingQuestions.Add(q);
        Status = RequestStatus.WaitingForInformation;
        AddHistory(RequestStatus.WaitingForInformation, askerMemberId, $"Question asked: {questionText}");
        MarkUpdated();
    }

    public void AnswerQuestion(Guid answererMemberId, Guid questionId, string answer)
    {
        var q = _pendingQuestions.FirstOrDefault(x => x.Id == questionId && !x.IsAnswered)
            ?? throw new InvalidOperationException("Question not found or already answered.");

        if (RequesterMemberId != answererMemberId)
            throw new UnauthorizedAccessException("Only the requester can answer.");

        q.Answer(answer);
        AddHistory(Status, answererMemberId, $"Answered question: {answer}");

        if (_pendingQuestions.All(x => x.IsAnswered))
        {
            Status = RequestStatus.UnderReview;
            AddHistory(RequestStatus.UnderReview, answererMemberId, "All questions answered, back under review");
        }
        MarkUpdated();
    }

    public void Approve(Guid approverMemberId, bool conditional = false)
    {
        if (Status is not (RequestStatus.Submitted or RequestStatus.PendingApproval or RequestStatus.UnderReview or RequestStatus.WaitingForInformation))
            throw new InvalidOperationException($"Cannot approve request in status {Status}.");
        if (RequesterMemberId == approverMemberId)
            throw new UnauthorizedAccessException("Requester cannot approve their own request.");

        Status = conditional ? RequestStatus.ConditionallyApproved : RequestStatus.Approved;
        CurrentApproverMemberId = approverMemberId;
        AddHistory(Status, approverMemberId, conditional ? "Conditionally approved" : "Approved");
        MarkUpdated();
    }

    public void Deny(Guid approverMemberId, string reason)
    {
        if (Status is not (RequestStatus.Submitted or RequestStatus.PendingApproval or RequestStatus.UnderReview or RequestStatus.WaitingForInformation or RequestStatus.ConditionallyApproved))
            throw new InvalidOperationException($"Cannot deny request in status {Status}.");
        if (RequesterMemberId == approverMemberId)
            throw new UnauthorizedAccessException("Requester cannot deny their own request.");

        Status = RequestStatus.Denied;
        DenialReason = reason;
        CurrentApproverMemberId = approverMemberId;
        AddHistory(RequestStatus.Denied, approverMemberId, reason);
        MarkUpdated();
    }

    /// <summary>
    /// All linked conditions satisfied → leave ConditionallyApproved and become fully Approved.
    /// </summary>
    public void PromoteFromConditions(Guid actorMemberId)
    {
        if (Status != RequestStatus.ConditionallyApproved)
            throw new InvalidOperationException($"Cannot promote from status {Status}; expected ConditionallyApproved.");
        Status = RequestStatus.Approved;
        AddHistory(RequestStatus.Approved, actorMemberId, "Approval conditions satisfied — fully approved");
        MarkUpdated();
    }

    public void MarkExecutable()
    {
        if (Status != RequestStatus.Approved)
            throw new InvalidOperationException("All approval conditions must be satisfied before execution.");
        Status = RequestStatus.Executable;
        AddHistory(RequestStatus.Executable, CurrentApproverMemberId ?? Guid.Empty, "Ready for execution");
        MarkUpdated();
    }

    public void LinkExecutionPlan(Guid planId)
    {
        if (Status is not (RequestStatus.Approved or RequestStatus.Executable))
            throw new InvalidOperationException("Request must be fully approved before an execution plan can be linked.");
        ExecutionPlanId = planId;
        Status = RequestStatus.InExecution;
        AddHistory(RequestStatus.InExecution, CurrentApproverMemberId ?? Guid.Empty, "Execution plan linked");
        MarkUpdated();
    }

    public void Complete()
    {
        Status = RequestStatus.Completed;
        AddHistory(RequestStatus.Completed, CurrentApproverMemberId ?? Guid.Empty, "Request completed");
        MarkUpdated();
    }

    public void Cancel(Guid actorMemberId, bool isOwner, string? reason = null)
    {
        if (Status is RequestStatus.Cancelled or RequestStatus.Completed or RequestStatus.Denied
            or RequestStatus.InExecution or RequestStatus.Executable
            or RequestStatus.Approved or RequestStatus.ConditionallyApproved)
            throw new InvalidOperationException($"Cannot cancel request in status {Status}.");

        var isRequester = actorMemberId == RequesterMemberId;
        if (!isRequester && !isOwner)
            throw new UnauthorizedAccessException("Only the requester or an Owner can cancel this request.");

        Status = RequestStatus.Cancelled;
        var detail = isRequester
            ? (string.IsNullOrWhiteSpace(reason) ? "Withdrawn by requester" : $"Withdrawn: {reason}")
            : (string.IsNullOrWhiteSpace(reason) ? "Cancelled by owner" : $"Cancelled by owner: {reason}");
        AddHistory(RequestStatus.Cancelled, actorMemberId, detail);
        MarkUpdated();
    }

    public void SetAnswers(Dictionary<string, object?> answers)
    {
        AnswersJson = JsonSerializer.Serialize(answers);
        MarkUpdated();
    }

    public void UpdateDraft(
        Guid memberId,
        string? title = null,
        Dictionary<string, object?>? answers = null,
        decimal? amount = null,
        DateTime? neededBy = null,
        bool clearNeededBy = false)
    {
        if (RequesterMemberId != memberId)
            throw new UnauthorizedAccessException("Only the requester can edit this draft.");
        if (Status is not (RequestStatus.Draft or RequestStatus.WaitingForInformation))
            throw new InvalidOperationException($"Cannot edit request in status {Status}.");

        if (!string.IsNullOrWhiteSpace(title))
            Title = title.Trim();
        if (answers != null)
            AnswersJson = JsonSerializer.Serialize(answers);
        if (amount.HasValue)
            Amount = amount;
        if (clearNeededBy)
            NeededByUtc = null;
        else if (neededBy.HasValue)
            NeededByUtc = neededBy;

        AddHistory(Status, memberId, "Draft updated");
        MarkUpdated();
    }

    public Dictionary<string, object?> GetAnswers()
    {
        if (string.IsNullOrEmpty(AnswersJson)) return new();
        return JsonSerializer.Deserialize<Dictionary<string, object?>>(AnswersJson) ?? new();
    }

    /// <summary>Completed, denied and cancelled requests leave active views and live in History.</summary>
    public static bool IsTerminalStatus(RequestStatus status)
        => status is RequestStatus.Completed or RequestStatus.Denied or RequestStatus.Cancelled;

    private void AddHistory(RequestStatus status, Guid actorMemberId, string detail)
    {
        _history.Add(RequestHistoryEntry.Create(Id, status, actorMemberId, detail));
    }
}
