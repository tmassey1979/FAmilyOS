using FamilyOS.Infrastructure.Notifications;

namespace FamilyOS.Infrastructure.Tests.Notifications;

public sealed class NotificationRecipientPolicyTests
{
    [Fact]
    public void CanDeliver_requires_an_active_recipient_in_the_notification_household()
    {
        var familyA = Guid.NewGuid();
        var familyB = Guid.NewGuid();

        Assert.True(NotificationRecipientPolicy.CanDeliver(familyA, familyA, recipientIsActive: true));
        Assert.False(NotificationRecipientPolicy.CanDeliver(familyA, familyB, recipientIsActive: true));
        Assert.False(NotificationRecipientPolicy.CanDeliver(familyA, familyA, recipientIsActive: false));
        Assert.False(NotificationRecipientPolicy.CanDeliver(Guid.Empty, familyA, recipientIsActive: true));
    }
}
