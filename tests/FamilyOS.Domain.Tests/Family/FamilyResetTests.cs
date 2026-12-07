using FamilyOS.Domain.Family;

namespace FamilyOS.Domain.Tests.Family;

public sealed class FamilyResetTests
{
    [Fact]
    public void Soft_deleting_family_preserves_its_identity_for_billing_audit_references()
    {
        var family = Family.Create("Billing history household");
        var originalId = family.Id;

        family.SoftDelete();

        Assert.Equal(originalId, family.Id);
        Assert.True(family.IsDeleted);
    }
}
