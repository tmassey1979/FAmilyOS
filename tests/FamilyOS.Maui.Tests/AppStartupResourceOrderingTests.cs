using System.Reflection;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class AppStartupResourceOrderingTests
{
    [Fact]
    public void Onboarding_page_is_resolved_only_after_application_resources_are_initialized()
    {
        using var sourceStream = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream("FamilyOS.Maui.App.xaml.cs");

        Assert.NotNull(sourceStream);

        using var reader = new StreamReader(sourceStream!);
        var source = reader.ReadToEnd();

        Assert.DoesNotContain("OnboardingPage onboarding", source, StringComparison.Ordinal);

        var resourcesInitializedAt = source.IndexOf("InitializeComponent();", StringComparison.Ordinal);
        var onboardingResolvedAt = source.IndexOf(
            "GetRequiredService<OnboardingPage>()",
            StringComparison.Ordinal);

        Assert.True(resourcesInitializedAt >= 0, "App.xaml resources must be initialized.");
        Assert.True(onboardingResolvedAt > resourcesInitializedAt,
            "OnboardingPage contains controls using StaticResource and must be resolved after App.xaml loads.");
    }
}
