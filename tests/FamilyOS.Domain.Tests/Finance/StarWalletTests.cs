using FamilyEntity = FamilyOS.Domain.Family.Family;
using FamilyOS.Domain.Finance;

namespace FamilyOS.Domain.Tests.Finance;

public sealed class StarWalletTests
{

    [Fact]
    public void Approved_task_reward_creates_a_star_credit_with_task_idempotency_reference()
    {
        var taskId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var wallet = BudgetEnvelope.Create(
            Guid.NewGuid(), "Child wallet", Guid.NewGuid(),
            ownerMemberId: Guid.NewGuid(), currency: FinanceCurrency.Stars);

        var entry = wallet.ReceiveTaskReward(25, actorId, taskId);

        Assert.Equal(LedgerEntryKind.TaskReward, entry.Kind);
        Assert.Equal(25, entry.AmountMinor);
        Assert.Equal(25, wallet.BalanceMinor);
        Assert.Equal($"task-reward:{taskId:N}", entry.ExternalRef);
        Assert.Equal(actorId, entry.ActorMemberId);
    }

    [Fact]
    public void Task_rewards_cannot_be_credited_to_usd_envelopes()
    {
        var wallet = BudgetEnvelope.Create(Guid.NewGuid(), "Adult wallet", Guid.NewGuid());

        Assert.Throws<InvalidOperationException>(() =>
            wallet.ReceiveTaskReward(10, Guid.NewGuid(), Guid.NewGuid()));
    }

    [Fact]
    public void Family_defaults_to_one_cent_per_star_and_validates_rate()
    {
        var family = FamilyEntity.Create("Massey");
        Assert.Equal(0.01m, family.StarValueInUsd);

        family.SetStarValueInUsd(0.025m);
        Assert.Equal(0.025m, family.StarValueInUsd);
        Assert.Equal(40, family.ConvertUsdMinorToStars(100));
        Assert.Equal(25, family.ConvertStarsToUsdMinor(10));

        Assert.Throws<ArgumentOutOfRangeException>((Action)(() => family.SetStarValueInUsd(0m)));
        Assert.Throws<ArgumentOutOfRangeException>((Action)(() => family.SetStarValueInUsd(1.01m)));
        Assert.Throws<ArgumentOutOfRangeException>(() => family.ConvertUsdMinorToStars(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => family.ConvertStarsToUsdMinor(-1));
    }

    [Fact]
    public void Star_wallet_cannot_be_backed_by_a_physical_account()
    {
        Assert.Throws<ArgumentException>(() => BudgetEnvelope.Create(
            Guid.NewGuid(), "Child wallet", Guid.NewGuid(),
            backingKind: EnvelopeBackingKind.PhysicalAccount,
            physicalAccountId: Guid.NewGuid(),
            currency: FinanceCurrency.Stars));
    }

    [Fact]
    public void Converting_a_personal_wallet_to_stars_preserves_the_minor_unit_balance()
    {
        var wallet = BudgetEnvelope.Create(
            Guid.NewGuid(), "Child wallet", Guid.NewGuid(),
            ownerMemberId: Guid.NewGuid());
        wallet.Fund(1250, Guid.NewGuid(), "Existing balance");

        wallet.SetCurrency(FinanceCurrency.Stars);

        Assert.Equal(FinanceCurrency.Stars, wallet.Currency);
        Assert.Equal(1250, wallet.BalanceMinor);
        Assert.Equal(12.50m, wallet.BalanceUsd);
        Assert.Equal(EnvelopeBackingKind.Cash, wallet.BackingKind);
    }
}
