using FamilyOS.Application.Finance;
using FamilyOS.Infrastructure.Identity;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyOS.Api.Controllers;

[ApiController]
[Route("api/finance")]
[Authorize(Policy = FamilyAuthPolicies.FamilyMember)]
public class FinanceController : ControllerBase
{
    private readonly IMediator _mediator;

    public FinanceController(IMediator mediator) => _mediator = mediator;

    // ── Envelopes ─────────────────────────────────────────────────────────────

    [HttpGet("envelopes")]
    public async Task<ActionResult<List<BudgetEnvelopeDto>>> ListEnvelopes(
        [FromQuery] bool includeArchived = false, CancellationToken ct = default)
        => Ok(await _mediator.Send(new ListEnvelopesQuery(includeArchived), ct));

    [HttpGet("envelopes/{id:guid}")]
    public async Task<ActionResult<BudgetEnvelopeDto>> GetEnvelope(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new GetEnvelopeQuery(id), ct));

    [HttpGet("envelopes/{id:guid}/ledger")]
    public async Task<ActionResult<List<LedgerEntryDto>>> GetLedger(
        Guid id, [FromQuery] int take = 50, CancellationToken ct = default)
        => Ok(await _mediator.Send(new GetEnvelopeLedgerQuery(id, take), ct));

    [HttpPost("envelopes")]
    public async Task<ActionResult<BudgetEnvelopeDto>> CreateEnvelope(
        [FromBody] CreateEnvelopeBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new CreateEnvelopeCommand(
            body.Name, body.Category, body.Notes, body.OwnerMemberId, body.InitialFundMinor,
            body.BackingKind ?? "Cash", body.PhysicalAccountId), ct));

    [HttpPut("envelopes/{id:guid}/name")]
    public async Task<ActionResult<BudgetEnvelopeDto>> Rename(
        Guid id, [FromBody] RenameBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new RenameEnvelopeCommand(id, body.Name), ct));

    [HttpPut("envelopes/{id:guid}/backing")]
    public async Task<ActionResult<BudgetEnvelopeDto>> SetBacking(
        Guid id, [FromBody] SetBackingBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new SetEnvelopeBackingCommand(
            id, body.BackingKind, body.PhysicalAccountId), ct));

    [HttpPost("envelopes/{id:guid}/fund")]
    public async Task<ActionResult<BudgetEnvelopeDto>> Fund(
        Guid id, [FromBody] AmountBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new FundEnvelopeCommand(id, body.AmountMinor, body.Memo), ct));

    [HttpPost("envelopes/{id:guid}/expense")]
    public async Task<ActionResult<BudgetEnvelopeDto>> Expense(
        Guid id, [FromBody] ExpenseBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new RecordExpenseCommand(
            id, body.AmountMinor, body.Memo, body.ExternalRef), ct));

    [HttpPost("transfers")]
    public async Task<ActionResult<object>> Transfer(
        [FromBody] TransferBody body, CancellationToken ct)
    {
        var (source, target) = await _mediator.Send(new TransferBetweenEnvelopesCommand(
            body.SourceEnvelopeId, body.TargetEnvelopeId, body.AmountMinor, body.Memo), ct);
        return Ok(new { source, target });
    }

    [HttpPost("envelopes/{id:guid}/archive")]
    public async Task<IActionResult> Archive(Guid id, CancellationToken ct)
    {
        await _mediator.Send(new ArchiveEnvelopeCommand(id), ct);
        return NoContent();
    }

    // ── Savings goals ─────────────────────────────────────────────────────────

    [HttpGet("savings-goals")]
    public async Task<ActionResult<List<SavingsGoalDto>>> ListSavingsGoals(
        [FromQuery] bool includeArchived = false, [FromQuery] Guid? ownerMemberId = null,
        CancellationToken ct = default)
        => Ok(await _mediator.Send(new ListSavingsGoalsQuery(includeArchived, ownerMemberId), ct));

    [HttpPost("savings-goals")]
    public async Task<ActionResult<SavingsGoalDto>> CreateSavingsGoal(
        [FromBody] CreateSavingsGoalBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new CreateSavingsGoalCommand(
            body.OwnerMemberId, body.EnvelopeId, body.Name, body.TargetAmountMinor), ct));

    [HttpPut("savings-goals/{id:guid}")]
    public async Task<ActionResult<SavingsGoalDto>> UpdateSavingsGoal(
        Guid id, [FromBody] UpdateSavingsGoalBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new UpdateSavingsGoalCommand(
            id, body.Name, body.TargetAmountMinor), ct));

    [HttpPost("savings-goals/{id:guid}/archive")]
    public async Task<IActionResult> ArchiveSavingsGoal(Guid id, CancellationToken ct)
    {
        await _mediator.Send(new ArchiveSavingsGoalCommand(id), ct);
        return NoContent();
    }

    // ── Physical accounts ─────────────────────────────────────────────────────

    [HttpGet("accounts")]
    public async Task<ActionResult<List<PhysicalAccountDto>>> ListAccounts(
        [FromQuery] bool includeArchived = false, CancellationToken ct = default)
        => Ok(await _mediator.Send(new ListPhysicalAccountsQuery(includeArchived), ct));

    [HttpPost("accounts")]
    public async Task<ActionResult<PhysicalAccountDto>> CreateAccount(
        [FromBody] CreateAccountBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new CreatePhysicalAccountCommand(
            body.Name, body.AccountType ?? "Checking", body.InitialBalanceMinor,
            body.Institution, body.LastFour, body.IsIncomeAccount, body.Notes), ct));

    [HttpPost("accounts/{id:guid}/income")]
    public async Task<ActionResult<PhysicalAccountDto>> RecordIncome(
        Guid id, [FromBody] IncomeBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new RecordAccountIncomeCommand(
            id, body.AmountMinor, body.Memo, body.AllocateToEnvelopeId), ct));

    [HttpPut("accounts/{id:guid}/balance")]
    public async Task<ActionResult<PhysicalAccountDto>> SetBalance(
        Guid id, [FromBody] BalanceBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new SetAccountBalanceCommand(id, body.BalanceMinor), ct));

    [HttpPost("accounts/{id:guid}/archive")]
    public async Task<IActionResult> ArchiveAccount(Guid id, CancellationToken ct)
    {
        await _mediator.Send(new ArchivePhysicalAccountCommand(id), ct);
        return NoContent();
    }

    // ── Bills ─────────────────────────────────────────────────────────────────

    [HttpGet("bills")]
    public async Task<ActionResult<List<BillDto>>> ListBills(
        [FromQuery] bool includeEnded = false, CancellationToken ct = default)
        => Ok(await _mediator.Send(new ListBillsQuery(includeEnded), ct));

    [HttpPost("bills")]
    public async Task<ActionResult<BillDto>> CreateBill(
        [FromBody] CreateBillBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new CreateBillCommand(
            body.Name, body.AmountMinor, body.Cadence, body.EnvelopeId,
            body.PhysicalAccountId, body.Payee, body.Notes, body.AutoPay, body.StartUtc), ct));

    [HttpPost("bills/{id:guid}/pay")]
    public async Task<ActionResult<BillDto>> PayBill(
        Guid id, [FromBody] PayBillBody? body, CancellationToken ct)
        => Ok(await _mediator.Send(new PayBillCommand(
            id, body?.ActualAmountMinor, body?.Memo), ct));

    [HttpPost("bills/{id:guid}/pause")]
    public async Task<ActionResult<BillDto>> PauseBill(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new PauseBillCommand(id), ct));

    [HttpPost("bills/{id:guid}/resume")]
    public async Task<ActionResult<BillDto>> ResumeBill(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new ResumeBillCommand(id), ct));

    [HttpPost("bills/{id:guid}/end")]
    public async Task<ActionResult<BillDto>> EndBill(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new EndBillCommand(id), ct));

    [HttpPut("bills/{id:guid}/envelope")]
    public async Task<ActionResult<BillDto>> SetBillEnvelope(
        Guid id, [FromBody] SetBillEnvelopeBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new SetBillEnvelopeCommand(id, body.EnvelopeId), ct));

    // ── Allowances ────────────────────────────────────────────────────────────

    [HttpGet("allowances")]
    public async Task<ActionResult<List<AllowanceDto>>> ListAllowances(
        [FromQuery] bool includeEnded = false, CancellationToken ct = default)
        => Ok(await _mediator.Send(new ListAllowancesQuery(includeEnded), ct));

    [HttpPost("allowances")]
    public async Task<ActionResult<AllowanceDto>> CreateAllowance(
        [FromBody] CreateAllowanceBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new CreateAllowanceCommand(
            body.Name, body.BeneficiaryMemberId, body.TargetEnvelopeId,
            body.AmountMinor, body.Cadence, body.SourceEnvelopeId,
            body.RequiresApproval, body.Notes, body.StartUtc), ct));

    [HttpPost("allowances/{id:guid}/pause")]
    public async Task<ActionResult<AllowanceDto>> Pause(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new PauseAllowanceCommand(id), ct));

    [HttpPost("allowances/{id:guid}/resume")]
    public async Task<ActionResult<AllowanceDto>> Resume(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new ResumeAllowanceCommand(id), ct));

    [HttpPost("allowances/{id:guid}/end")]
    public async Task<ActionResult<AllowanceDto>> End(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new EndAllowanceCommand(id), ct));

    [HttpPut("allowances/{id:guid}/source")]
    public async Task<ActionResult<AllowanceDto>> SetSource(
        Guid id, [FromBody] SetSourceBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new SetAllowanceSourceCommand(id, body.SourceEnvelopeId), ct));

    [HttpPost("allowances/apply-due")]
    public async Task<ActionResult<object>> ApplyDue(CancellationToken ct)
    {
        var applied = await _mediator.Send(new ApplyDueAllowancesCommand(), ct);
        return Ok(new { applied });
    }

    // ── Bodies ────────────────────────────────────────────────────────────────

    public record CreateSavingsGoalBody(Guid OwnerMemberId, Guid EnvelopeId, string Name, long TargetAmountMinor);
    public record UpdateSavingsGoalBody(string Name, long TargetAmountMinor);

    public record CreateEnvelopeBody(
        string Name,
        string? Category = null,
        string? Notes = null,
        Guid? OwnerMemberId = null,
        long InitialFundMinor = 0,
        string? BackingKind = "Cash",
        Guid? PhysicalAccountId = null);

    public record RenameBody(string Name);
    public record SetBackingBody(string BackingKind, Guid? PhysicalAccountId = null);
    public record AmountBody(long AmountMinor, string? Memo = null);
    public record ExpenseBody(long AmountMinor, string? Memo = null, string? ExternalRef = null);
    public record TransferBody(
        Guid SourceEnvelopeId,
        Guid TargetEnvelopeId,
        long AmountMinor,
        string? Memo = null);

    public record CreateAccountBody(
        string Name,
        string? AccountType = "Checking",
        long InitialBalanceMinor = 0,
        string? Institution = null,
        string? LastFour = null,
        bool IsIncomeAccount = false,
        string? Notes = null);

    public record IncomeBody(
        long AmountMinor,
        string? Memo = null,
        Guid? AllocateToEnvelopeId = null);

    public record BalanceBody(long BalanceMinor);

    public record CreateBillBody(
        string Name,
        long AmountMinor,
        string Cadence,
        Guid EnvelopeId,
        Guid? PhysicalAccountId = null,
        string? Payee = null,
        string? Notes = null,
        bool AutoPay = false,
        DateTime? StartUtc = null);

    public record PayBillBody(long? ActualAmountMinor = null, string? Memo = null);
    public record SetBillEnvelopeBody(Guid EnvelopeId);

    public record CreateAllowanceBody(
        string Name,
        Guid BeneficiaryMemberId,
        Guid TargetEnvelopeId,
        long AmountMinor,
        string Cadence,
        Guid? SourceEnvelopeId = null,
        bool RequiresApproval = false,
        string? Notes = null,
        DateTime? StartUtc = null);

    public record SetSourceBody(Guid? SourceEnvelopeId);
}
