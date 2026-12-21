using FamilyOS.Domain.Common;

namespace FamilyOS.Domain.Notifications;

/// <summary>FCM device token (legacy Expo tokens are ignored) for a family member — foundation for push (#27).</summary>
public class DeviceRegistration : Entity
{
    public Guid FamilyId { get; private set; }
    public Guid MemberId { get; private set; }
    public string Token { get; private set; } = string.Empty;
    public string Platform { get; private set; } = "unknown";
    public string? DeviceName { get; private set; }
    public DateTime LastSeenAtUtc { get; private set; } = DateTime.UtcNow;
    public bool IsActive { get; private set; } = true;

    private DeviceRegistration() { }

    public static DeviceRegistration Create(
        Guid familyId,
        Guid memberId,
        string token,
        string platform,
        string? deviceName = null)
    {
        if (string.IsNullOrWhiteSpace(token))
            throw new ArgumentException("Token is required.", nameof(token));

        return new DeviceRegistration
        {
            FamilyId = familyId,
            MemberId = memberId,
            Token = token.Trim(),
            Platform = string.IsNullOrWhiteSpace(platform) ? "unknown" : platform.Trim().ToLowerInvariant(),
            DeviceName = string.IsNullOrWhiteSpace(deviceName) ? null : deviceName.Trim(),
            LastSeenAtUtc = DateTime.UtcNow,
            IsActive = true
        };
    }

    public void Touch(string? platform = null, string? deviceName = null)
    {
        LastSeenAtUtc = DateTime.UtcNow;
        IsActive = true;
        if (!string.IsNullOrWhiteSpace(platform))
            Platform = platform.Trim().ToLowerInvariant();
        if (deviceName is not null)
            DeviceName = string.IsNullOrWhiteSpace(deviceName) ? null : deviceName.Trim();
        MarkUpdated();
    }

    /// <summary>
    /// Rebinds this installation token to the currently authenticated member.
    /// A physical installation has one active notification recipient at a time.
    /// </summary>
    public void ReassignTo(Guid familyId, Guid memberId, string? platform = null, string? deviceName = null)
    {
        if (familyId == Guid.Empty)
            throw new ArgumentException("Family ID is required.", nameof(familyId));
        if (memberId == Guid.Empty)
            throw new ArgumentException("Member ID is required.", nameof(memberId));

        FamilyId = familyId;
        MemberId = memberId;
        Touch(platform, deviceName);
    }

    public void Deactivate()
    {
        IsActive = false;
        MarkUpdated();
    }
}
