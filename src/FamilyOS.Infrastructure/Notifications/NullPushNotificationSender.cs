using FamilyOS.Application.Interfaces;

namespace FamilyOS.Infrastructure.Notifications;

/// <summary>No-op for unit tests / hosts without push.</summary>
public sealed class NullPushNotificationSender : IPushNotificationSender
{
    public bool IsConfigured => false;
    public Task SendToMemberAsync(
        Guid memberId, string title, string body,
        IReadOnlyDictionary<string, string>? data = null, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task SendToMembersAsync(
        IEnumerable<Guid> memberIds, string title, string body,
        IReadOnlyDictionary<string, string>? data = null, CancellationToken ct = default) =>
        Task.CompletedTask;
}
