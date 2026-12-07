using FamilyOS.Domain.Common;
using FamilyOS.Domain.Family;
using FamilyEntity = FamilyOS.Domain.Family.Family;

namespace FamilyOS.Domain.Tests.Family;

public sealed class FamilyResetTests
{
    [Fact]
    public void Soft_deleting_family_preserves_its_identity_for_billing_audit_references()
    {
        var family = FamilyEntity.Create("Billing history household");
        var originalId = family.Id;

        family.SoftDelete();

        Assert.Equal(originalId, family.Id);
        Assert.True(family.IsDeleted);
    }

    [Fact]
    public void Create_trims_name_and_seeds_default_decline_reasons()
    {
        var family = FamilyEntity.Create("  Massey household  ");

        Assert.Equal("Massey household", family.Name);
        Assert.Equal(5, family.DeclineReasons.Count);
    }

    [Fact]
    public void Create_rejects_blank_household_name()
    {
        Assert.Throws<ArgumentException>(() => FamilyEntity.Create("  "));
    }

    [Fact]
    public void Add_member_rejects_duplicate_active_member_and_reactivates_inactive_member()
    {
        var family = FamilyEntity.Create("Household");
        var user = User.Create("identity-1", "owner@example.test", "Owner", "One");
        var member = family.AddMember(user, FamilyRole.Owner, "  Household Owner  ");

        Assert.Equal("Household Owner", member.DisplayName);
        Assert.Throws<InvalidOperationException>(() =>
        {
            family.AddMember(user, FamilyRole.Owner, "Duplicate");
        });

        member.Deactivate();
        var reactivated = family.AddMember(user, FamilyRole.Adult, "Updated Owner");

        Assert.Same(member, reactivated);
        Assert.True(reactivated.IsActive);
        Assert.Equal(FamilyRole.Adult, reactivated.Role);
        Assert.Equal("Updated Owner", reactivated.DisplayName);
    }

    [Fact]
    public void Update_details_normalizes_currency_and_preserves_optional_values_when_omitted()
    {
        var family = FamilyEntity.Create("Household", "America/Chicago", "USD");

        family.UpdateDetails("  Updated  ", null, null);

        Assert.Equal("Updated", family.Name);
        Assert.Equal("America/Chicago", family.TimeZone);
        Assert.Equal("USD", family.Currency);

        family.UpdateDetails("Updated again", "  America/New_York  ", "  cad  ");

        Assert.Equal("America/New_York", family.TimeZone);
        Assert.Equal("CAD", family.Currency);
    }
}
