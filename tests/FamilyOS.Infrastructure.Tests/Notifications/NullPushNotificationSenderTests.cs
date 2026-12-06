using FamilyOS.Infrastructure.Notifications;

namespace FamilyOS.Infrastructure.Tests.Notifications;

public sealed class NullPushNotificationSenderTests
{
    [Fact]
    public void IsConfigured_ReturnsFalse()
    {
        var sender = new NullPushNotificationSender();

        Assert.False(sender.IsConfigured);
    }
}
