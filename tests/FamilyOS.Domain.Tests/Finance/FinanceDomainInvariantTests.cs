using FamilyOS.Domain.Finance;

namespace FamilyOS.Domain.Tests.Finance;

public sealed class FinanceDomainInvariantTests
{
    private static readonly Guid FamilyId = Guid.NewGuid();
    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid MemberId = Guid.NewGuid();

    [Fact]
    public void BudgetEnvelope_Create_validates_tenant_owner_and_initial_balance()
    {
        Assert.Throws<ArgumentException>(() => BudgetEnvelope.Create(Guid.Empty, "Food", OwnerId));
        Assert.Throws<ArgumentException>(() => BudgetEnvelope.Create(FamilyId, " ", OwnerId));
        Assert.Throws<ArgumentException>(() => BudgetEnvelope.Create(FamilyId, "Food", Guid.Empty));
        Assert.Throws<ArgumentException>(() => BudgetEnvelope.Create(FamilyId, "Food", OwnerId, initialFundMinor: -1));
    }

    [Fact]
    public void BudgetEnvelope_Create_validates_backing_and_normalizes_metadata()
    {
        var physicalAccountId = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => BudgetEnvelope.Create(
            FamilyId, "Food", OwnerId, backingKind: EnvelopeBackingKind.PhysicalAccount));
        Assert.Throws<ArgumentException>(() => BudgetEnvelope.Create(
            FamilyId, "Food", OwnerId, backingKind: EnvelopeBackingKind.PhysicalAccount,
            physicalAccountId: Guid.Empty));
        Assert.Throws<ArgumentException>(() => BudgetEnvelope.Create(
            FamilyId, "Food", OwnerId, physicalAccountId: physicalAccountId));

        var envelope = BudgetEnvelope.Create(
            FamilyId, "  Groceries  ", OwnerId, category: "  Household  ", notes: "  Weekly  ",
            backingKind: EnvelopeBackingKind.PhysicalAccount, physicalAccountId: physicalAccountId);

