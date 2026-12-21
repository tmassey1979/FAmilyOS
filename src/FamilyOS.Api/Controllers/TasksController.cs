using FamilyOS.Application.Tasks;
using FamilyOS.Domain.Common;
using MediatR;
using FamilyOS.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Api.Controllers;

[ApiController]
[Route("api/tasks")]
[Authorize(Policy = FamilyAuthPolicies.FamilyMember)]
public class TasksController : ControllerBase
{
    private readonly IMediator _mediator;

    public TasksController(IMediator mediator) => _mediator = mediator;

    [HttpGet("mine")]
    public async Task<ActionResult<List<TaskDto>>> GetMine([FromQuery] FamilyTaskStatus? status, CancellationToken ct)
        => Ok(await _mediator.Send(new GetMyTasksQuery(status), ct));

    [HttpGet("created-by-me")]
    public async Task<ActionResult<List<TaskDto>>> GetCreatedByMe([FromQuery] FamilyTaskStatus? status, CancellationToken ct)
        => Ok(await _mediator.Send(new GetCreatedByMeTasksQuery(status), ct));

    [HttpGet]
    public async Task<ActionResult<List<TaskDto>>> GetFamily([FromQuery] FamilyTaskStatus? status, CancellationToken ct)
        => Ok(await _mediator.Send(new GetFamilyTasksQuery(status), ct));

    [HttpGet("recurrences")]
    public async Task<ActionResult<List<RecurrenceDto>>> GetRecurrences(CancellationToken ct)
        => Ok(await _mediator.Send(new GetRecurrencesQuery(), ct));

    [HttpPost("recurrences")]
    public async Task<ActionResult<RecurrenceDto>> CreateRecurrence([FromBody] CreateRecurrenceCommand cmd, CancellationToken ct)
        => Ok(await _mediator.Send(cmd, ct));

