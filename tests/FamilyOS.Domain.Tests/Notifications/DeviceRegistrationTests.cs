using FamilyOS.Domain.Notifications;
using FluentAssertions;

namespace FamilyOS.Domain.Tests.Notifications;

public class DeviceRegistrationTests
{
    [Fact]
    public void Create_sets_token_and_platform()
    {
        var familyId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var d = DeviceRegistration.Create(familyId, memberId, "ExponentPushToken[xxx]", "ios");
        d.FamilyId.Should().Be(familyId);
        d.MemberId.Should().Be(memberId);
        d.Token.Should().Be("ExponentPushToken[xxx]");
        d.Platform.Should().Be("ios");
        d.IsActive.Should().BeTrue();
        d.LastSeenAtUtc.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Create_rejects_empty_token()
    {
        var act = () => DeviceRegistration.Create(Guid.NewGuid(), Guid.NewGuid(), "  ", "android");
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Touch_updates_last_seen()
    {
        var d = DeviceRegistration.Create(Guid.NewGuid(), Guid.NewGuid(), "token-1", "android");
        var before = d.LastSeenAtUtc;
        Thread.Sleep(5);
        d.Touch();
        d.LastSeenAtUtc.Should().BeOnOrAfter(before);
    }

    [Fact]
    public void ReassignTo_moves_installation_to_the_current_member_and_household()
    {
        var originalFamily = Guid.NewGuid();
        var originalMember = Guid.NewGuid();
        var nextFamily = Guid.NewGuid();
        var nextMember = Guid.NewGuid();
        var registration = DeviceRegistration.Create(
            originalFamily, originalMember, "fcm-token", "android", "Old device name");

        registration.ReassignTo(nextFamily, nextMember, "ios", "Current device");

        registration.FamilyId.Should().Be(nextFamily);
        registration.MemberId.Should().Be(nextMember);
        registration.Token.Should().Be("fcm-token");
        registration.Platform.Should().Be("ios");
        registration.DeviceName.Should().Be("Current device");
        registration.IsActive.Should().BeTrue();
    }

    [Fact]
    public void ReassignTo_rejects_empty_family_or_member_ids()
    {
        var registration = DeviceRegistration.Create(Guid.NewGuid(), Guid.NewGuid(), "fcm-token", "android");

        var emptyFamily = () => registration.ReassignTo(Guid.Empty, Guid.NewGuid());
        var emptyMember = () => registration.ReassignTo(Guid.NewGuid(), Guid.Empty);

        emptyFamily.Should().Throw<ArgumentException>();
        emptyMember.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Deactivate_sets_inactive()
    {
        var d = DeviceRegistration.Create(Guid.NewGuid(), Guid.NewGuid(), "token-1", "ios");
        d.Deactivate();
        d.IsActive.Should().BeFalse();
    }
}
