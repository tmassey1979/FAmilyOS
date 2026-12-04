using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class QuietHoursSettingsPolicyTests
{
    [Fact]
    public void Disabled_quiet_hours_do_not_require_a_time_window()
    {
        Assert.True(QuietHoursSettingsPolicy.TryValidate(false, -1, -1, out var error));
        Assert.Null(error);
    }

    [Fact]
    public void Enabled_quiet_hours_accept_a_valid_overnight_window()
    {
        Assert.True(QuietHoursSettingsPolicy.TryValidate(true, 22 * 60, 7 * 60, out var error));
        Assert.Null(error);
    }

    [Fact]
    public void Enabled_quiet_hours_reject_equal_start_and_end()
    {
        Assert.False(QuietHoursSettingsPolicy.TryValidate(true, 8 * 60, 8 * 60, out var error));
        Assert.Equal("Start and end times must be different.", error);
    }

    [Theory]
    [InlineData(-1, 60)]
    [InlineData(60, 1440)]
    public void Enabled_quiet_hours_reject_minutes_outside_the_day(int startMinutes, int endMinutes)
    {
        Assert.False(QuietHoursSettingsPolicy.TryValidate(true, startMinutes, endMinutes, out var error));
        Assert.Equal("Choose valid start and end times.", error);
    }
}
