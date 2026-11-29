using FamilyOS.Domain.Finance;

namespace FamilyOS.Domain.Tests.Finance;

public class PhysicalAccountTests
{
    private static readonly Guid FamilyId = Guid.NewGuid();
    private static readonly Guid MemberId = Guid.NewGuid();

    [Fact]
    public void Create_sets_income_flag_and_balance()
    {
        var a = PhysicalAccount.Create(
            FamilyId, "Chase Checking", MemberId,
            PhysicalAccountType.Checking, initialBalanceMinor: 50_00,
            institution: "Chase", lastFour: "1234", isIncomeAccount: true);

        Assert.Equal(50_00, a.BalanceMinor);
        Assert.True(a.IsIncomeAccount);
        Assert.Equal("1234", a.LastFour);
        Assert.Equal(PhysicalAccountType.Checking, a.AccountType);
    }

    [Fact]
    public void RecordIncome_increases_balance()
    {
        var a = PhysicalAccount.Create(FamilyId, "Payroll", MemberId, isIncomeAccount: true);
        a.RecordIncome(1200_00, "Paycheck");
        Assert.Equal(1200_00, a.BalanceMinor);
    }

    [Fact]
    public void Debit_rejects_overdraft()
    {
        var a = PhysicalAccount.Create(FamilyId, "Cash", MemberId, PhysicalAccountType.Cash, 10_00);
        Assert.Throws<InvalidOperationException>(() => a.Debit(20_00));
    }

    [Fact]
    public void Archive_requires_zero_balance()
    {
        var a = PhysicalAccount.Create(FamilyId, "Old", MemberId, initialBalanceMinor: 5_00);
        Assert.Throws<InvalidOperationException>(() => a.Archive());
        a.Debit(5_00);
        a.Archive();
        Assert.Equal(PhysicalAccountStatus.Archived, a.Status);
    }

    [Fact]
    public void LastFour_must_be_four_digits()
    {
        Assert.Throws<ArgumentException>(() =>
            PhysicalAccount.Create(FamilyId, "X", MemberId, lastFour: "12"));
    }
}
