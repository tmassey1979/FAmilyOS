using System.Text.RegularExpressions;
using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class NotificationDeepLinkTests
{
    private static readonly Guid NotificationId = Guid.Parse("8f7b5a8e-1f7c-4bd0-9a55-3c1d2f4e6a70");
    private static readonly Guid EntityId = Guid.Parse("2b1c3d4e-5f60-4718-8293-a4b5c6d7e8f9");

    private static Dictionary<string, string> Payload(string? entityType, string? entityId = null, string? notificationId = null)
    {
        var data = new Dictionary<string, string> { ["notificationId"] = notificationId ?? NotificationId.ToString() };
        if (entityType is not null) data["relatedEntityType"] = entityType;
        if (entityId is not null) data["relatedEntityId"] = entityId;
        return data;
    }

    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FamilyOS.sln")))
            dir = dir.Parent;
        return Path.Combine([dir?.FullName ?? throw new DirectoryNotFoundException("Repository root not found."), .. parts]);
    }

    [Theory]
    [InlineData("Task", "TasksPage")]
    [InlineData("task", "TasksPage")]
    [InlineData("Request", "RequestsPage")]
    [InlineData("Calendar", "CalendarPage")]
    [InlineData("Procurement", "ShoppingPage")]
    [InlineData("CheckInRequest", "CheckInsPage")]
    [InlineData("SavedPlace", "//map")]
    [InlineData("EmergencySos", "//map")]
    public void Known_entity_types_open_their_page(string entityType, string route)
    {
        var target = NotificationDeepLink.Resolve(Payload(entityType, EntityId.ToString()));

        Assert.NotNull(target);
        Assert.Equal(route, target!.Route);
        Assert.Equal(NotificationId, target.NotificationId);
        Assert.Equal(EntityId, target.EntityId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("SomethingNew")]
    [InlineData("//settings")]
    [InlineData("DeveloperDiagnosticsPage")]
    public void Unknown_or_missing_entity_types_open_the_inbox(string? entityType)
    {
        var target = NotificationDeepLink.Resolve(Payload(entityType, EntityId.ToString()));

        Assert.NotNull(target);
        Assert.Equal(NotificationDeepLink.InboxRoute, target!.Route);
        Assert.Null(target.EntityId);
    }

    [Fact]
    public void A_route_in_the_payload_is_never_followed()
    {
        var data = Payload("Task");
        data["route"] = "//settings";
        data["relatedEntityType"] = "Task";

        Assert.Equal("TasksPage", NotificationDeepLink.Resolve(data)!.Route);
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("{8f7b5a8e-1f7c-4bd0-9a55-3c1d2f4e6a70}")]
    public void Malformed_ids_are_ignored(string badId)
    {
        var target = NotificationDeepLink.Resolve(Payload("Task", badId, badId));

        Assert.NotNull(target);
        Assert.Null(target!.NotificationId);
        Assert.Null(target.EntityId);
        Assert.Equal("TasksPage", target.Route);
    }

    [Fact]
    public void Foreign_payloads_are_not_familyos_notifications()
    {
        Assert.Null(NotificationDeepLink.Resolve(null));
        Assert.Null(NotificationDeepLink.Resolve(new Dictionary<string, string>()));
        Assert.Null(NotificationDeepLink.Resolve(new Dictionary<string, string> { ["campaign"] = "spring" }));
        Assert.Null(NotificationDeepLink.Resolve(new Dictionary<string, string> { ["relatedEntityType"] = "Unknown" }));
    }

    [Fact]
    public void Every_destination_is_a_registered_route_or_shell_tab()
    {
        var shell = File.ReadAllText(RepoFile("src", "FamilyOS.Maui", "AppShell.xaml.cs"));
        var registered = Regex.Matches(shell, @"Routing\.RegisterRoute\(nameof\((\w+)\)")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var route in NotificationDeepLink.EntityRoutes.Values.Append(NotificationDeepLink.InboxRoute))
        {
            if (route.StartsWith("//", StringComparison.Ordinal))
                Assert.Contains(route[2..], FeatureCatalog.ShellRoutes);
            else
                Assert.Contains(route, registered);
        }
    }

    [Fact]
    public void Every_entity_type_the_api_emits_has_a_destination()
    {
        var src = RepoFile("src");
        var emitted = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}FamilyOS.Maui{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"Notification\.Create\((?:[^;]*?),\s*""(\w+)""\)\);", RegexOptions.Singleline)
                .Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(emitted);
        foreach (var type in emitted)
            Assert.True(NotificationDeepLink.HasDestination(type), $"No notification destination for related entity type '{type}'.");
    }
}
