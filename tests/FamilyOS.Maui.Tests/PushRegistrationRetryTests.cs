using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class PushRegistrationRetryTests
{
    [Fact]
    public void App_retries_push_registration_on_resume_and_after_unlock()
    {
        using var stream = typeof(PushRegistrationRetryTests).Assembly
            .GetManifestResourceStream("FamilyOS.Maui.App.xaml.cs");
        Assert.NotNull(stream);
        var app = new StreamReader(stream!).ReadToEnd();

        var resumed = app[app.IndexOf("window.Resumed +=", StringComparison.Ordinal)..];
        resumed = resumed[..resumed.IndexOf("};", StringComparison.Ordinal)];
        Assert.Contains("else if (_hasHousehold && !_signOutRequired)", resumed, StringComparison.Ordinal);
        Assert.Contains("StartPushRegistrationAsync()", resumed, StringComparison.Ordinal);

        var unlocked = app[app.IndexOf("page.Unlocked +=", StringComparison.Ordinal)..];
        unlocked = unlocked[..unlocked.IndexOf("});", StringComparison.Ordinal)];
        Assert.Contains("await StartPushRegistrationAsync();", unlocked, StringComparison.Ordinal);
    }
}
