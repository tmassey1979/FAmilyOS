namespace FamilyOS.Maui.Services;

/// <summary>One kind of household notification: what triggers it and who receives it.</summary>
public sealed record NotificationCatalogEntry(
    string Type,
    string Label,
    string Trigger,
    string Recipients,
    bool QuietHoursApply);

/// <summary>
/// User-facing catalog of every notification the server creates. It mirrors docs/NOTIFICATIONS.md;
/// recipient selection itself stays on the server. Every inbox item is also pushed to the
/// recipient's registered devices once, unless quiet hours hold back non-safety pushes.
/// </summary>
public static class NotificationCatalog
{
    public static IReadOnlyList<NotificationCatalogEntry> Entries { get; } =
    [
        new("TaskAssigned", "Task assigned",
            "Someone assigns or reassigns a task to you, a recurring task's next occurrence is created, or a paused task resumes.",
            "The assignee, unless they assigned it to themselves.", true),
        new("TaskDeclined", "Task declined",
            "The assignee declines a task.",
            "The member who created the task.", true),
        new("Info", "Chore update",
            "A child submits a chore for its reward, or an adult approves the reward. Adults can also send a manual note.",
            "For a submitted chore, every active owner and adult. For an approved reward, the child.", true),
        new("RequestReceived", "Request received",
            "A household request is submitted and addressed to you.",
            "The member the request is addressed to.", true),
        new("RequestSubmitted", "Request needs a decision",
            "A household request is submitted.",
            "Every active owner and adult, except the member who asked.", true),
        new("RequestQuestionAsked", "Question about your request",
            "An approver asks a question about your request.",
            "The member who made the request.", true),
        new("RequestApproved", "Request approved",
            "An approver approves your request, including an owner override.",
            "The member who made the request.", true),
        new("RequestDenied", "Request denied",
            "An approver denies your request, including an owner override.",
            "The member who made the request.", true),
        new("ConditionPending", "Condition pending",
            "Reserved for request conditions waiting on someone. Not sent today.",
            "No one yet.", true),
        new("CalendarReminder", "Added to the calendar",
            "An approved request or met condition puts an event on the household calendar for you.",
            "The member who made the request, unless they scheduled it themselves.", true),
        new("ProcurementChanged", "Shopping updated",
            "An approved request or met condition adds items to the shopping list for you.",
            "The member who made the request, unless they added it themselves.", true),
        new("LocationArrived", "Arrived at a place",
            "A member who shares location with you arrives at a saved place.",
            "Members that person has allowed to see their location.", true),
        new("LocationDeparted", "Left a place",
            "A member who shares location with you leaves a saved place.",
            "Members that person has allowed to see their location.", true),
        new("EmergencySos", "Emergency SOS",
            "A member presses SOS.",
            "Every other active member of the household.", false),
        new("CheckInRequested", "Check-in requested",
            "A member asks you to check in.",
            "The member asked to check in.", false),
        new("CheckInResponded", "Check-in answered",
            "A member answers your check-in request.",
            "The member who asked for the check-in.", false),
    ];

    private static readonly Dictionary<string, NotificationCatalogEntry> ByType =
        Entries.ToDictionary(entry => entry.Type, StringComparer.OrdinalIgnoreCase);

    public static NotificationCatalogEntry? Find(string? type) =>
        type is not null && ByType.TryGetValue(type, out var entry) ? entry : null;

    /// <summary>Friendly label for an inbox item; unknown types fall back to a neutral label.</summary>
    public static string LabelFor(string? type) => Find(type)?.Label ?? "Household update";

    /// <summary>Explains to the current member why this inbox item reached them.</summary>
    public static string WhyYouGotThis(string? type) => Find(type) switch
    {
        null => "Sent by your household.",
        { } entry => $"Sent when: {entry.Trigger}",
    };

    public static string DeliveryNote(NotificationCatalogEntry entry) => entry.QuietHoursApply
        ? "In the inbox and as a push. Pushes wait out your quiet hours."
        : "In the inbox and as a push, even during quiet hours.";
}
