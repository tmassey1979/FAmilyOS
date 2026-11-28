using FamilyOS.Domain.Finance;

namespace FamilyOS.Domain.Tests.Finance;

public class BudgetEnvelopeTests
{
    private static readonly Guid FamilyId = Guid.NewGuid();
    private static readonly Guid AdultId = Guid.NewGuid();

    [Fact]
    public void Create_With_Initial_Fund()
    {
        var env = BudgetEnvelope.Create(FamilyId, "Groceries", AdultId, initialFundMinor: 5000);
        Assert.Equal(5000, env.BalanceMinor);
        Assert.Equal(50.00m, env.BalanceUsd);
        Assert.Equal(EnvelopeStatus.Active, env.Status);
        Assert.Equal(FinanceCurrency.Usd, env.Currency);
        Assert.Single(env.Ledger);
        Assert.Equal(LedgerEntryKind.Fund, env.Ledger.First().Kind);
    }

    [Fact]
    public void Create_Rejects_Empty_Name()
    {
        Assert.Throws<ArgumentException>(() =>
            BudgetEnvelope.Create(FamilyId, "  ", AdultId));
    }

    [Fact]
    public void RecordExpense_Succeeds_When_Sufficient()
    {
        var env = BudgetEnvelope.Create(FamilyId, "Gas", AdultId, initialFundMinor: 4000);
        var entry = env.RecordExpense(1500, AdultId, "Shell");
        Assert.Equal(2500, env.BalanceMinor);
        Assert.Equal(LedgerEntryKind.Expense, entry.Kind);
        Assert.Equal(-1500, entry.AmountMinor);
        Assert.Equal(2500, entry.BalanceAfterMinor);
    }

    [Fact]
    public void RecordExpense_Rejects_Overdraft()
    {
        var env = BudgetEnvelope.Create(FamilyId, "Snacks", AdultId, initialFundMinor: 1000);
        var ex = Assert.Throws<InvalidOperationException>(() =>
            env.RecordExpense(1001, AdultId));
        Assert.Contains("Insufficient funds", ex.Message);
        Assert.Equal(1000, env.BalanceMinor); // unchanged
    }

    [Fact]
    public void Transfer_Between_Envelopes()
    {
        var source = BudgetEnvelope.Create(FamilyId, "General", AdultId, initialFundMinor: 10000);
        var target = BudgetEnvelope.Create(FamilyId, "Kids", AdultId);
        var correlation = Guid.NewGuid();

        var outEntry = source.TransferOut(2500, target.Id, AdultId, correlation, "Allowance top-up");
        var inEntry = target.TransferIn(2500, source.Id, AdultId, correlation, "Allowance top-up");

        Assert.Equal(7500, source.BalanceMinor);
        Assert.Equal(2500, target.BalanceMinor);
        Assert.Equal(LedgerEntryKind.TransferOut, outEntry.Kind);
        Assert.Equal(LedgerEntryKind.TransferIn, inEntry.Kind);
        Assert.Equal(correlation, outEntry.CorrelationId);
        Assert.Equal(correlation, inEntry.CorrelationId);
        Assert.Equal(target.Id, outEntry.RelatedEnvelopeId);
        Assert.Equal(source.Id, inEntry.RelatedEnvelopeId);
    }

    [Fact]
    public void TransferOut_Rejects_Insufficient()
    {
        var source = BudgetEnvelope.Create(FamilyId, "General", AdultId, initialFundMinor: 500);
        var targetId = Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(() =>
            source.TransferOut(501, targetId, AdultId, Guid.NewGuid()));
    }

    [Fact]
    public void Transfer_Rejects_Same_Envelope()
    {
        var env = BudgetEnvelope.Create(FamilyId, "Only", AdultId, initialFundMinor: 1000);
        Assert.Throws<InvalidOperationException>(() =>
            env.TransferOut(100, env.Id, AdultId, Guid.NewGuid()));
    }

    [Fact]
    public void Archive_Requires_Zero_Balance()
    {
        var env = BudgetEnvelope.Create(FamilyId, "Temp", AdultId, initialFundMinor: 100);
        Assert.Throws<InvalidOperationException>(() => env.Archive());
        env.RecordExpense(100, AdultId);
        env.Archive();
        Assert.Equal(EnvelopeStatus.Archived, env.Status);
    }

    [Fact]
    public void Archived_Rejects_Mutations()
    {
        var env = BudgetEnvelope.Create(FamilyId, "Old", AdultId);
        env.Archive();
        Assert.Throws<InvalidOperationException>(() => env.Fund(100, AdultId));
        Assert.Throws<InvalidOperationException>(() => env.RecordExpense(1, AdultId));
    }

    [Fact]
    public void Adjust_Requires_Reason_And_No_Negative()
    {
        var env = BudgetEnvelope.Create(FamilyId, "Adj", AdultId, initialFundMinor: 500);
        Assert.Throws<ArgumentException>(() => env.Adjust(100, AdultId, " "));
        Assert.Throws<InvalidOperationException>(() => env.Adjust(-600, AdultId, "Oops"));
        var entry = env.Adjust(-200, AdultId, "Correction");
        Assert.Equal(300, env.BalanceMinor);
        Assert.Equal(LedgerEntryKind.Adjustment, entry.Kind);
    }

    [Fact]
    public void Rename_And_Category()
    {
        var env = BudgetEnvelope.Create(FamilyId, "Food", AdultId, category: "Household");
        env.Rename("Groceries");
        env.SetCategory("Kitchen");
        Assert.Equal("Groceries", env.Name);
        Assert.Equal("Kitchen", env.Category);
    }

    [Fact]
    public void ReceiveAllowancePayout()
    {
        var env = BudgetEnvelope.Create(FamilyId, "Alex Allowance", AdultId);
        var allowanceId = Guid.NewGuid();
        var entry = env.ReceiveAllowancePayout(1500, AdultId, allowanceId, "Weekly");
        Assert.Equal(1500, env.BalanceMinor);
        Assert.Equal(LedgerEntryKind.AllowancePayout, entry.Kind);
        Assert.Equal(allowanceId, entry.RelatedAllowanceId);
    }
}
