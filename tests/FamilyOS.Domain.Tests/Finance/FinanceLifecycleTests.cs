using FamilyOS.Domain.Finance;

namespace FamilyOS.Domain.Tests.Finance;

public sealed class FinanceLifecycleTests
{
    private static readonly Guid FamilyId = Guid.NewGuid();
    private static readonly Guid OwnerId = Guid.NewGuid();

    [Fact]
    public void Bill_supports_metadata_updates_pause_resume_payment_and_end()
    {
        var today = DateTime.UtcNow.Date;
        var oldStart = today.AddDays(-30);
        var envelopeId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var bill = Bill.Create(FamilyId, "Utilities", 7500, BillCadence.Monthly,
            envelopeId, OwnerId, startUtc: oldStart);

        bill.Rename("  Household utilities  ");
        bill.SetAmount(8000);
        bill.SetEnvelope(Guid.NewGuid());
        bill.SetPhysicalAccount(accountId);
        bill.SetPayee("  Utility Co  ");
        bill.SetNotes("  Monthly service  ");
        bill.SetAutoPay(true);

        Assert.Equal("Household utilities", bill.Name);
        Assert.Equal(8000, bill.AmountMinor);
        Assert.Equal(accountId, bill.PhysicalAccountId);
        Assert.Equal("Utility Co", bill.Payee);
        Assert.Equal("Monthly service", bill.Notes);
        Assert.True(bill.AutoPay);

        bill.Pause();
        bill.Pause();
        Assert.Equal(BillStatus.Paused, bill.Status);
        Assert.False(bill.IsDue(today));

        bill.Resume();
        bill.Resume();
        Assert.Equal(BillStatus.Active, bill.Status);
        Assert.Equal(today, bill.NextDueUtc);

        bill.Pause();
        bill.RecordPayment(today, actualAmountMinor: 7900);
        Assert.Equal(BillStatus.Active, bill.Status);
        Assert.Equal(today, bill.LastPaidUtc);
        Assert.Equal(today.AddMonths(1), bill.NextDueUtc);
        Assert.Equal(80m, bill.AmountUsd);

        bill.End();
        bill.End();
        Assert.Equal(BillStatus.Ended, bill.Status);
        Assert.Null(bill.NextDueUtc);
        Assert.NotNull(bill.EndUtc);
        Assert.Throws<InvalidOperationException>(() => bill.Rename("Ended"));
        Assert.Throws<InvalidOperationException>(() => bill.SetAmount(9000));
        Assert.Throws<InvalidOperationException>(() => bill.SetEnvelope(Guid.NewGuid()));
        Assert.Throws<InvalidOperationException>(() => bill.SetPhysicalAccount(null));
        Assert.Throws<InvalidOperationException>(() => bill.SetAutoPay(false));
        Assert.Throws<InvalidOperationException>(() => bill.RecordPayment(today));
    }

    [Fact]
    public void Bill_validates_edits_and_payment_amounts()
    {
        var bill = Bill.Create(FamilyId, "Internet", 5000, BillCadence.Monthly,
            Guid.NewGuid(), OwnerId);

        Assert.Throws<ArgumentException>(() => bill.Rename(" "));
        Assert.Throws<ArgumentException>(() => bill.SetAmount(0));
        Assert.Throws<ArgumentException>(() => bill.SetEnvelope(Guid.Empty));
        Assert.Throws<ArgumentException>(() => bill.RecordPayment(DateTime.UtcNow, actualAmountMinor: 0));
    }

    [Fact]
    public void Bill_advance_handles_every_cadence_and_unknown_values()
    {
        var start = new DateTime(2026, 1, 31, 0, 0, 0, DateTimeKind.Utc);

        Assert.Equal(start.AddDays(7), Bill.Advance(start, BillCadence.Weekly));
        Assert.Equal(start.AddDays(14), Bill.Advance(start, BillCadence.BiWeekly));
        Assert.Equal(start.AddMonths(1), Bill.Advance(start, BillCadence.Monthly));
        Assert.Equal(start.AddMonths(3), Bill.Advance(start, BillCadence.Quarterly));
        Assert.Equal(start.AddYears(1), Bill.Advance(start, BillCadence.Yearly));
        Assert.Equal(start, Bill.Advance(start, BillCadence.OneTime));
        Assert.Equal(start.AddMonths(1), Bill.Advance(start, (BillCadence)999));
    }

    [Fact]
    public void Allowance_supports_amount_envelope_and_lifecycle_updates()
    {
        var today = DateTime.UtcNow;
        var oldStart = today.AddDays(-14);
        var target = Guid.NewGuid();
        var source = Guid.NewGuid();
        var allowance = Allowance.Create(FamilyId, "Weekly allowance", Guid.NewGuid(),
            target, 2500, AllowanceCadence.Weekly, OwnerId,
            startUtc: oldStart, sourceEnvelopeId: source);

        allowance.UpdateAmount(3000);
        allowance.SetSourceEnvelope(Guid.NewGuid());
        allowance.SetSourceEnvelope(null);
        var newTarget = Guid.NewGuid();
        allowance.SetTargetEnvelope(newTarget);

        Assert.Equal(3000, allowance.AmountMinor);
        Assert.Null(allowance.SourceEnvelopeId);
        Assert.Equal(newTarget, allowance.TargetEnvelopeId);

        allowance.Pause();
        allowance.Pause();
        Assert.Equal(AllowanceStatus.Paused, allowance.Status);
        Assert.False(allowance.IsDue(today.AddDays(30)));
        Assert.Throws<InvalidOperationException>(() => allowance.RecordPayout(today));

        allowance.Resume();
        allowance.Resume();
        Assert.Equal(AllowanceStatus.Active, allowance.Status);
        Assert.True(allowance.NextPayoutUtc.HasValue && allowance.NextPayoutUtc.Value >= today);

        allowance.End(today);
        allowance.End(today);
        Assert.Equal(AllowanceStatus.Ended, allowance.Status);
        Assert.Equal(today, allowance.EndUtc);
        Assert.Null(allowance.NextPayoutUtc);
        Assert.Throws<InvalidOperationException>(() => allowance.UpdateAmount(4000));
        Assert.Throws<InvalidOperationException>(() => allowance.SetSourceEnvelope(source));
        Assert.Throws<InvalidOperationException>(() => allowance.SetTargetEnvelope(Guid.NewGuid()));
        Assert.Throws<InvalidOperationException>(() => allowance.RecordPayout(today));
    }

