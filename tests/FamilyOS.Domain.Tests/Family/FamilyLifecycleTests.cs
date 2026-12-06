using FamilyOS.Domain.Common;
using FamilyOS.Domain.Family;
using FamilyAggregate = FamilyOS.Domain.Family.Family;

namespace FamilyOS.Domain.Tests.Family;

public sealed class FamilyLifecycleTests
{
    [Fact]
    public void Update_details_normalizes_values_and_preserves_omitted_settings()
    {
        var family = FamilyAggregate.Create("  Massey household  ", "America/Chicago", "USD");

        family.UpdateDetails("  Family home  ", "  America/New_York  ", "  cad  ");
        Assert.Equal("Family home", family.Name);
        Assert.Equal("America/New_York", family.TimeZone);
        Assert.Equal("CAD", family.Currency);

        family.UpdateDetails("  Updated name  ", null, " ");
        Assert.Equal("Updated name", family.Name);
        Assert.Equal("America/New_York", family.TimeZone);
        Assert.Equal("CAD", family.Currency);
        Assert.Throws<ArgumentException>(() => { family.UpdateName(" "); });
    }

    [Fact]
    public void Add_member_reactivates_inactive_member_and_rejects_active_duplicate()
    {
        var family = FamilyAggregate.Create("Family");
        var user = User.Create("identity-1", "member@example.test", "  Alex  ", "  Massey  ");
        var member = family.AddMember(user, FamilyRole.Adult, "  Alex Massey  ");

        Assert.Equal("Alex Massey", member.DisplayName);
        Assert.Throws<InvalidOperationException>(() =>
            family.AddMember(user, FamilyRole.Adult, "Alex"));

        member.Deactivate();
        var reactivated = family.AddMember(user, FamilyRole.Owner, "  Alex M.  ");

        Assert.Same(member, reactivated);
        Assert.True(reactivated.IsActive);
        Assert.Equal(FamilyRole.Owner, reactivated.Role);
        Assert.Equal("Alex M.", reactivated.DisplayName);
    }

    [Fact]
    public void Family_seeds_and_accepts_decline_reasons()
    {
        var family = FamilyAggregate.Create("Family");

        Assert.Equal(5, family.DeclineReasons.Count);
        var reason = family.AddDeclineReason("  Schedule conflict  ", 6);

        Assert.Contains(reason, family.DeclineReasons);
        Assert.Equal("Schedule conflict", reason.Text);
        Assert.Equal(6, reason.SortOrder);
        Assert.Throws<ArgumentException>(() => { family.AddDeclineReason(" ", 7); });
    }
}
