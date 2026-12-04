using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class SettingsThemePreferencePolicyTests
{
    [Theory]
    [InlineData("System", 0)]
    [InlineData("Light", 1)]
    [InlineData("Dark", 2)]
    [InlineData("dark", 2)]
    public void Stored_preference_maps_to_picker_index(string preference, int expectedIndex)
    {
        Assert.Equal(expectedIndex, SettingsThemePreferencePolicy.GetSelectedIndex(preference));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Automatic")]
    public void Unknown_preference_defaults_to_system(string? preference)
    {
        Assert.Equal(0, SettingsThemePreferencePolicy.GetSelectedIndex(preference));
    }

    [Theory]
    [InlineData(0, "System")]
    [InlineData(1, "Light")]
    [InlineData(2, "Dark")]
    [InlineData(-1, "System")]
    [InlineData(3, "System")]
    public void Picker_index_maps_to_valid_preference(int index, string expectedPreference)
    {
        Assert.Equal(expectedPreference, SettingsThemePreferencePolicy.GetPreferenceName(index));
    }
}
