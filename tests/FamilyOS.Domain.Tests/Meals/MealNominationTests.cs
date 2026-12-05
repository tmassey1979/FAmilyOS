using FamilyOS.Domain.Meals;

namespace FamilyOS.Domain.Tests.Meals;

public sealed class MealNominationTests
{
    [Fact]
    public void Create_normalizes_week_title_and_optional_note()
    {
        var familyId = Guid.NewGuid();
        var proposerId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var nomination = MealNomination.Create(
            familyId,
            new DateTime(2026, 12, 9, 15, 30, 0, DateTimeKind.Utc),
            "  Taco night  ",
            proposerId,
            recipeId,
            "  Kids requested it  ");

        Assert.Equal(familyId, nomination.FamilyId);
        Assert.Equal(new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc), nomination.WeekStartUtc);
        Assert.Equal("Taco night", nomination.Title);
        Assert.Equal(proposerId, nomination.ProposedByMemberId);
        Assert.Equal(recipeId, nomination.RecipeId);
        Assert.Equal("Kids requested it", nomination.Note);
        Assert.Equal(MealNominationStatus.Open, nomination.Status);
    }

    [Fact]
    public void Create_requires_family_member_and_title()
    {
        var familyId = Guid.NewGuid();
        var memberId = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => MealNomination.Create(
            Guid.Empty, DateTime.UtcNow, "Dinner", memberId));
        Assert.Throws<ArgumentException>(() => MealNomination.Create(
            familyId, DateTime.UtcNow, "Dinner", Guid.Empty));
        Assert.Throws<ArgumentException>(() => MealNomination.Create(
            familyId, DateTime.UtcNow, " ", memberId));
    }

    [Fact]
    public void Decide_selected_requires_parent_day_and_valid_slot()
    {
        var nomination = CreateNomination();
        var parentId = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => nomination.Decide(parentId, selected: true));
        Assert.Throws<ArgumentException>(() => nomination.Decide(
            parentId, selected: true, plannedDayUtc: DateTime.UtcNow, plannedSlot: "not-a-meal-slot"));
        Assert.Throws<ArgumentException>(() => nomination.Decide(
            Guid.Empty, selected: false));
    }

    [Fact]
    public void Decide_selected_and_declined_records_decision_and_clears_unneeded_schedule()
    {
        var nomination = CreateNomination();
        var parentId = Guid.NewGuid();
        var plannedDay = new DateTime(2026, 12, 10, 18, 0, 0, DateTimeKind.Local);

        nomination.Decide(parentId, selected: true, plannedDayUtc: plannedDay, plannedSlot: " Dinner ");

        Assert.Equal(MealNominationStatus.Selected, nomination.Status);
        Assert.Equal(parentId, nomination.DecidedByMemberId);
        Assert.NotNull(nomination.DecisionAtUtc);
        Assert.Equal(DateTimeKind.Utc, nomination.PlannedDayUtc!.Value.Kind);
        Assert.Equal(plannedDay.Date.Ticks, nomination.PlannedDayUtc.Value.Ticks);
        Assert.Equal("Dinner", nomination.PlannedSlot);

        nomination.Decide(parentId, selected: false, plannedDayUtc: plannedDay, plannedSlot: "Dinner");

        Assert.Equal(MealNominationStatus.Declined, nomination.Status);
        Assert.Null(nomination.PlannedDayUtc);
        Assert.Null(nomination.PlannedSlot);
        Assert.Equal(parentId, nomination.DecidedByMemberId);
    }

    [Fact]
    public void Vote_requires_all_identifiers()
    {
        var familyId = Guid.NewGuid();
        var nominationId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var vote = MealNominationVote.Create(familyId, nominationId, memberId);

        Assert.Equal(familyId, vote.FamilyId);
        Assert.Equal(nominationId, vote.NominationId);
        Assert.Equal(memberId, vote.MemberId);

        Assert.Throws<ArgumentException>(() => MealNominationVote.Create(Guid.Empty, nominationId, memberId));
        Assert.Throws<ArgumentException>(() => MealNominationVote.Create(familyId, Guid.Empty, memberId));
        Assert.Throws<ArgumentException>(() => MealNominationVote.Create(familyId, nominationId, Guid.Empty));
    }

    [Fact]
    public void Recipe_instruction_step_validates_order_text_and_duration()
    {
        var recipeId = Guid.NewGuid();
        var step = RecipeInstructionStep.Create(recipeId, 2, "  Simmer gently  ", 15);

        Assert.Equal(recipeId, step.RecipeId);
        Assert.Equal(2, step.StepNumber);
        Assert.Equal("Simmer gently", step.Text);
        Assert.Equal(15, step.DurationMinutes);

        Assert.Throws<ArgumentOutOfRangeException>(() => RecipeInstructionStep.Create(recipeId, 0, "Mix"));
        Assert.Throws<ArgumentException>(() => RecipeInstructionStep.Create(recipeId, 1, " "));
        Assert.Throws<ArgumentOutOfRangeException>(() => RecipeInstructionStep.Create(recipeId, 1, "Mix", -1));
    }

    [Fact]
    public void Recipe_tag_and_link_preserve_family_and_relationship_data()
    {
        var familyId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var tagId = Guid.NewGuid();
        var tag = RecipeTag.CreateFamily(familyId, "  Quick   Meals ");
        var link = RecipeTagLink.Create(recipeId, tagId);

        Assert.Equal(familyId, tag.FamilyId);
        Assert.Equal("Quick   Meals", tag.Name);
        Assert.Equal("quick-meals", tag.Slug);
        Assert.Equal(recipeId, link.RecipeId);
        Assert.Equal(tagId, link.TagId);
        Assert.Throws<ArgumentException>(() => RecipeTag.CreateFamily(familyId, " "));
    }

    private static MealNomination CreateNomination() =>
        MealNomination.Create(Guid.NewGuid(), DateTime.UtcNow, "Dinner", Guid.NewGuid());
}
