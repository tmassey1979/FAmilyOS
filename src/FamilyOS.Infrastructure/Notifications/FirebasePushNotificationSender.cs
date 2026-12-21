using FirebaseAdmin.Messaging;
using FamilyOS.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FamilyOS.Infrastructure.Notifications;

/// <summary>Sends push notifications to active Android/iOS FCM registrations.</summary>
public sealed class FirebasePushNotificationSender : IPushNotificationSender
{
    public bool IsConfigured => true;

    private const int MaximumTokensPerMessage = 500;
    private readonly IFamilyOsDbContext _db;
    private readonly FirebaseMessaging _messaging;
    private readonly ILogger<FirebasePushNotificationSender> _logger;

    public FirebasePushNotificationSender(
        IFamilyOsDbContext db,
        FirebaseMessaging messaging,
        ILogger<FirebasePushNotificationSender> logger)
    {
        _db = db;
        _messaging = messaging;
        _logger = logger;
    }

    public Task SendToMemberAsync(
        Guid memberId,
        string title,
        string body,
        IReadOnlyDictionary<string, string>? data = null,
        CancellationToken ct = default) =>
        SendToMembersAsync([memberId], title, body, data, ct);

    public async Task SendToMembersAsync(
        IEnumerable<Guid> memberIds,
        string title,
        string body,
        IReadOnlyDictionary<string, string>? data = null,
        CancellationToken ct = default)
    {
        // A List, not an array: newer C# binds array.Contains to a span overload EF cannot translate.
        var ids = memberIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0) return;

        var registrations = await _db.DeviceRegistrations
            .Where(device => ids.Contains(device.MemberId) && device.IsActive)
            .ToListAsync(ct);

        if (registrations.Count == 0) return;

        var invalidRegistrations = new List<FamilyOS.Domain.Notifications.DeviceRegistration>();
        var sentCount = 0;

        foreach (var batch in registrations
                     .Where(device => !string.IsNullOrWhiteSpace(device.Token)
                         && !device.Token.StartsWith("ExponentPushToken[", StringComparison.Ordinal)
                         && !device.Token.StartsWith("ExpoPushToken[", StringComparison.Ordinal)
                         && !device.Token.StartsWith("local-", StringComparison.OrdinalIgnoreCase))
                     .DistinctBy(device => device.Token)
                     .Chunk(MaximumTokensPerMessage))
        {
            ct.ThrowIfCancellationRequested();
            var message = new MulticastMessage
            {
                Tokens = batch.Select(device => device.Token).ToList(),
                Notification = new FirebaseAdmin.Messaging.Notification
                {
                    Title = title,
                    Body = body
                },
                Data = data is null
                    ? new Dictionary<string, string>()
                    : new Dictionary<string, string>(data)
            };

            try
            {
                var response = await _messaging.SendEachForMulticastAsync(message, ct);
                sentCount += response.SuccessCount;

                if (IsTestNotification(data) && response.SuccessCount == 0 && response.FailureCount > 0)
                    throw new InvalidOperationException("Firebase rejected the test notification for every registered device.");

                for (var index = 0; index < response.Responses.Count; index++)
                {
                    var exception = response.Responses[index].Exception;
                    // Unregistered: the app was uninstalled or the token rotated.
                    // SenderIdMismatch: the token belongs to another Firebase project.
                    // Neither can ever succeed again, so retire the registration.
                    if (exception is FirebaseMessagingException
                        {
                            MessagingErrorCode: MessagingErrorCode.Unregistered or MessagingErrorCode.SenderIdMismatch
                        })
                    {
                        invalidRegistrations.Add(batch[index]);
                    }
                }
            }
            catch (FirebaseMessagingException ex)
            {
                if (IsTestNotification(data))
                    throw;

                _logger.LogWarning(ex, "Firebase rejected a push batch for {DeviceCount} device(s)", batch.Length);
            }
        }

        foreach (var registration in invalidRegistrations.DistinctBy(device => device.Id))
            registration.Deactivate();

        if (invalidRegistrations.Count > 0)
            await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Firebase push delivered to {SuccessCount} device(s); deactivated {InvalidCount} expired token(s)",
            sentCount,
            invalidRegistrations.Count);
    }

    private static bool IsTestNotification(IReadOnlyDictionary<string, string>? data) =>
        data is not null
        && data.TryGetValue("type", out var type)
        && string.Equals(type, "notification_test", StringComparison.Ordinal);
}
