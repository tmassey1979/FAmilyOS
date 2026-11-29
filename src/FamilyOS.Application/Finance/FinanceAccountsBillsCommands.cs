using FamilyOS.Application.Common;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Finance;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Application.Finance;

// ── DTOs ──────────────────────────────────────────────────────────────────────

public record PhysicalAccountDto(
    Guid Id,
    string Name,
    string AccountType,
    string Status,
    string? Institution,
    string? LastFour,
    long BalanceMinor,
    decimal BalanceUsd,
    bool IsIncomeAccount,
    string? Notes,
    Guid CreatedByMemberId,
    DateTime CreatedAtUtc);

public record BillDto(
    Guid Id,
    string Name,
    string? Payee,
    string? Notes,
    long AmountMinor,
    decimal AmountUsd,
    string Cadence,
    string Status,
    Guid EnvelopeId,
    Guid? PhysicalAccountId,
    DateTime StartUtc,
    DateTime? NextDueUtc,
    DateTime? LastPaidUtc,
    DateTime? EndUtc,
    bool AutoPay);

// ── Accounts ──────────────────────────────────────────────────────────────────

public record ListPhysicalAccountsQuery(bool IncludeArchived = false) : IRequest<List<PhysicalAccountDto>>;

public record CreatePhysicalAccountCommand(
    string Name,
    string AccountType = "Checking",
    long InitialBalanceMinor = 0,
    string? Institution = null,
    string? LastFour = null,
    bool IsIncomeAccount = false,
    string? Notes = null
) : IRequest<PhysicalAccountDto>;

public record RecordAccountIncomeCommand(
    Guid AccountId,
    long AmountMinor,
    string? Memo = null,
    Guid? AllocateToEnvelopeId = null
) : IRequest<PhysicalAccountDto>;

public record SetAccountBalanceCommand(Guid AccountId, long BalanceMinor) : IRequest<PhysicalAccountDto>;

public record ArchivePhysicalAccountCommand(Guid AccountId) : IRequest;

// ── Envelope backing ──────────────────────────────────────────────────────────

public record SetEnvelopeBackingCommand(
    Guid EnvelopeId,
    string BackingKind,
    Guid? PhysicalAccountId
) : IRequest<BudgetEnvelopeDto>;

// ── Bills ─────────────────────────────────────────────────────────────────────

public record ListBillsQuery(bool IncludeEnded = false) : IRequest<List<BillDto>>;

public record CreateBillCommand(
    string Name,
    long AmountMinor,
    string Cadence,
    Guid EnvelopeId,
    Guid? PhysicalAccountId = null,
    string? Payee = null,
    string? Notes = null,
    bool AutoPay = false,
    DateTime? StartUtc = null
) : IRequest<BillDto>;

public record PayBillCommand(
    Guid BillId,
    long? ActualAmountMinor = null,
    string? Memo = null
) : IRequest<BillDto>;

public record PauseBillCommand(Guid BillId) : IRequest<BillDto>;
public record ResumeBillCommand(Guid BillId) : IRequest<BillDto>;
public record EndBillCommand(Guid BillId) : IRequest<BillDto>;

public record SetBillEnvelopeCommand(Guid BillId, Guid EnvelopeId) : IRequest<BillDto>;

// ── Handlers ──────────────────────────────────────────────────────────────────

