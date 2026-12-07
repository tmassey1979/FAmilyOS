using Plugin.Fingerprint;
using Plugin.Fingerprint.Abstractions;

namespace FamilyOS.Maui.Services;

/// <summary>
/// Protects locally restored FamilyOS sessions with Android biometrics or the
/// device's secure lock credential. This is an app-unlock gate, not an identity
/// provider or a replacement for server-side authorization.
/// </summary>
public interface IDeviceUnlockService
{
    Task<bool> AuthenticateAsync(CancellationToken cancellationToken = default);
}

public sealed class BiometricDeviceUnlockService(IFingerprint fingerprint) : IDeviceUnlockService
{
    private readonly IFingerprint _fingerprint = fingerprint
        ?? throw new ArgumentNullException(nameof(fingerprint));

    public async Task<bool> AuthenticateAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        const bool allowDeviceCredential = true;
        var availability = await _fingerprint.GetAvailabilityAsync(
            allowAlternativeAuthentication: allowDeviceCredential);

        if (availability != FingerprintAvailability.Available)
            return false;

        var request = new AuthenticationRequestConfiguration(
            title: "Unlock FamilyOS",
            reason: "Confirm it's you before opening family and financial information.")
        {
            CancelTitle = "Cancel",
            FallbackTitle = "Use device PIN",
            AllowAlternativeAuthentication = allowDeviceCredential
        };

        cancellationToken.ThrowIfCancellationRequested();
        var result = await _fingerprint.AuthenticateAsync(request);
        return result.Authenticated;
    }
}
