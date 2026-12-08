using FamilyOS.Domain.Finance;

namespace FamilyOS.Domain.Tests.Finance;

public sealed class SavingsGoalTests
{
    [Fact]
    public void Goal_trims_name_and_tracks_progress_from_wallet_balance()
    {
        var goal = SavingsGoal.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), "  New bike  ", 5000, FinanceCurrency.Stars);

        Assert.Equal("New bike", goal.Name);
        Assert.Equal(50m, goal.ProgressPercent(2500));
        Assert.False(goal.IsAchieved(4999));
        Assert.True(goal.IsAchieved(5000));
        Assert.Equal(100m, goal.ProgressPercent(7000));
    }

    [Fact]
    public void Goal_rejects_missing_name_and_non_positive_target()
    {
        Assert.Throws<ArgumentException>(() => SavingsGoal.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            " ", 100, FinanceCurrency.Stars));
        Assert.Throws<ArgumentOutOfRangeException>(() => SavingsGoal.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Bike", 0, FinanceCurrency.Stars));
    }

    [Fact]
    public void Archived_goal_cannot_be_updated_or_report_as_achieved()
    {
        var goal = SavingsGoal.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), "Bike", 5000, FinanceCurrency.Stars);
        goal.Archive();

        Assert.False(goal.IsAchieved(5000));
        Assert.Throws<InvalidOperationException>(() => goal.Update("New bike", 6000));
    }
}
