namespace FamilyOS.Infrastructure.Notifications;

using FamilyOS.Application.Interfaces;

/// <summary>No-op until a native platform push provider is configured.</summary>
public sealed class NullPushNotificationSender : IPushNotificationSender
{
    public Task SendToMemberAsync(
        Guid memberId, string title, string body,
        IReadOnlyDictionary<string, string>? data = null, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task SendToMembersAsync(
        IEnumerable<Guid> memberIds, string title, string body,
        IReadOnlyDictionary<string, string>? data = null, CancellationToken ct = default) =>
        Task.CompletedTask;
}