    [HttpPost("recurrences/{id:guid}/deactivate")]
    public async Task<ActionResult<RecurrenceDto>> DeactivateRecurrence(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new DeactivateRecurrenceCommand(id), ct));

    [HttpPost("recurrences/{id:guid}/resume")]
    public async Task<ActionResult<RecurrenceDto>> ResumeRecurrence(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new ResumeRecurrenceCommand(id), ct));

    [HttpPut("recurrences/{id:guid}")]
    public async Task<ActionResult<RecurrenceDto>> UpdateRecurrence(Guid id, [FromBody] UpdateRecurrenceCommand cmd, CancellationToken ct)
        => Ok(await _mediator.Send(cmd with { RecurrenceId = id }, ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<TaskDto>> Get(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new GetTaskQuery(id), ct));

    [HttpGet("{id:guid}/history")]
    public async Task<ActionResult<List<TaskHistoryDto>>> History(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new GetTaskHistoryQuery(id), ct));

    [HttpPost]
    public async Task<ActionResult<TaskDto>> Create([FromBody] CreateTaskCommand cmd, CancellationToken ct)
        => Ok(await _mediator.Send(cmd, ct));

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await _mediator.Send(new DeleteTaskCommand(id), ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/assign")]
    public async Task<ActionResult<TaskDto>> Assign(Guid id, [FromBody] AssignBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new AssignTaskCommand(id, body.AssignToMemberId), ct));

    [HttpPost("{id:guid}/accept")]
    public async Task<ActionResult<TaskDto>> Accept(Guid id, CancellationToken ct)
    {
        try
        {
            return Ok(await _mediator.Send(new AcceptTaskCommand(id), ct));
        }
        catch (DbUpdateConcurrencyException)
        {
            // Accept can race with another device or a calendar update. The
            // handler logs the conflicting EF entity/key; return a recoverable
            // conflict so the client refreshes instead of displaying a 500.
            return Conflict(new
            {
                error = "This task changed while it was being accepted. Refresh the task list and try again."
            });
        }
    }

    [HttpPost("{id:guid}/decline")]
    public async Task<ActionResult<TaskDto>> Decline(Guid id, [FromBody] DeclineBody? body, CancellationToken ct)
    {
        try
        {
            return Ok(await _mediator.Send(new DeclineTaskCommand(id, body?.ReasonId, body?.Note), ct));
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another action (or another household member) changed this task between
            // load and save. Return a refreshable conflict instead of an opaque 500.
            return Conflict(new
            {
                error = "This task changed before the decline could be saved. Refresh the task list and try again."
            });
        }
    }

    [HttpPost("{id:guid}/start")]
    public async Task<ActionResult<TaskDto>> Start(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new StartTaskCommand(id), ct));

    [HttpPost("{id:guid}/pause")]
    public async Task<ActionResult<TaskDto>> Pause(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new PauseTaskCommand(id), ct));

    [HttpPost("{id:guid}/resume")]
    public async Task<ActionResult<TaskDto>> Resume(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new ResumeTaskCommand(id), ct));

    [HttpPost("{id:guid}/complete")]
    public async Task<ActionResult<TaskDto>> Complete(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new CompleteTaskCommand(id), ct));

    [HttpPut("{id:guid}/reward")]
    public async Task<ActionResult<TaskDto>> SetReward(Guid id, [FromBody] RewardBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new SetTaskRewardCommand(id, body.RewardStars), ct));

    [HttpPost("{id:guid}/submit-for-approval")]
    public async Task<ActionResult<TaskDto>> SubmitForApproval(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new SubmitTaskForApprovalCommand(id), ct));

    [HttpPost("{id:guid}/approve-reward")]
    public async Task<ActionResult<TaskDto>> ApproveReward(Guid id, CancellationToken ct)
    {
        try
        {
            return Ok(await _mediator.Send(new ApproveTaskRewardCommand(id), ct));
        }
        catch (DbUpdateException ex) when (
            ex.InnerException?.Message.Contains(
                "UX_EnvelopeLedgerEntries_TaskReward_ExternalRef", StringComparison.Ordinal) == true)
        {
            // A concurrent approval may have won the unique task-reward ledger
            // key. Refreshing reveals the already-completed task and its credit.
            return Conflict(new
            {
                error = "This chore reward was already approved or changed. Refresh the task before trying again."
            });
        }
    }

    [HttpPost("{id:guid}/defer")]
    public async Task<ActionResult<TaskDto>> Defer(Guid id, [FromBody] NoteBody? body, CancellationToken ct)
        => Ok(await _mediator.Send(new DeferTaskCommand(id, body?.Note), ct));

    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<TaskDto>> Cancel(Guid id, [FromBody] NoteBody? body, CancellationToken ct)
        => Ok(await _mediator.Send(new CancelTaskCommand(id, body?.Reason), ct));

    [HttpPost("{id:guid}/skip")]
    public async Task<ActionResult<TaskDto>> Skip(Guid id, [FromBody] NoteBody? body, CancellationToken ct)
        => Ok(await _mediator.Send(new SkipTaskCommand(id, body?.Note), ct));

    [HttpPost("{id:guid}/reassign")]
    public async Task<ActionResult<TaskDto>> Reassign(Guid id, [FromBody] AssignBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new ReassignTaskCommand(id, body.AssignToMemberId), ct));

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<TaskDto>> UpdateDetails(Guid id, [FromBody] UpdateTaskDetailsBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new UpdateTaskDetailsCommand(
            id, body.Title, body.Description, body.Priority, body.Category, body.DueDate, body.ClearDueDate), ct));

    [HttpPut("{id:guid}/planned-times")]
    public async Task<ActionResult<TaskDto>> SetPlannedTimes(Guid id, [FromBody] PlannedTimesBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new SetPlannedTimesCommand(
            id, body.PlannedStartTime, body.PlannedEndTime, body.EstimatedDurationMinutes), ct));

    public record AssignBody(Guid AssignToMemberId);
    public record RewardBody(long RewardStars);
    public record UpdateTaskDetailsBody(
        string? Title,
        string? Description,
        TaskPriority? Priority,
        string? Category,
        DateTime? DueDate,
        bool ClearDueDate = false);
    public record DeclineBody(Guid? ReasonId, string? Note);
    public record NoteBody(string? Note, string? Reason);
    public record PlannedTimesBody(string? PlannedStartTime, string? PlannedEndTime, int? EstimatedDurationMinutes);
}
