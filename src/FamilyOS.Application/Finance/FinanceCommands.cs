using FamilyOS.Application.Common;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Finance;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Application.Finance;

// ── DTOs ──────────────────────────────────────────────────────────────────────

public record BudgetEnvelopeDto(
    Guid Id,
    string Name,
    string? Category,
    string? Notes,
    long BalanceMinor,
    decimal BalanceUsd,
    string Currency,
    string Status,
    Guid? OwnerMemberId,
    Guid CreatedByMemberId,
    DateTime CreatedAtUtc,
    string BackingKind = "Cash",
    Guid? PhysicalAccountId = null);

public record LedgerEntryDto(
    Guid Id,
    Guid EnvelopeId,
    string Kind,
    long AmountMinor,
    long BalanceAfterMinor,
    Guid ActorMemberId,
    string? Memo,
    Guid? RelatedEnvelopeId,
    Guid? CorrelationId,
    Guid? RelatedAllowanceId,
    DateTime OccurredAtUtc);

public record SavingsGoalDto(
    Guid Id, Guid OwnerMemberId, Guid EnvelopeId, string Name,
    long TargetAmountMinor, long CurrentAmountMinor, string Currency,
    decimal ProgressPercent, bool IsAchieved, bool IsArchived);

public record AllowanceDto(
    Guid Id,
    string Name,
    Guid BeneficiaryMemberId,
    Guid TargetEnvelopeId,
    Guid? SourceEnvelopeId,
    long AmountMinor,
    decimal AmountUsd,
    string Cadence,
    string Status,
    DateTime StartUtc,
    DateTime? NextPayoutUtc,
    DateTime? LastPayoutUtc,
    DateTime? EndUtc,
    bool RequiresApproval,
    string? Notes);

// ── Queries / Commands ────────────────────────────────────────────────────────

public record ListEnvelopesQuery(bool IncludeArchived = false) : IRequest<List<BudgetEnvelopeDto>>;

public record GetEnvelopeQuery(Guid EnvelopeId) : IRequest<BudgetEnvelopeDto>;

public record GetEnvelopeLedgerQuery(Guid EnvelopeId, int Take = 50) : IRequest<List<LedgerEntryDto>>;

public record CreateEnvelopeCommand(
    string Name,
    string? Category = null,
    string? Notes = null,
    Guid? OwnerMemberId = null,
    long InitialFundMinor = 0,
    string BackingKind = "Cash",
    Guid? PhysicalAccountId = null
) : IRequest<BudgetEnvelopeDto>;

public record RenameEnvelopeCommand(Guid EnvelopeId, string Name) : IRequest<BudgetEnvelopeDto>;

public record FundEnvelopeCommand(Guid EnvelopeId, long AmountMinor, string? Memo = null)
    : IRequest<BudgetEnvelopeDto>;

public record RecordExpenseCommand(
    Guid EnvelopeId,
    long AmountMinor,
    string? Memo = null,
    string? ExternalRef = null
) : IRequest<BudgetEnvelopeDto>;

/// <summary>
/// Parent chooses source envelope; funds move source → target.
/// </summary>
public record TransferBetweenEnvelopesCommand(
    Guid SourceEnvelopeId,
    Guid TargetEnvelopeId,
    long AmountMinor,
    string? Memo = null
) : IRequest<(BudgetEnvelopeDto Source, BudgetEnvelopeDto Target)>;

public record ArchiveEnvelopeCommand(Guid EnvelopeId) : IRequest;

public record ListSavingsGoalsQuery(bool IncludeArchived = false, Guid? OwnerMemberId = null) : IRequest<List<SavingsGoalDto>>;
public record CreateSavingsGoalCommand(Guid OwnerMemberId, Guid EnvelopeId, string Name, long TargetAmountMinor) : IRequest<SavingsGoalDto>;
public record UpdateSavingsGoalCommand(Guid GoalId, string Name, long TargetAmountMinor) : IRequest<SavingsGoalDto>;
public record ArchiveSavingsGoalCommand(Guid GoalId) : IRequest;

public record ListAllowancesQuery(bool IncludeEnded = false) : IRequest<List<AllowanceDto>>;

