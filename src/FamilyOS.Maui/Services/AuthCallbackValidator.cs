using System.Security.Cryptography;
using System.Text;

namespace FamilyOS.Maui.Services;

/// <summary>
/// Validates the Keycloak Authorization Code + PKCE browser callback before any token
/// exchange. The returned state is checked first so a forged or replayed callback can
/// never be treated as a provider error or a usable code. Provider error details are
/// mapped to fixed, user-safe messages and are never surfaced or logged.
/// </summary>
public static class AuthCallbackValidator
{
    public const string InvalidStateMessage = "The identity provider returned an invalid sign-in state.";
    public const string MissingCodeMessage = "The identity provider did not complete sign-in. Try again.";
    public const string CancelledMessage = "Sign-in was cancelled. No account changes were made.";
    public const string InteractionRequiredMessage = "Your identity-provider session needs attention. Try signing in again.";
    public const string ProviderUnavailableMessage = "The sign-in service is temporarily unavailable. Try again shortly.";
    public const string ProviderRejectedMessage = "The identity provider could not complete sign-in. Check your account and try again.";

    /// <summary>
    /// Returns the authorization code from a valid callback.
    /// Throws <see cref="InvalidOperationException"/> when the state is missing or does not
    /// match, and <see cref="AuthenticationFlowException"/> for provider errors or a missing code.
    /// </summary>
    public static string GetAuthorizationCode(IReadOnlyDictionary<string, string> properties, string expectedState)
    {
        ArgumentNullException.ThrowIfNull(properties);
        if (string.IsNullOrEmpty(expectedState))
            throw new ArgumentException("The expected sign-in state is required.", nameof(expectedState));

        if (!properties.TryGetValue("state", out var returnedState)
            || returnedState is null
            || returnedState.Length != expectedState.Length
            || !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expectedState),
                Encoding.UTF8.GetBytes(returnedState)))
        {
            throw new InvalidOperationException(InvalidStateMessage);
        }

        if (properties.TryGetValue("error", out var providerError) && !string.IsNullOrWhiteSpace(providerError))
            throw new AuthenticationFlowException(MapProviderError(providerError));

        if (!properties.TryGetValue("code", out var code) || string.IsNullOrWhiteSpace(code))
            throw new AuthenticationFlowException(MissingCodeMessage);

        return code;
    }

    public static string MapProviderError(string? providerError) => providerError switch
    {
        "access_denied" => CancelledMessage,
        "login_required" or "interaction_required" => InteractionRequiredMessage,
        "temporarily_unavailable" or "server_error" => ProviderUnavailableMessage,
        _ => ProviderRejectedMessage
    };
}

/// <summary>A safe, user-displayable authentication outcome without provider response details.</summary>
public sealed class AuthenticationFlowException : Exception
{
    public AuthenticationFlowException(string message) : base(message) { }
}
