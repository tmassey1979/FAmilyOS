namespace FamilyOS.Maui.Services;

/// <summary>Where a tapped notification should open. Routes come only from this allowlist.</summary>
public sealed record NotificationDeepLinkTarget(
    string Route,
    Guid? NotificationId,
    Guid? EntityId,
    string? EntityType);

/// <summary>
/// Maps push payloads and inbox rows to an app route (#128). The payload never supplies a
/// route: only the related entity type is read, and unknown types open the inbox, where the
/// server lists just the member's own notifications. Destination pages load from the API,
/// which re-checks authorization, so a forged payload can at most open a list page.
/// </summary>
public static class NotificationDeepLink
{
    public const string InboxRoute = "NotificationsPage";
    public const string NotificationIdKey = "notificationId";
    public const string EntityIdKey = "relatedEntityId";
    public const string EntityTypeKey = "relatedEntityType";

    /// <summary>Related entity types the API emits, mapped to the page that shows them.</summary>
    public static IReadOnlyDictionary<string, string> EntityRoutes { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Task"] = "TasksPage",
            ["Request"] = "RequestsPage",
            ["Calendar"] = "CalendarPage",
            ["Procurement"] = "ShoppingPage",
            ["CheckInRequest"] = "CheckInsPage",
            ["SavedPlace"] = "//map",
            ["EmergencySos"] = "//map",
        };

    /// <summary>
    /// Resolves a push payload. Returns null when the payload is not a FamilyOS notification
    /// (no valid notification id and no known entity type), so foreign taps are ignored.
    /// </summary>
    public static NotificationDeepLinkTarget? Resolve(IReadOnlyDictionary<string, string>? data)
    {
        if (data is null || data.Count == 0)
            return null;

        var notificationId = ReadGuid(data, NotificationIdKey);
        data.TryGetValue(EntityTypeKey, out var entityType);
        var knownEntity = !string.IsNullOrWhiteSpace(entityType) && EntityRoutes.ContainsKey(entityType.Trim());

        if (notificationId is null && !knownEntity)
            return null;

        return ForEntity(notificationId, entityType, ReadGuid(data, EntityIdKey));
    }

    /// <summary>Target for an inbox row or payload with the given related entity.</summary>
    public static NotificationDeepLinkTarget ForEntity(Guid? notificationId, string? entityType, Guid? entityId)
    {
        var type = string.IsNullOrWhiteSpace(entityType) ? null : entityType.Trim();
        var route = type is not null && EntityRoutes.TryGetValue(type, out var mapped) ? mapped : InboxRoute;
        return new NotificationDeepLinkTarget(
            route,
            notificationId,
            route == InboxRoute ? null : entityId,
            route == InboxRoute ? null : type);
    }

    /// <summary>True when an inbox row links somewhere other than the inbox itself.</summary>
    public static bool HasDestination(string? entityType) =>
        ForEntity(null, entityType, null).Route != InboxRoute;

    private static Guid? ReadGuid(IReadOnlyDictionary<string, string> data, string key) =>
        data.TryGetValue(key, out var raw)
        && Guid.TryParseExact(raw?.Trim(), "D", out var value)
        && value != Guid.Empty
            ? value
            : null;
}