    [Fact]
    public void Allowance_rejects_invalid_envelope_changes_and_amounts()
    {
        var target = Guid.NewGuid();
        var source = Guid.NewGuid();
        var allowance = Allowance.Create(FamilyId, "Allowance", Guid.NewGuid(),
            target, 1000, AllowanceCadence.Monthly, OwnerId, sourceEnvelopeId: source);

        Assert.Throws<ArgumentException>(() => allowance.UpdateAmount(0));
        Assert.Throws<InvalidOperationException>(() => allowance.SetSourceEnvelope(target));
        Assert.Throws<ArgumentException>(() => allowance.SetTargetEnvelope(Guid.Empty));
        Assert.Throws<InvalidOperationException>(() => allowance.SetTargetEnvelope(source));
    }

    [Fact]
    public void Allowance_advance_handles_all_supported_cadences()
    {
        var start = new DateTime(2026, 1, 31, 0, 0, 0, DateTimeKind.Utc);

        Assert.Equal(start.AddDays(7), Allowance.Advance(start, AllowanceCadence.Weekly));
        Assert.Equal(start.AddDays(14), Allowance.Advance(start, AllowanceCadence.BiWeekly));
        Assert.Equal(start.AddMonths(1), Allowance.Advance(start, AllowanceCadence.Monthly));
        Assert.Throws<ArgumentOutOfRangeException>(() => Allowance.Advance(start, (AllowanceCadence)999));
    }

    [Fact]
    public void Physical_account_supports_profile_and_balance_maintenance()
    {
        var account = PhysicalAccount.Create(FamilyId, "Checking", OwnerId, initialBalanceMinor: 1000);

        account.Rename("  Primary checking  ");
        account.SetInstitution("  Community Bank  ");
        account.SetLastFour(" 4321 ");
        account.SetIncomeFlag(true);
        account.SetNotes("  Payroll account  ");
        account.RecordIncome(500);
        account.Debit(300);
        account.Credit(200);
        account.SetBalance(2500);

        Assert.Equal("Primary checking", account.Name);
        Assert.Equal("Community Bank", account.Institution);
        Assert.Equal("4321", account.LastFour);
        Assert.True(account.IsIncomeAccount);
        Assert.Equal("Payroll account", account.Notes);
        Assert.Equal(2500, account.BalanceMinor);
        Assert.Equal(25m, account.BalanceUsd);
        Assert.Equal("$25.00", PhysicalAccount.FormatUsd(account.BalanceMinor));

        account.SetInstitution(null);
        account.SetLastFour(null);
        account.SetNotes(" ");
        account.SetIncomeFlag(false);
        Assert.Null(account.Institution);
        Assert.Null(account.LastFour);
        Assert.Null(account.Notes);
        Assert.False(account.IsIncomeAccount);
    }

    [Fact]
    public void Physical_account_archive_and_reactivation_are_idempotent()
    {
        var account = PhysicalAccount.Create(FamilyId, "Savings", OwnerId);

        account.Archive();
        account.Archive();
        Assert.Equal(PhysicalAccountStatus.Archived, account.Status);
        Assert.Throws<InvalidOperationException>(() => account.Rename("Archived"));
        Assert.Throws<InvalidOperationException>(() => account.SetInstitution("Bank"));
        Assert.Throws<InvalidOperationException>(() => account.SetLastFour("1234"));
        Assert.Throws<InvalidOperationException>(() => account.SetIncomeFlag(true));
        Assert.Throws<InvalidOperationException>(() => account.RecordIncome(100));
        Assert.Throws<InvalidOperationException>(() => account.SetBalance(100));
        Assert.Throws<InvalidOperationException>(() => account.Debit(1));
        Assert.Throws<InvalidOperationException>(() => account.Credit(1));

        account.Reactivate();
        account.Reactivate();
        account.Rename("Active savings");
        Assert.Equal(PhysicalAccountStatus.Active, account.Status);
        Assert.Equal("Active savings", account.Name);
    }

    [Fact]
    public void Physical_account_rejects_invalid_last_four_and_balance_operations()
    {
        var account = PhysicalAccount.Create(FamilyId, "Cash", OwnerId);

        Assert.Throws<ArgumentException>(() => account.SetLastFour("12"));
        Assert.Throws<ArgumentException>(() => account.SetLastFour("12A4"));
        Assert.Throws<ArgumentException>(() => account.RecordIncome(0));
        Assert.Throws<ArgumentException>(() => account.SetBalance(-1));
        Assert.Throws<ArgumentException>(() => account.Debit(0));
        Assert.Throws<ArgumentException>(() => account.Credit(-1));
    }
}