        Assert.Equal("Groceries", envelope.Name);
        Assert.Equal("Household", envelope.Category);
        Assert.Equal("Weekly", envelope.Notes);
        Assert.Equal(EnvelopeBackingKind.PhysicalAccount, envelope.BackingKind);
        Assert.Equal(physicalAccountId, envelope.PhysicalAccountId);
    }

    [Fact]
    public void BudgetEnvelope_Funding_expenses_and_bill_payments_keep_signed_ledger_balances()
    {
        var envelope = BudgetEnvelope.Create(FamilyId, "Food", OwnerId, initialFundMinor: 5000);
        var expense = envelope.RecordExpense(1200, MemberId, "Market", "receipt-1");
        var billId = Guid.NewGuid();
        var bill = envelope.RecordBillPayment(800, OwnerId, billId);

        Assert.Equal(3000, envelope.BalanceMinor);
        Assert.Equal(-1200, expense.AmountMinor);
        Assert.Equal(3800, expense.BalanceAfterMinor);
        Assert.Equal("receipt-1", expense.ExternalRef);
        Assert.Equal(LedgerEntryKind.BillPayment, bill.Kind);
        Assert.Equal(-800, bill.AmountMinor);
        Assert.Equal(billId.ToString("N"), bill.ExternalRef);
        Assert.Equal(3000, bill.BalanceAfterMinor);
    }

    [Fact]
    public void BudgetEnvelope_Rejects_nonpositive_funding_expenses_and_bill_payments()
    {
        var envelope = BudgetEnvelope.Create(FamilyId, "Food", OwnerId);
        Assert.Throws<ArgumentException>(() => envelope.Fund(0, OwnerId));
        Assert.Throws<ArgumentException>(() => envelope.Fund(-1, OwnerId));
        Assert.Throws<ArgumentException>(() => envelope.RecordExpense(0, OwnerId));
        Assert.Throws<ArgumentException>(() => envelope.RecordBillPayment(-1, OwnerId, Guid.NewGuid()));
        Assert.Empty(envelope.Ledger);
        Assert.Equal(0, envelope.BalanceMinor);
    }

    [Fact]
    public void BudgetEnvelope_Rejects_overdrafts_without_mutating_balance()
    {
        var envelope = BudgetEnvelope.Create(FamilyId, "Food", OwnerId, initialFundMinor: 1000);

        Assert.Throws<InvalidOperationException>(() => envelope.RecordExpense(1001, OwnerId));
        Assert.Throws<InvalidOperationException>(() => envelope.RecordBillPayment(1001, OwnerId, Guid.NewGuid()));
        Assert.Equal(1000, envelope.BalanceMinor);
        Assert.Single(envelope.Ledger);
    }

    [Fact]
    public void BudgetEnvelope_Transfers_create_linked_entries_and_update_both_balances()
    {
        var source = BudgetEnvelope.Create(FamilyId, "General", OwnerId, initialFundMinor: 5000);
        var target = BudgetEnvelope.Create(FamilyId, "Allowance", OwnerId);
        var correlationId = Guid.NewGuid();

        var debit = source.TransferOut(1500, target.Id, OwnerId, correlationId, "Allowance transfer");
        var credit = target.TransferIn(1500, source.Id, MemberId, correlationId, "Allowance transfer");

        Assert.Equal(3500, source.BalanceMinor);
        Assert.Equal(1500, target.BalanceMinor);
        Assert.Equal(LedgerEntryKind.TransferOut, debit.Kind);
        Assert.Equal(LedgerEntryKind.TransferIn, credit.Kind);
        Assert.Equal(-1500, debit.AmountMinor);
        Assert.Equal(1500, credit.AmountMinor);
        Assert.Equal(target.Id, debit.RelatedEnvelopeId);
        Assert.Equal(source.Id, credit.RelatedEnvelopeId);
        Assert.Equal(correlationId, debit.CorrelationId);
        Assert.Equal(correlationId, credit.CorrelationId);
    }

    [Fact]
    public void BudgetEnvelope_Rejects_invalid_transfers_and_adjustments()
    {
        var envelope = BudgetEnvelope.Create(FamilyId, "General", OwnerId, initialFundMinor: 1000);
        Assert.Throws<ArgumentException>(() => envelope.TransferOut(0, Guid.NewGuid(), OwnerId, Guid.NewGuid()));
        Assert.Throws<InvalidOperationException>(() => envelope.TransferOut(100, envelope.Id, OwnerId, Guid.NewGuid()));
        Assert.Throws<InvalidOperationException>(() => envelope.TransferOut(1001, Guid.NewGuid(), OwnerId, Guid.NewGuid()));
        Assert.Throws<ArgumentException>(() => envelope.Adjust(0, OwnerId, "Correction"));
        Assert.Throws<ArgumentException>(() => envelope.Adjust(100, OwnerId, " "));
        Assert.Throws<InvalidOperationException>(() => envelope.Adjust(-1001, OwnerId, "Correction"));
        Assert.Equal(1000, envelope.BalanceMinor);
    }

    [Fact]
    public void BudgetEnvelope_Adjustments_and_allowance_payouts_record_audit_entries()
    {
        var envelope = BudgetEnvelope.Create(FamilyId, "Allowance", OwnerId, initialFundMinor: 1000);
        var adjustment = envelope.Adjust(-250, OwnerId, "  Reconciliation  ");
        var allowanceId = Guid.NewGuid();
        var payout = envelope.ReceiveAllowancePayout(500, OwnerId, allowanceId, "  Weekly payout  ");

        Assert.Equal(1250, envelope.BalanceMinor);
        Assert.Equal(LedgerEntryKind.Adjustment, adjustment.Kind);
        Assert.Equal(-250, adjustment.AmountMinor);
        Assert.Equal("Reconciliation", adjustment.Memo);
        Assert.Equal(LedgerEntryKind.AllowancePayout, payout.Kind);
        Assert.Equal(allowanceId, payout.RelatedAllowanceId);
        Assert.Equal("Weekly payout", payout.Memo);
    }

    [Fact]
    public void BudgetEnvelope_Backing_can_change_and_archive_requires_zero_balance()
    {
        var accountId = Guid.NewGuid();
        var envelope = BudgetEnvelope.Create(FamilyId, "Temporary", OwnerId,
            backingKind: EnvelopeBackingKind.PhysicalAccount, physicalAccountId: accountId);

        envelope.SetBacking(EnvelopeBackingKind.Cash, null);
        Assert.Equal(EnvelopeBackingKind.Cash, envelope.BackingKind);
        Assert.Null(envelope.PhysicalAccountId);

        envelope.Archive();
        Assert.Equal(EnvelopeStatus.Archived, envelope.Status);
        Assert.Throws<InvalidOperationException>(() => envelope.Fund(100, OwnerId));
        envelope.Reactivate();
        envelope.Rename("Reactivated");
        Assert.Equal(EnvelopeStatus.Active, envelope.Status);
        Assert.Equal("Reactivated", envelope.Name);
    }

    [Fact]
    public void BudgetEnvelope_Cannot_archive_nonzero_balance_and_formats_usd_minor_units()
    {
        var envelope = BudgetEnvelope.Create(FamilyId, "Savings", OwnerId, initialFundMinor: 1234);
        Assert.Throws<InvalidOperationException>(() => envelope.Archive());
        Assert.Equal("$12.34", BudgetEnvelope.FormatUsd(1234));
        Assert.Equal(12.34m, envelope.BalanceUsd);
    }

    [Fact]
    public void PhysicalAccount_Create_validates_required_fields_and_last_four()
    {
        Assert.Throws<ArgumentException>(() => PhysicalAccount.Create(Guid.Empty, "Checking", OwnerId));
        Assert.Throws<ArgumentException>(() => PhysicalAccount.Create(FamilyId, " ", OwnerId));
        Assert.Throws<ArgumentException>(() => PhysicalAccount.Create(FamilyId, "Checking", Guid.Empty));
        Assert.Throws<ArgumentException>(() => PhysicalAccount.Create(FamilyId, "Checking", OwnerId, initialBalanceMinor: -1));
        Assert.Throws<ArgumentException>(() => PhysicalAccount.Create(FamilyId, "Checking", OwnerId, lastFour: "123"));
        Assert.Throws<ArgumentException>(() => PhysicalAccount.Create(FamilyId, "Checking", OwnerId, lastFour: "12A4"));
    }

    [Fact]
    public void PhysicalAccount_Balance_operations_prevent_negative_balances()
    {
        var account = PhysicalAccount.Create(FamilyId, "  Checking  ", OwnerId,
            initialBalanceMinor: 1000, institution: "  Bank  ", lastFour: " 1234 ");

        account.RecordIncome(500);
        account.Debit(300);
        account.Credit(200);

        Assert.Equal("Checking", account.Name);
        Assert.Equal("Bank", account.Institution);
        Assert.Equal("1234", account.LastFour);
        Assert.Equal(1400, account.BalanceMinor);
        Assert.Throws<ArgumentException>(() => account.RecordIncome(0));
        Assert.Throws<ArgumentException>(() => account.Debit(-1));
        Assert.Throws<InvalidOperationException>(() => account.Debit(1401));
        Assert.Throws<ArgumentException>(() => account.Credit(0));
        Assert.Throws<ArgumentException>(() => account.SetBalance(-1));
        Assert.Equal(1400, account.BalanceMinor);
    }

    [Fact]
    public void PhysicalAccount_Archive_requires_zero_balance_and_can_be_reactivated()
    {
        var account = PhysicalAccount.Create(FamilyId, "Cash", OwnerId, initialBalanceMinor: 100);
        Assert.Throws<InvalidOperationException>(() => account.Archive());
        account.SetBalance(0);
        account.Archive();
        Assert.Equal(PhysicalAccountStatus.Archived, account.Status);
        Assert.Throws<InvalidOperationException>(() => account.Debit(1));
        account.Reactivate();
        account.Rename("Wallet");
        Assert.Equal(PhysicalAccountStatus.Active, account.Status);
        Assert.Equal("Wallet", account.Name);
    }

    [Fact]
    public void Allowance_Create_and_payout_schedule_enforce_valid_state_transitions()
    {
        var start = new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);
        var target = Guid.NewGuid();
        var source = Guid.NewGuid();
        var allowance = Allowance.Create(FamilyId, "Weekly allowance", MemberId, target,
            2500, AllowanceCadence.Weekly, OwnerId, start, source, requiresApproval: true, notes: "  Chores  ");

        Assert.Equal("Weekly allowance", allowance.Name);
        Assert.Equal(2500, allowance.AmountMinor);
        Assert.Equal(source, allowance.SourceEnvelopeId);
        Assert.Equal(target, allowance.TargetEnvelopeId);
        Assert.True(allowance.RequiresApproval);
        Assert.Equal("Chores", allowance.Notes);
        Assert.True(allowance.IsDue(start));

        allowance.RecordPayout(start);
        Assert.Equal(start, allowance.LastPayoutUtc);
        Assert.Equal(start.AddDays(7), allowance.NextPayoutUtc);
        Assert.False(allowance.IsDue(start));

        allowance.Pause();
        Assert.False(allowance.IsDue(start.AddDays(8)));
        allowance.Resume();
        Assert.Equal(AllowanceStatus.Active, allowance.Status);
    }

    [Fact]
    public void Allowance_Rejects_invalid_configuration_and_ended_mutations()
    {
        var target = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => Allowance.Create(Guid.Empty, "Allowance", MemberId, target, 100, AllowanceCadence.Weekly, OwnerId));
        Assert.Throws<ArgumentException>(() => Allowance.Create(FamilyId, " ", MemberId, target, 100, AllowanceCadence.Weekly, OwnerId));
        Assert.Throws<ArgumentException>(() => Allowance.Create(FamilyId, "Allowance", Guid.Empty, target, 100, AllowanceCadence.Weekly, OwnerId));
        Assert.Throws<ArgumentException>(() => Allowance.Create(FamilyId, "Allowance", MemberId, Guid.Empty, 100, AllowanceCadence.Weekly, OwnerId));
        Assert.Throws<ArgumentException>(() => Allowance.Create(FamilyId, "Allowance", MemberId, target, 0, AllowanceCadence.Weekly, OwnerId));
        Assert.Throws<InvalidOperationException>(() => Allowance.Create(FamilyId, "Allowance", MemberId, target, 100, AllowanceCadence.Weekly, OwnerId, sourceEnvelopeId: target));
        Assert.ThrowsAny<ArgumentException>(() => Allowance.Advance(DateTime.UtcNow, (AllowanceCadence)999));

        var allowance = Allowance.Create(FamilyId, "Allowance", MemberId, target, 100, AllowanceCadence.Monthly, OwnerId);
        allowance.End();
        Assert.Equal(AllowanceStatus.Ended, allowance.Status);
        Assert.Null(allowance.NextPayoutUtc);
        Assert.Throws<InvalidOperationException>(() => allowance.UpdateAmount(200));
        Assert.Throws<InvalidOperationException>(() => allowance.RecordPayout(DateTime.UtcNow));
    }

    [Fact]
    public void Bill_Create_payment_pause_and_recurrence_follow_cadence()
    {
        var start = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);
        var envelopeId = Guid.NewGuid();
        var bill = Bill.Create(FamilyId, "  Utilities  ", 7500, BillCadence.Monthly,
            envelopeId, OwnerId, start, payee: "  Utility Co  ", notes: "  Household  ", autoPay: true);

        Assert.Equal("Utilities", bill.Name);
        Assert.Equal("Utility Co", bill.Payee);
        Assert.Equal("Household", bill.Notes);
        Assert.True(bill.AutoPay);
        Assert.True(bill.IsDue(start));

        bill.Pause();
        bill.RecordPayment(start, actualAmountMinor: 7000);
        Assert.Equal(BillStatus.Active, bill.Status);
        Assert.Equal(start, bill.LastPaidUtc);
        Assert.Equal(start.AddMonths(1), bill.NextDueUtc);
        Assert.Equal(75m, bill.AmountUsd);
    }

    [Fact]
    public void Bill_One_time_payment_ends_bill_and_invalid_amounts_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => Bill.Create(Guid.Empty, "Bill", 100, BillCadence.OneTime, Guid.NewGuid(), OwnerId));
        Assert.Throws<ArgumentException>(() => Bill.Create(FamilyId, " ", 100, BillCadence.OneTime, Guid.NewGuid(), OwnerId));
        Assert.Throws<ArgumentException>(() => Bill.Create(FamilyId, "Bill", 0, BillCadence.OneTime, Guid.NewGuid(), OwnerId));
        Assert.Throws<ArgumentException>(() => Bill.Create(FamilyId, "Bill", 100, BillCadence.OneTime, Guid.Empty, OwnerId));
        Assert.Throws<ArgumentException>(() => Bill.Create(FamilyId, "Bill", 100, BillCadence.OneTime, Guid.NewGuid(), Guid.Empty));

        var bill = Bill.Create(FamilyId, "One time", 1000, BillCadence.OneTime, Guid.NewGuid(), OwnerId);
        Assert.Throws<ArgumentException>(() => bill.SetAmount(0));
        Assert.Throws<ArgumentException>(() => bill.RecordPayment(DateTime.UtcNow, 0));
        bill.RecordPayment(DateTime.UtcNow);
        Assert.Equal(BillStatus.Ended, bill.Status);
        Assert.Null(bill.NextDueUtc);
        Assert.Throws<InvalidOperationException>(() => bill.SetAmount(2000));
    }
}
