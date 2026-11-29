using FamilyOS.Domain.Finance;

namespace FamilyOS.Domain.Tests.Finance;

public class EnvelopeBackingTests
{
    private static readonly Guid FamilyId = Guid.NewGuid();
    private static readonly Guid MemberId = Guid.NewGuid();
    private static readonly Guid AccountId = Guid.NewGuid();

    [Fact]
    public void Create_defaults_to_cash_backing()
    {
        var env = BudgetEnvelope.Create(FamilyId, "Groceries", MemberId);
        Assert.Equal(EnvelopeBackingKind.Cash, env.BackingKind);
        Assert.Null(env.PhysicalAccountId);
    }

    [Fact]
    public void Create_with_physical_account_requires_id()
    {
        Assert.Throws<ArgumentException>(() =>
            BudgetEnvelope.Create(
                FamilyId, "Bills", MemberId,
                backingKind: EnvelopeBackingKind.PhysicalAccount,
                physicalAccountId: null));
    }

    [Fact]
    public void SetBacking_to_account()
    {
        var env = BudgetEnvelope.Create(FamilyId, "Fun", MemberId);
        env.SetBacking(EnvelopeBackingKind.PhysicalAccount, AccountId);
        Assert.Equal(EnvelopeBackingKind.PhysicalAccount, env.BackingKind);
        Assert.Equal(AccountId, env.PhysicalAccountId);

        env.SetBacking(EnvelopeBackingKind.Cash, null);
        Assert.Equal(EnvelopeBackingKind.Cash, env.BackingKind);
        Assert.Null(env.PhysicalAccountId);
    }

    [Fact]
    public void RecordBillPayment_rejects_overdraft()
    {
        var env = BudgetEnvelope.Create(FamilyId, "Utilities", MemberId, initialFundMinor: 10_00);
        Assert.Throws<InvalidOperationException>(() =>
            env.RecordBillPayment(50_00, MemberId, Guid.NewGuid(), "Electric"));
    }

    [Fact]
    public void RecordBillPayment_debits_and_logs()
    {
        var env = BudgetEnvelope.Create(FamilyId, "Utilities", MemberId, initialFundMinor: 100_00);
        var billId = Guid.NewGuid();
        var entry = env.RecordBillPayment(40_00, MemberId, billId, "Electric");
        Assert.Equal(60_00, env.BalanceMinor);
        Assert.Equal(LedgerEntryKind.BillPayment, entry.Kind);
        Assert.Equal(-40_00, entry.AmountMinor);
    }
}
