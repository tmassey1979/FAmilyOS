namespace FamilyOS.Application.Interfaces;

/// <summary>Best-effort push to a member's registered devices through the configured push provider.</summary>
public interface IPushNotificationSender
{
    /// <summary>Indicates whether a real push provider is configured for this host.</summary>
    bool IsConfigured => true;
    Task SendToMemberAsync(
        Guid memberId,
        string title,
        string body,
        IReadOnlyDictionary<string, string>? data = null,
        CancellationToken ct = default);

    Task SendToMembersAsync(
        IEnumerable<Guid> memberIds,
        string title,
        string body,
        IReadOnlyDictionary<string, string>? data = null,
        CancellationToken ct = default);
}
