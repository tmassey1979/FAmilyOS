using FamilyOS.Domain.Billing;

namespace FamilyOS.Domain.Tests.Billing;

public sealed class FamilyReferralRedemptionTests
{
    [Fact]
    public void Referral_redemption_captures_household_user_code_hash_and_utc_time()
    {
        var familyId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var redeemedAt = DateTime.UtcNow;
        var redemption = new FamilyReferralRedemption
        {
            FamilyId = familyId,
            UserId = userId,
            CodeHash = new string('A', 64),
            CodeName = "AlphaTesting",
            RedeemedAtUtc = redeemedAt
        };

        Assert.NotEqual(Guid.Empty, redemption.Id);
        Assert.Equal(familyId, redemption.FamilyId);
        Assert.Equal(userId, redemption.UserId);
        Assert.Equal(new string('A', 64), redemption.CodeHash);
        Assert.Equal("AlphaTesting", redemption.CodeName);
        Assert.Equal(redeemedAt, redemption.RedeemedAtUtc);
    }
}