public record CreateAllowanceCommand(
    string Name,
    Guid BeneficiaryMemberId,
    Guid TargetEnvelopeId,
    long AmountMinor,
    string Cadence,
    Guid? SourceEnvelopeId = null,
    bool RequiresApproval = false,
    string? Notes = null,
    DateTime? StartUtc = null
) : IRequest<AllowanceDto>;

public record PauseAllowanceCommand(Guid AllowanceId) : IRequest<AllowanceDto>;
public record ResumeAllowanceCommand(Guid AllowanceId) : IRequest<AllowanceDto>;
public record EndAllowanceCommand(Guid AllowanceId) : IRequest<AllowanceDto>;

public record SetAllowanceSourceCommand(Guid AllowanceId, Guid? SourceEnvelopeId)
    : IRequest<AllowanceDto>;

/// <summary>
/// Apply all due allowances for the household. Debits source (if set) and credits target.
/// </summary>
public record ApplyDueAllowancesCommand : IRequest<int>;

// ── Handlers ──────────────────────────────────────────────────────────────────

public class FinanceCommandHandlers :
    IRequestHandler<ListEnvelopesQuery, List<BudgetEnvelopeDto>>,
    IRequestHandler<GetEnvelopeQuery, BudgetEnvelopeDto>,
    IRequestHandler<GetEnvelopeLedgerQuery, List<LedgerEntryDto>>,
    IRequestHandler<CreateEnvelopeCommand, BudgetEnvelopeDto>,
    IRequestHandler<RenameEnvelopeCommand, BudgetEnvelopeDto>,
    IRequestHandler<FundEnvelopeCommand, BudgetEnvelopeDto>,
    IRequestHandler<RecordExpenseCommand, BudgetEnvelopeDto>,
    IRequestHandler<TransferBetweenEnvelopesCommand, (BudgetEnvelopeDto Source, BudgetEnvelopeDto Target)>,
    IRequestHandler<ArchiveEnvelopeCommand>,
    IRequestHandler<ListSavingsGoalsQuery, List<SavingsGoalDto>>,
    IRequestHandler<CreateSavingsGoalCommand, SavingsGoalDto>,
    IRequestHandler<UpdateSavingsGoalCommand, SavingsGoalDto>,
    IRequestHandler<ArchiveSavingsGoalCommand>,
    IRequestHandler<ListAllowancesQuery, List<AllowanceDto>>,
    IRequestHandler<CreateAllowanceCommand, AllowanceDto>,
    IRequestHandler<PauseAllowanceCommand, AllowanceDto>,
    IRequestHandler<ResumeAllowanceCommand, AllowanceDto>,
    IRequestHandler<EndAllowanceCommand, AllowanceDto>,
    IRequestHandler<SetAllowanceSourceCommand, AllowanceDto>,
    IRequestHandler<ApplyDueAllowancesCommand, int>
{
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserService _current;

    public FinanceCommandHandlers(IFamilyOsDbContext db, ICurrentUserService current)
    {
        _db = db;
        _current = current;
    }

    public async Task<List<BudgetEnvelopeDto>> Handle(ListEnvelopesQuery query, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        var q = _db.BudgetEnvelopes.AsNoTracking()
            .Where(e => e.FamilyId == familyId);
        if (!query.IncludeArchived)
            q = q.Where(e => e.Status == EnvelopeStatus.Active);

        // Provision one personal wallet for every active family member whenever
        // finance is opened. Repeated calls preserve existing balances and ledgers.
        var members = await _db.FamilyMembers
            .Where(m => m.FamilyId == familyId && m.IsActive)
            .ToListAsync(ct);
        var personal = await _db.BudgetEnvelopes
            .Where(e => e.FamilyId == familyId && e.OwnerMemberId != null && e.Status == EnvelopeStatus.Active)
            .ToListAsync(ct);
        var changed = false;
        foreach (var member in members)
        {
            var wallet = personal.FirstOrDefault(e => e.OwnerMemberId == member.Id);
            var isYouth = member.Role is FamilyRole.Child or FamilyRole.Teen;
            if (wallet is null)
            {
                wallet = BudgetEnvelope.Create(
                    familyId, $"{member.DisplayName}'s Wallet", memberId,
                    category: isYouth ? "Rewards" : "Personal",
                    ownerMemberId: member.Id,
                    currency: isYouth ? FinanceCurrency.Stars : FinanceCurrency.Usd);
                _db.BudgetEnvelopes.Add(wallet);
                personal.Add(wallet);
                changed = true;
            }
            else if (isYouth && wallet.Currency != FinanceCurrency.Stars)
            {
                // At the default rate, one Star equals one cent. Existing cent
                // balances retain the same value during this initial conversion.
                wallet.SetCurrency(FinanceCurrency.Stars);
                changed = true;
            }
        }
        if (changed)
            await _db.SaveChangesAsync(ct);

        if (role is FamilyRole.Child or FamilyRole.Teen)
            q = q.Where(e => e.OwnerMemberId == null || e.OwnerMemberId == memberId);

        var list = await q.OrderBy(e => e.Name).ToListAsync(ct);
        var starValueInUsd = await GetStarValueInUsdAsync(familyId, ct);
        return list.Select(envelope => ToEnvelopeDto(envelope, starValueInUsd)).ToList();
    }

    public async Task<BudgetEnvelopeDto> Handle(GetEnvelopeQuery query, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        var env = await LoadEnvelopeAsync(query.EnvelopeId, familyId, ct);
        EnsureCanView(env, memberId, role);
        return ToEnvelopeDto(env, await GetStarValueInUsdAsync(familyId, ct));
    }

    public async Task<List<LedgerEntryDto>> Handle(GetEnvelopeLedgerQuery query, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        var env = await LoadEnvelopeAsync(query.EnvelopeId, familyId, ct);
        EnsureCanView(env, memberId, role);

        var take = Math.Clamp(query.Take, 1, 200);
        return env.Ledger
            .OrderByDescending(e => e.OccurredAtUtc)
            .Take(take)
            .Select(ToLedgerDto)
            .ToList();
    }

    public async Task<BudgetEnvelopeDto> Handle(CreateEnvelopeCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);

        if (!Enum.TryParse<EnvelopeBackingKind>(cmd.BackingKind, ignoreCase: true, out var backing))
            throw new ValidationException("BackingKind", "Must be Cash or PhysicalAccount.");

        if (backing == EnvelopeBackingKind.PhysicalAccount)
        {
            if (!cmd.PhysicalAccountId.HasValue)
                throw new ValidationException("PhysicalAccountId", "Required when backing is PhysicalAccount.");
            var account = await _db.PhysicalAccounts.FirstOrDefaultAsync(
                a => a.Id == cmd.PhysicalAccountId && a.FamilyId == familyId, ct);
            if (account is null)
                throw new NotFoundException("PhysicalAccount", cmd.PhysicalAccountId.Value);
        }

        if (cmd.OwnerMemberId.HasValue)
        {
            var ownerIsActiveFamilyMember = await _db.FamilyMembers.AnyAsync(
                member => member.Id == cmd.OwnerMemberId.Value
                    && member.FamilyId == familyId
                    && member.IsActive,
                ct);
            if (!ownerIsActiveFamilyMember)
                throw new NotFoundException("FamilyMember", cmd.OwnerMemberId.Value);

            var alreadyHasWallet = await _db.BudgetEnvelopes.AnyAsync(
                envelope => envelope.FamilyId == familyId
                    && envelope.OwnerMemberId == cmd.OwnerMemberId.Value
                    && envelope.Status == EnvelopeStatus.Active,
                ct);
            if (alreadyHasWallet)
                throw new ValidationException("OwnerMemberId", "Each family member can have only one active personal wallet. Personal wallets are created automatically.");
        }

        var env = BudgetEnvelope.Create(
            familyId, cmd.Name, memberId,
            cmd.Category, cmd.Notes, cmd.OwnerMemberId,
            cmd.InitialFundMinor, memberId,
            backing, cmd.PhysicalAccountId);

        _db.BudgetEnvelopes.Add(env);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            var conflicts = ex.Entries.Select(entry =>
            {
                var key = entry.Metadata.FindPrimaryKey();
                var values = key is null
                    ? "unknown"
                    : string.Join(",", key.Properties.Select(property =>
                        $"{property.Name}={entry.Property(property.Name).CurrentValue}"));
                return $"{entry.Metadata.ClrType.Name}[{values}] state={entry.State}";
            });
            throw new InvalidOperationException(
                $"Expense persistence concurrency conflict: {string.Join("; ", conflicts)}", ex);
        }
        return ToEnvelopeDto(env, await GetStarValueInUsdAsync(familyId, ct));
    }

    public async Task<BudgetEnvelopeDto> Handle(RenameEnvelopeCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);
        var env = await LoadEnvelopeAsync(cmd.EnvelopeId, familyId, ct);
        env.Rename(cmd.Name);
        await _db.SaveChangesAsync(ct);
        return ToEnvelopeDto(env, await GetStarValueInUsdAsync(familyId, ct));
    }

    public async Task<BudgetEnvelopeDto> Handle(FundEnvelopeCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);
        var env = await LoadEnvelopeAsync(cmd.EnvelopeId, familyId, ct);
        env.Fund(cmd.AmountMinor, memberId, cmd.Memo);
        await _db.SaveChangesAsync(ct);
        return ToEnvelopeDto(env, await GetStarValueInUsdAsync(familyId, ct));
    }

    public async Task<BudgetEnvelopeDto> Handle(RecordExpenseCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        if (role == FamilyRole.Child)
            throw new ForbiddenException("Child members cannot record spending. Ask a parent or guardian for help.");

        var env = await LoadEnvelopeAsync(cmd.EnvelopeId, familyId, ct);
        if (role == FamilyRole.Teen)
        {
            if (env.OwnerMemberId != memberId)
                throw new ForbiddenException("You can only spend from your own envelope.");
        }
        else
        {
            EnsureAdultOrOwner(role);
        }

        try
        {
            env.RecordExpense(cmd.AmountMinor, memberId, cmd.Memo, cmd.ExternalRef);
        }
        catch (InvalidOperationException ex)
        {
            throw new BusinessRuleException(ex.Message);
        }

        await _db.SaveChangesAsync(ct);
        return ToEnvelopeDto(env, await GetStarValueInUsdAsync(familyId, ct));
    }

    public async Task<(BudgetEnvelopeDto Source, BudgetEnvelopeDto Target)> Handle(
        TransferBetweenEnvelopesCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);

        if (cmd.SourceEnvelopeId == cmd.TargetEnvelopeId)
            throw new ValidationException("TargetEnvelopeId", "Source and target must differ.");

        var source = await LoadEnvelopeAsync(cmd.SourceEnvelopeId, familyId, ct);
        var target = await LoadEnvelopeAsync(cmd.TargetEnvelopeId, familyId, ct);
        var correlation = Guid.NewGuid();

        try
        {
            source.TransferOut(cmd.AmountMinor, target.Id, memberId, correlation, cmd.Memo);
            target.TransferIn(cmd.AmountMinor, source.Id, memberId, correlation, cmd.Memo);
        }
        catch (InvalidOperationException ex)
        {
            throw new BusinessRuleException(ex.Message);
        }

        await _db.SaveChangesAsync(ct);
        var starValueInUsd = await GetStarValueInUsdAsync(familyId, ct);
        return (ToEnvelopeDto(source, starValueInUsd), ToEnvelopeDto(target, starValueInUsd));
    }

    public async Task Handle(ArchiveEnvelopeCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);
        var env = await LoadEnvelopeAsync(cmd.EnvelopeId, familyId, ct);
        try
        {
            env.Archive();
        }
        catch (InvalidOperationException ex)
        {
            throw new BusinessRuleException(ex.Message);
        }
        await _db.SaveChangesAsync(ct);
    }

    public async Task<List<SavingsGoalDto>> Handle(ListSavingsGoalsQuery query, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        var goals = _db.SavingsGoals.Where(goal => goal.FamilyId == familyId);
        if (!query.IncludeArchived)
            goals = goals.Where(goal => !goal.IsArchived);
        if (role is FamilyRole.Child or FamilyRole.Teen)
            goals = goals.Where(goal => goal.OwnerMemberId == memberId);
        else if (query.OwnerMemberId.HasValue)
            goals = goals.Where(goal => goal.OwnerMemberId == query.OwnerMemberId.Value);

        var rows = await goals.OrderBy(goal => goal.Name).ToListAsync(ct);
        var envelopeIds = rows.Select(goal => goal.EnvelopeId).Distinct().ToList();
        var balances = await _db.BudgetEnvelopes.AsNoTracking()
            .Where(envelope => envelope.FamilyId == familyId && envelopeIds.Contains(envelope.Id))
            .ToDictionaryAsync(envelope => envelope.Id, envelope => envelope.BalanceMinor, ct);
        return rows.Select(goal => ToSavingsGoalDto(goal,
            balances.GetValueOrDefault(goal.EnvelopeId))).ToList();
    }

    public async Task<SavingsGoalDto> Handle(CreateSavingsGoalCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        var ownerId = role is FamilyRole.Child or FamilyRole.Teen ? memberId : cmd.OwnerMemberId;
        if (ownerId == Guid.Empty)
            throw new ValidationException("OwnerMemberId", "Choose a family member for this savings goal.");

        var owner = await _db.FamilyMembers.FirstOrDefaultAsync(member =>
            member.Id == ownerId && member.FamilyId == familyId && member.IsActive, ct);
        if (owner is null)
            throw new NotFoundException("FamilyMember", ownerId);
        if ((role is FamilyRole.Child or FamilyRole.Teen) && ownerId != memberId)
            throw new ForbiddenException("You can only create savings goals for yourself.");
        if (role is not (FamilyRole.Child or FamilyRole.Teen or FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Your role cannot create savings goals.");

        var envelope = await LoadEnvelopeAsync(cmd.EnvelopeId, familyId, ct);
        if (envelope.OwnerMemberId != ownerId)
            throw new ValidationException("EnvelopeId", "Choose the personal wallet belonging to this member.");

        var goal = SavingsGoal.Create(familyId, ownerId, envelope.Id, memberId,
            cmd.Name, cmd.TargetAmountMinor, envelope.Currency);
        _db.SavingsGoals.Add(goal);
        await _db.SaveChangesAsync(ct);
        return ToSavingsGoalDto(goal, envelope.BalanceMinor);
    }

    public async Task<SavingsGoalDto> Handle(UpdateSavingsGoalCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        var goal = await _db.SavingsGoals.FirstOrDefaultAsync(item =>
            item.Id == cmd.GoalId && item.FamilyId == familyId, ct)
            ?? throw new NotFoundException("SavingsGoal", cmd.GoalId);
        if (role is FamilyRole.Child or FamilyRole.Teen)
        {
            if (goal.OwnerMemberId != memberId)
                throw new ForbiddenException("You can only update your own savings goals.");
        }
        else if (role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Your role cannot update savings goals.");

        goal.Update(cmd.Name, cmd.TargetAmountMinor);
        await _db.SaveChangesAsync(ct);
        var envelope = await LoadEnvelopeAsync(goal.EnvelopeId, familyId, ct);
        return ToSavingsGoalDto(goal, envelope.BalanceMinor);
    }

    public async Task Handle(ArchiveSavingsGoalCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        var goal = await _db.SavingsGoals.FirstOrDefaultAsync(item =>
            item.Id == cmd.GoalId && item.FamilyId == familyId, ct)
            ?? throw new NotFoundException("SavingsGoal", cmd.GoalId);
        if (role is FamilyRole.Child or FamilyRole.Teen)
        {
            if (goal.OwnerMemberId != memberId)
                throw new ForbiddenException("You can only archive your own savings goals.");
        }
        else if (role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Your role cannot archive savings goals.");
        goal.Archive();
        await _db.SaveChangesAsync(ct);
    }

    public async Task<List<AllowanceDto>> Handle(ListAllowancesQuery query, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        var q = _db.Allowances.AsNoTracking().Where(a => a.FamilyId == familyId);
        if (!query.IncludeEnded)
            q = q.Where(a => a.Status != AllowanceStatus.Ended);
        if (role is FamilyRole.Child or FamilyRole.Teen)
            q = q.Where(a => a.BeneficiaryMemberId == memberId);

        var list = await q.OrderBy(a => a.Name).ToListAsync(ct);
        return list.Select(ToAllowanceDto).ToList();
    }

    public async Task<AllowanceDto> Handle(CreateAllowanceCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);

        if (!Enum.TryParse<AllowanceCadence>(cmd.Cadence, ignoreCase: true, out var cadence))
            throw new ValidationException("Cadence", "Cadence must be Weekly, BiWeekly, or Monthly.");

        var beneficiaryIsActiveFamilyMember = await _db.FamilyMembers.AnyAsync(
            member => member.Id == cmd.BeneficiaryMemberId
                && member.FamilyId == familyId
                && member.IsActive,
            ct);
        if (!beneficiaryIsActiveFamilyMember)
            throw new NotFoundException("FamilyMember", cmd.BeneficiaryMemberId);

        await LoadEnvelopeAsync(cmd.TargetEnvelopeId, familyId, ct);
        if (cmd.SourceEnvelopeId.HasValue)
            await LoadEnvelopeAsync(cmd.SourceEnvelopeId.Value, familyId, ct);

        var allowance = Allowance.Create(
            familyId, cmd.Name, cmd.BeneficiaryMemberId, cmd.TargetEnvelopeId,
            cmd.AmountMinor, cadence, memberId,
            cmd.StartUtc, cmd.SourceEnvelopeId, cmd.RequiresApproval, cmd.Notes);

        _db.Allowances.Add(allowance);
        await _db.SaveChangesAsync(ct);
        return ToAllowanceDto(allowance);
    }

    public async Task<AllowanceDto> Handle(PauseAllowanceCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);
        var a = await LoadAllowanceAsync(cmd.AllowanceId, familyId, ct);
        a.Pause();
        await _db.SaveChangesAsync(ct);
        return ToAllowanceDto(a);
    }

    public async Task<AllowanceDto> Handle(ResumeAllowanceCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);
        var a = await LoadAllowanceAsync(cmd.AllowanceId, familyId, ct);
        a.Resume();
        await _db.SaveChangesAsync(ct);
        return ToAllowanceDto(a);
    }

    public async Task<AllowanceDto> Handle(EndAllowanceCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);
        var a = await LoadAllowanceAsync(cmd.AllowanceId, familyId, ct);
        a.End();
        await _db.SaveChangesAsync(ct);
        return ToAllowanceDto(a);
    }

    public async Task<AllowanceDto> Handle(SetAllowanceSourceCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);
        var a = await LoadAllowanceAsync(cmd.AllowanceId, familyId, ct);
        if (cmd.SourceEnvelopeId.HasValue)
            await LoadEnvelopeAsync(cmd.SourceEnvelopeId.Value, familyId, ct);
        a.SetSourceEnvelope(cmd.SourceEnvelopeId);
        await _db.SaveChangesAsync(ct);
        return ToAllowanceDto(a);
    }

    public async Task<int> Handle(ApplyDueAllowancesCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        EnsureAdultOrOwner(role);

        var family = await _db.Families.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == familyId, ct)
            ?? throw new NotFoundException("Family", familyId);
        var now = DateTime.UtcNow;
        var due = await _db.Allowances
            .Where(a => a.FamilyId == familyId && a.Status == AllowanceStatus.Active)
            .ToListAsync(ct);

        var applied = 0;
        foreach (var a in due.Where(x => x.IsDue(now)))
        {
            if (a.RequiresApproval)
                continue;

            var target = await LoadEnvelopeAsync(a.TargetEnvelopeId, familyId, ct);

            try
            {
                var targetAmount = target.Currency == FinanceCurrency.Stars
                    ? family.ConvertUsdMinorToStars(a.AmountMinor)
                    : a.AmountMinor;

                if (a.SourceEnvelopeId.HasValue)
                {
                    var source = await LoadEnvelopeAsync(a.SourceEnvelopeId.Value, familyId, ct);
                    var payoutUsdMinor = target.Currency == FinanceCurrency.Stars
                        ? family.ConvertStarsToUsdMinor(targetAmount)
                        : a.AmountMinor;
                    var sourceAmount = source.Currency == FinanceCurrency.Stars
                        ? family.ConvertUsdMinorToStars(payoutUsdMinor)
                        : payoutUsdMinor;
                    var correlation = Guid.NewGuid();
                    source.TransferOut(sourceAmount, target.Id, memberId, correlation,
                        $"Allowance: {a.Name}");
                    target.TransferIn(targetAmount, source.Id, memberId, correlation,
                        $"Allowance: {a.Name}");
                }
                else
                {
                    target.ReceiveAllowancePayout(targetAmount, memberId, a.Id, $"Allowance: {a.Name}");
                }

                a.RecordPayout(now);
                applied++;
            }
            catch (InvalidOperationException)
            {
            }
        }

        if (applied > 0)
            await _db.SaveChangesAsync(ct);
        return applied;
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

    private async Task<Allowance> LoadAllowanceAsync(Guid id, Guid familyId, CancellationToken ct)
    {
        var a = await _db.Allowances
            .FirstOrDefaultAsync(x => x.Id == id && x.FamilyId == familyId, ct);
        if (a is null)
            throw new NotFoundException("Allowance", id);
        return a;
    }

    private static void EnsureAdultOrOwner(FamilyRole role)
    {
        if (role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only adults or the owner can manage household finance.");
    }

    private static void EnsureCanView(BudgetEnvelope env, Guid memberId, FamilyRole role)
    {
        if (role is FamilyRole.Child or FamilyRole.Teen)
        {
            if (env.OwnerMemberId.HasValue && env.OwnerMemberId != memberId)
                throw new ForbiddenException("You cannot view this envelope.");
        }
    }

    private async Task<decimal> GetStarValueInUsdAsync(Guid familyId, CancellationToken ct)
    {
        var value = await _db.Families.AsNoTracking()
            .Where(family => family.Id == familyId)
            .Select(family => family.StarValueInUsd)
            .FirstOrDefaultAsync(ct);
        if (value <= 0m)
            throw new NotFoundException("Family", familyId);
        return value;
    }

    private static SavingsGoalDto ToSavingsGoalDto(SavingsGoal goal, long balanceMinor) => new(
        goal.Id, goal.OwnerMemberId, goal.EnvelopeId, goal.Name,
        goal.TargetAmountMinor, balanceMinor,
        goal.Currency == FinanceCurrency.Stars ? "Stars" : "USD",
        goal.ProgressPercent(balanceMinor), goal.IsAchieved(balanceMinor), goal.IsArchived);

    private static BudgetEnvelopeDto ToEnvelopeDto(BudgetEnvelope e, decimal starValueInUsd) => new(
        e.Id, e.Name, e.Category, e.Notes,
        e.BalanceMinor,
        e.Currency == FinanceCurrency.Stars ? e.BalanceMinor * starValueInUsd : e.BalanceUsd,
        e.Currency == FinanceCurrency.Stars ? "Stars" : "USD",
        e.Status.ToString(),
        e.OwnerMemberId, e.CreatedByMemberId, e.CreatedAtUtc,
        e.BackingKind.ToString(), e.PhysicalAccountId);

    private static LedgerEntryDto ToLedgerDto(EnvelopeLedgerEntry e) => new(
        e.Id, e.EnvelopeId, e.Kind.ToString(),
        e.AmountMinor, e.BalanceAfterMinor,
        e.ActorMemberId, e.Memo,
        e.RelatedEnvelopeId, e.CorrelationId, e.RelatedAllowanceId,
        e.OccurredAtUtc);

    private static AllowanceDto ToAllowanceDto(Allowance a) => new(
        a.Id, a.Name, a.BeneficiaryMemberId, a.TargetEnvelopeId, a.SourceEnvelopeId,
        a.AmountMinor, a.AmountMinor / 100m,
        a.Cadence.ToString(), a.Status.ToString(),
        a.StartUtc, a.NextPayoutUtc, a.LastPayoutUtc, a.EndUtc,
        a.RequiresApproval, a.Notes);
}
