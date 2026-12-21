using Xunit;
using FamilyOS.Maui.Services;
using DomainNotificationType = FamilyOS.Domain.Common.NotificationType;

namespace FamilyOS.Maui.Tests;

public sealed class NotificationCatalogTests
{
    [Fact]
    public void Catalog_covers_every_server_notification_type_once()
    {
        var serverTypes = Enum.GetNames<DomainNotificationType>().OrderBy(x => x).ToArray();
        var catalogTypes = NotificationCatalog.Entries.Select(x => x.Type).OrderBy(x => x).ToArray();
        Assert.Equal(serverTypes, catalogTypes);
    }

    [Theory]
    [InlineData("EmergencySos", false)]
    [InlineData("CheckInRequested", false)]
    [InlineData("CheckInResponded", false)]
    [InlineData("TaskAssigned", true)]
    [InlineData("LocationArrived", true)]
    public void Quiet_hours_column_matches_the_server_safety_rule(string type, bool quietHoursApply)
    {
        Assert.Equal(quietHoursApply, NotificationCatalog.Find(type)!.QuietHoursApply);
    }

    [Fact]
    public void Every_entry_explains_trigger_and_recipients()
    {
        Assert.All(NotificationCatalog.Entries, entry =>
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Label));
            Assert.False(string.IsNullOrWhiteSpace(entry.Trigger));
            Assert.False(string.IsNullOrWhiteSpace(entry.Recipients));
        });
    }

    [Fact]
    public void Unknown_types_get_neutral_text()
    {
        Assert.Equal("Household update", NotificationCatalog.LabelFor("SomethingNew"));
        Assert.Equal("Sent by your household.", NotificationCatalog.WhyYouGotThis(null));
        Assert.StartsWith("Sent when:", NotificationCatalog.WhyYouGotThis("taskassigned"));
    }
}