public class FinanceAccountsBillsHandlers :
    IRequestHandler<ListPhysicalAccountsQuery, List<PhysicalAccountDto>>,
    IRequestHandler<CreatePhysicalAccountCommand, PhysicalAccountDto>,
    IRequestHandler<RecordAccountIncomeCommand, PhysicalAccountDto>,
    IRequestHandler<SetAccountBalanceCommand, PhysicalAccountDto>,
    IRequestHandler<ArchivePhysicalAccountCommand>,
    IRequestHandler<SetEnvelopeBackingCommand, BudgetEnvelopeDto>,
    IRequestHandler<ListBillsQuery, List<BillDto>>,
    IRequestHandler<CreateBillCommand, BillDto>,
    IRequestHandler<PayBillCommand, BillDto>,
    IRequestHandler<PauseBillCommand, BillDto>,
    IRequestHandler<ResumeBillCommand, BillDto>,
    IRequestHandler<EndBillCommand, BillDto>,
    IRequestHandler<SetBillEnvelopeCommand, BillDto>
{
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserService _current;

    public FinanceAccountsBillsHandlers(IFamilyOsDbContext db, ICurrentUserService current)
    {
        _db = db;
        _current = current;
    }

    public async Task<List<PhysicalAccountDto>> Handle(ListPhysicalAccountsQuery query, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);

        var q = _db.PhysicalAccounts.AsNoTracking().Where(a => a.FamilyId == familyId);
        if (!query.IncludeArchived)
            q = q.Where(a => a.Status == PhysicalAccountStatus.Active);

        var list = await q.OrderBy(a => a.Name).ToListAsync(ct);
        return list.Select(ToAccountDto).ToList();
    }

    public async Task<PhysicalAccountDto> Handle(CreatePhysicalAccountCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);

        if (!Enum.TryParse<PhysicalAccountType>(cmd.AccountType, ignoreCase: true, out var type))
            throw new ValidationException("AccountType", "Must be Checking, Savings, Cash, Credit, or Other.");

        var account = PhysicalAccount.Create(
            familyId, cmd.Name, memberId, type,
            cmd.InitialBalanceMinor, cmd.Institution, cmd.LastFour,
            cmd.IsIncomeAccount, cmd.Notes);

        _db.PhysicalAccounts.Add(account);
        await _db.SaveChangesAsync(ct);
        return ToAccountDto(account);
    }

    public async Task<PhysicalAccountDto> Handle(RecordAccountIncomeCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);

        var account = await LoadAccountAsync(cmd.AccountId, familyId, ct);
        try
        {
            account.RecordIncome(cmd.AmountMinor, cmd.Memo);
        }
        catch (InvalidOperationException ex)
        {
            throw new BusinessRuleException(ex.Message);
        }

        // Optional: allocate into an envelope (debits account, funds envelope)
        if (cmd.AllocateToEnvelopeId.HasValue)
        {
            var env = await LoadEnvelopeAsync(cmd.AllocateToEnvelopeId.Value, familyId, ct);
            if (env.BackingKind == EnvelopeBackingKind.PhysicalAccount
                && env.PhysicalAccountId != account.Id)
            {
                throw new BusinessRuleException(
                    "Envelope is backed by a different account. Change backing or allocate without debit.");
            }

            try
            {
                account.Debit(cmd.AmountMinor);
                env.Fund(cmd.AmountMinor, memberId, cmd.Memo ?? "Income allocation");
            }
            catch (InvalidOperationException ex)
            {
                throw new BusinessRuleException(ex.Message);
            }
        }

        await _db.SaveChangesAsync(ct);
        return ToAccountDto(account);
    }

    public async Task<PhysicalAccountDto> Handle(SetAccountBalanceCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);
        var account = await LoadAccountAsync(cmd.AccountId, familyId, ct);
        try
        {
            account.SetBalance(cmd.BalanceMinor);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            throw new BusinessRuleException(ex.Message);
        }
        await _db.SaveChangesAsync(ct);
        return ToAccountDto(account);
    }

    public async Task Handle(ArchivePhysicalAccountCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);
        var account = await LoadAccountAsync(cmd.AccountId, familyId, ct);

        var backed = await _db.BudgetEnvelopes.CountAsync(
            e => e.FamilyId == familyId
                 && e.PhysicalAccountId == account.Id
                 && e.Status == EnvelopeStatus.Active, ct);
        if (backed > 0)
            throw new BusinessRuleException(
                $"Cannot archive: {backed} active envelope(s) are still backed by this account.");

        try
        {
            account.Archive();
        }
        catch (InvalidOperationException ex)
        {
            throw new BusinessRuleException(ex.Message);
        }
        await _db.SaveChangesAsync(ct);
    }

    public async Task<BudgetEnvelopeDto> Handle(SetEnvelopeBackingCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);

        if (!Enum.TryParse<EnvelopeBackingKind>(cmd.BackingKind, ignoreCase: true, out var kind))
            throw new ValidationException("BackingKind", "Must be Cash or PhysicalAccount.");

        if (kind == EnvelopeBackingKind.PhysicalAccount)
        {
            if (!cmd.PhysicalAccountId.HasValue)
                throw new ValidationException("PhysicalAccountId", "Required when backing is PhysicalAccount.");
            await LoadAccountAsync(cmd.PhysicalAccountId.Value, familyId, ct);
        }

        var env = await LoadEnvelopeAsync(cmd.EnvelopeId, familyId, ct);
        try
        {
            env.SetBacking(kind, cmd.PhysicalAccountId);
        }
        catch (ArgumentException ex)
        {
            throw new ValidationException("Backing", ex.Message);
        }

        await _db.SaveChangesAsync(ct);
        return ToEnvelopeDto(env);
    }

    public async Task<List<BillDto>> Handle(ListBillsQuery query, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);

        var q = _db.Bills.AsNoTracking().Where(b => b.FamilyId == familyId);
        if (!query.IncludeEnded)
            q = q.Where(b => b.Status != BillStatus.Ended);

        var list = await q.OrderBy(b => b.NextDueUtc).ThenBy(b => b.Name).ToListAsync(ct);
        return list.Select(ToBillDto).ToList();
    }

    public async Task<BillDto> Handle(CreateBillCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);

        if (!Enum.TryParse<BillCadence>(cmd.Cadence, ignoreCase: true, out var cadence))
            throw new ValidationException("Cadence",
                "Must be Weekly, BiWeekly, Monthly, Quarterly, Yearly, or OneTime.");

        await LoadEnvelopeAsync(cmd.EnvelopeId, familyId, ct);
        if (cmd.PhysicalAccountId.HasValue)
            await LoadAccountAsync(cmd.PhysicalAccountId.Value, familyId, ct);

        var bill = Bill.Create(
            familyId, cmd.Name, cmd.AmountMinor, cadence, cmd.EnvelopeId, memberId,
            cmd.StartUtc, cmd.PhysicalAccountId, cmd.Payee, cmd.Notes, cmd.AutoPay);

        _db.Bills.Add(bill);
        await _db.SaveChangesAsync(ct);
        return ToBillDto(bill);
    }

    public async Task<BillDto> Handle(PayBillCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);

        var bill = await LoadBillAsync(cmd.BillId, familyId, ct);
        var amount = cmd.ActualAmountMinor ?? bill.AmountMinor;
        var env = await LoadEnvelopeAsync(bill.EnvelopeId, familyId, ct);

        try
        {
            env.RecordBillPayment(amount, memberId, bill.Id, cmd.Memo ?? $"Bill: {bill.Name}");

            // If bill names a physical account, debit book balance when it matches envelope backing
            if (bill.PhysicalAccountId.HasValue)
            {
                var account = await LoadAccountAsync(bill.PhysicalAccountId.Value, familyId, ct);
                // Prefer explicit bill account; only debit if envelope is backed by same account or cash
                if (env.BackingKind == EnvelopeBackingKind.PhysicalAccount
                    && env.PhysicalAccountId == account.Id)
                {
                    account.Debit(amount);
                }
                else if (env.BackingKind == EnvelopeBackingKind.Cash)
                {
                    // Cash-backed envelope: optional mirror debit on named pay-from account
                    account.Debit(amount);
                }
            }
            else if (env.BackingKind == EnvelopeBackingKind.PhysicalAccount
                     && env.PhysicalAccountId.HasValue)
            {
                var account = await LoadAccountAsync(env.PhysicalAccountId.Value, familyId, ct);
                account.Debit(amount);
            }

            bill.RecordPayment(DateTime.UtcNow, amount);
        }
        catch (InvalidOperationException ex)
        {
            throw new BusinessRuleException(ex.Message);
        }

        await _db.SaveChangesAsync(ct);
        return ToBillDto(bill);
    }

    public async Task<BillDto> Handle(PauseBillCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);
        var bill = await LoadBillAsync(cmd.BillId, familyId, ct);
        bill.Pause();
        await _db.SaveChangesAsync(ct);
        return ToBillDto(bill);
    }

    public async Task<BillDto> Handle(ResumeBillCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);
        var bill = await LoadBillAsync(cmd.BillId, familyId, ct);
        bill.Resume();
        await _db.SaveChangesAsync(ct);
        return ToBillDto(bill);
    }

    public async Task<BillDto> Handle(EndBillCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);
        var bill = await LoadBillAsync(cmd.BillId, familyId, ct);
        bill.End();
        await _db.SaveChangesAsync(ct);
        return ToBillDto(bill);
    }

    public async Task<BillDto> Handle(SetBillEnvelopeCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);
        await LoadEnvelopeAsync(cmd.EnvelopeId, familyId, ct);
        var bill = await LoadBillAsync(cmd.BillId, familyId, ct);
        bill.SetEnvelope(cmd.EnvelopeId);
        await _db.SaveChangesAsync(ct);
        return ToBillDto(bill);
    }

    private async Task<PhysicalAccount> LoadAccountAsync(Guid id, Guid familyId, CancellationToken ct)
    {
        var a = await _db.PhysicalAccounts
            .FirstOrDefaultAsync(x => x.Id == id && x.FamilyId == familyId, ct);
        if (a is null)
            throw new NotFoundException("PhysicalAccount", id);
        return a;
    }

    private async Task<BudgetEnvelope> LoadEnvelopeAsync(Guid id, Guid familyId, CancellationToken ct)
    {
        var env = await _db.BudgetEnvelopes
            .Include(e => e.Ledger)
            .FirstOrDefaultAsync(e => e.Id == id && e.FamilyId == familyId, ct);
        if (env is null)
            throw new NotFoundException("BudgetEnvelope", id);
        return env;
    }

    private async Task<Bill> LoadBillAsync(Guid id, Guid familyId, CancellationToken ct)
    {
        var b = await _db.Bills.FirstOrDefaultAsync(x => x.Id == id && x.FamilyId == familyId, ct);
        if (b is null)
            throw new NotFoundException("Bill", id);
        return b;
    }

    private static void EnsureAdultOrOwner(FamilyRole role)
    {
        if (role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only adults or the owner can manage household finance.");
    }

    private static PhysicalAccountDto ToAccountDto(PhysicalAccount a) => new(
        a.Id, a.Name, a.AccountType.ToString(), a.Status.ToString(),
        a.Institution, a.LastFour, a.BalanceMinor, a.BalanceUsd,
        a.IsIncomeAccount, a.Notes, a.CreatedByMemberId, a.CreatedAtUtc);

    private static BillDto ToBillDto(Bill b) => new(
        b.Id, b.Name, b.Payee, b.Notes, b.AmountMinor, b.AmountUsd,
        b.Cadence.ToString(), b.Status.ToString(),
        b.EnvelopeId, b.PhysicalAccountId,
        b.StartUtc, b.NextDueUtc, b.LastPaidUtc, b.EndUtc, b.AutoPay);

    private static BudgetEnvelopeDto ToEnvelopeDto(BudgetEnvelope e) => new(
        e.Id, e.Name, e.Category, e.Notes,
        e.BalanceMinor, e.BalanceUsd,
        BudgetEnvelope.DefaultCurrencyCode,
        e.Status.ToString(),
        e.OwnerMemberId, e.CreatedByMemberId, e.CreatedAtUtc,
        e.BackingKind.ToString(), e.PhysicalAccountId);
}
