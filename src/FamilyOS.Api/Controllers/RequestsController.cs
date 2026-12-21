using FamilyOS.Application.Requests;
using FamilyOS.Domain.Approvals;
using MediatR;
using FamilyOS.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyOS.Api.Controllers;

[ApiController]
[Route("api/requests")]
[Authorize(Policy = FamilyAuthPolicies.FamilyMember)]
public class RequestsController : ControllerBase
{
    private readonly IMediator _mediator;

    public RequestsController(IMediator mediator) => _mediator = mediator;

    [HttpGet("types")]
    public async Task<ActionResult<List<RequestTypeDto>>> Types(CancellationToken ct)
        => Ok(await _mediator.Send(new GetRequestTypesQuery(), ct));

    [HttpGet("mine")]
    public async Task<ActionResult<List<RequestDto>>> Mine(CancellationToken ct)
        => Ok(await _mediator.Send(new GetMyRequestsQuery(), ct));

    /// <summary>Active requests addressed to the signed-in member.</summary>
    [HttpGet("incoming")]
    public async Task<ActionResult<List<RequestDto>>> Incoming(CancellationToken ct)
        => Ok(await _mediator.Send(new GetIncomingRequestsQuery(), ct));

    [HttpGet("history")]
    public async Task<ActionResult<List<RequestDto>>> History(CancellationToken ct)
        => Ok(await _mediator.Send(new GetRequestArchiveQuery(), ct));

    [HttpGet("approval-queue")]
    public async Task<ActionResult<List<RequestDto>>> ApprovalQueue(CancellationToken ct)
        => Ok(await _mediator.Send(new GetApprovalQueueQuery(), ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<RequestDto>> Get(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new GetRequestQuery(id), ct));

    [HttpPost]
    public async Task<ActionResult<RequestDto>> Create([FromBody] CreateRequestCommand cmd, CancellationToken ct)
        => Ok(await _mediator.Send(cmd, ct));

    /// <summary>Edit a Draft (or WaitingForInformation) request before submit.</summary>
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<RequestDto>> UpdateDraft(Guid id, [FromBody] UpdateDraftBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new UpdateDraftRequestCommand(id, body.Title, body.Answers, body.Amount, body.NeededBy), ct));

    [HttpPost("{id:guid}/submit")]
    public async Task<ActionResult<RequestDto>> Submit(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new SubmitRequestCommand(id), ct));

    [HttpPost("{id:guid}/ask-question")]
    public async Task<ActionResult<RequestDto>> AskQuestion(Guid id, [FromBody] QuestionBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new AskQuestionCommand(id, body.QuestionText), ct));

    [HttpPost("{id:guid}/answer")]
    public async Task<ActionResult<RequestDto>> Answer(Guid id, [FromBody] AnswerBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new AnswerQuestionCommand(id, body.QuestionId, body.Answer), ct));

    [HttpPost("{id:guid}/approve")]
    public async Task<ActionResult<RequestDto>> Approve(Guid id, [FromBody] ApproveBody? body, CancellationToken ct)
        => Ok(await _mediator.Send(new ApproveRequestCommand(id, body?.Conditional ?? false), ct));

    [HttpPost("{id:guid}/deny")]
    public async Task<ActionResult<RequestDto>> Deny(Guid id, [FromBody] DenyBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new DenyRequestCommand(id, body.Reason), ct));

    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<RequestDto>> Cancel(Guid id, [FromBody] CancelBody? body, CancellationToken ct)
        => Ok(await _mediator.Send(new CancelRequestCommand(id, body?.Reason), ct));

    [HttpGet("{id:guid}/history")]
    public async Task<ActionResult<List<RequestHistoryDto>>> History(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new GetRequestHistoryQuery(id), ct));

    [HttpGet("{id:guid}/policy")]
    public async Task<ActionResult<PolicyEvaluationResult>> EvaluatePolicy(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new EvaluatePolicyQuery(id), ct));

    [HttpPost("{id:guid}/override-policy")]
    public async Task<ActionResult<RequestDto>> OverridePolicy(Guid id, [FromBody] OverridePolicyBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new OverridePolicyCommand(id, body.Approve, body.Reason, body.Conditional), ct));

    [HttpPost("{id:guid}/execution-plan")]
    public async Task<ActionResult<ExecutionPlanDto>> GeneratePlan(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new GenerateExecutionPlanCommand(id), ct));

    [HttpGet("/api/execution-plans/{planId:guid}")]
    public async Task<ActionResult<ExecutionPlanDto>> GetPlan(Guid planId, CancellationToken ct)
        => Ok(await _mediator.Send(new GetExecutionPlanQuery(planId), ct));

    [HttpPost("execution-plans/{planId:guid}/commit")]
    public async Task<ActionResult<ExecutionPlanDto>> CommitPlan(Guid planId, [FromBody] CommitBody? body, CancellationToken ct)
        => Ok(await _mediator.Send(new CommitExecutionPlanCommand(planId, body?.DeselectedItemIds), ct));

    public record QuestionBody(string QuestionText);
    public record AnswerBody(Guid QuestionId, string Answer);
    public record ApproveBody(bool Conditional);
    public record DenyBody(string Reason);
    public record CancelBody(string? Reason);
    public record CommitBody(List<Guid>? DeselectedItemIds);
    public record OverridePolicyBody(bool Approve, string? Reason = null, bool Conditional = false);
    public record UpdateDraftBody(
        string? Title,
        Dictionary<string, object?>? Answers,
        decimal? Amount,
        DateTime? NeededBy);
}
