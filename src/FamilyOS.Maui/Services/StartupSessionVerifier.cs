using System.Net;
using System.Net.Sockets;

namespace FamilyOS.Maui.Services;

/// <summary>Household context returned by the API for startup routing; mapped from <c>GET /api/me</c>.</summary>
public sealed record StartupAccountContext(
    Guid? UserId,
    Guid? FamilyId,
    Guid? MemberId,
    bool HasHousehold,
    bool HasCoreEntitlement);

/// <summary>The authoritative startup decision. Protected pages need <see cref="HasHousehold"/>.</summary>
public sealed record StartupSessionOutcome(
    bool HasSession,
    bool HasHousehold,
    bool RequiresSubscription,
    bool SignOutIntentSatisfied,
    StartupAccountContext? Account,
    StartupDestination Destination);

/// <summary>
/// Cold-start session verification. A restored or refreshed token alone never opens the
/// household shell: the API must confirm the user, family and member IDs. A persisted
/// sign-out intent takes precedence over restoring household context.
/// Failures propagate so the caller can classify them with <see cref="StartupFailurePolicy"/>
/// and keep protected pages unavailable.
/// </summary>
public static class StartupSessionVerifier
{
    public static async Task<StartupSessionOutcome> VerifyAsync(
        Func<CancellationToken, Task<string?>> getAccessToken,
        Func<CancellationToken, Task<StartupAccountContext?>> getAccount,
        bool signOutRequired,
        Action<string>? checkpoint = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(getAccessToken);
        ArgumentNullException.ThrowIfNull(getAccount);

        var token = await getAccessToken(cancellationToken);
        var hasSession = !string.IsNullOrWhiteSpace(token);
        StartupAccountContext? account = null;

        if (hasSession && !signOutRequired)
        {
            checkpoint?.Invoke("STARTUP session restored; verifying household context");
            account = await getAccount(cancellationToken);
        }
        else if (hasSession)
        {
            // A persisted sign-out request takes precedence over restoring
            // household scope, offline cache or push registration.
            checkpoint?.Invoke("STARTUP sign-out intent restored; skipping household context");
        }

        var hasHousehold = account?.UserId.HasValue == true
            && account.FamilyId.HasValue
            && account.MemberId.HasValue;
        // The server grants household scope only when access is allowed (paid, referral or an
        // approved bypass), so scope wins over the entitlement flag; checkout is shown only for
        // a household the server did not unlock.
        var requiresSubscription = StartupRouteResolver.ResolveAccountAccess(
            account?.HasHousehold == true, hasHousehold) == AccountAccessRoute.SubscriptionRequired;

        return new StartupSessionOutcome(
            HasSession: hasSession,
            HasHousehold: hasHousehold,
            RequiresSubscription: requiresSubscription,
            SignOutIntentSatisfied: !hasSession && signOutRequired,
            Account: hasHousehold ? account : null,
            Destination: StartupRouteResolver.Resolve(hasSession, hasHousehold));
    }
}

/// <summary>Whether a failed refresh-token grant means the session is gone or the failure is transient.</summary>
public static class TokenRefreshFailurePolicy
{
    /// <summary>
    /// Keycloak answers an expired or revoked refresh token with 400 <c>invalid_grant</c>
    /// (or 401 for a rejected client). Only those clear local tokens; 5xx, timeouts and
    /// transport failures keep the refresh token so startup can retry when back online.
    /// </summary>
    public static bool IsSessionRejected(HttpStatusCode? statusCode) =>
        statusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized;
}

public enum StartupFailureKind
{
    /// <summary>The API rejected the session (401). Local credentials are cleared; sign in again.</summary>
    SessionRejected,
    /// <summary>The API refused household access (403).</summary>
    AccessDenied,
    /// <summary>FamilyOS or the identity provider returned a server error.</summary>
    ServiceUnavailable,
    /// <summary>No connection, DNS failure or timeout.</summary>
    Offline,
    /// <summary>Anything else; fail closed with a generic message.</summary>
    Unknown
}

public sealed record StartupFailure(StartupFailureKind Kind, string Message, bool CanRetry);

/// <summary>
/// Maps a startup verification failure to a safe message and the actions offered on the
/// locked startup gate. Every outcome keeps the household shell unavailable; exception
/// messages and response bodies are never shown.
/// </summary>
public static class StartupFailurePolicy
{
    public const string SessionRejectedMessage = "Your session has expired. Sign in again to continue.";
    public const string AccessDeniedMessage = "This account can't open its household right now. Sign in again or try another account.";
    public const string ServiceUnavailableMessage = "FamilyOS is having trouble right now. Your data is safe. Try again shortly.";
    public const string OfflineMessage = "We couldn't reach FamilyOS. Check your connection and try again.";
    public const string UnknownMessage = "We couldn't verify your account or household. Check your connection and try again.";

    public static StartupFailure Classify(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var status = GetStatusCode(exception);
        if (status == 401)
            return new(StartupFailureKind.SessionRejected, SessionRejectedMessage, CanRetry: false);
        if (status == 403)
            return new(StartupFailureKind.AccessDenied, AccessDeniedMessage, CanRetry: true);
        if (status is >= 500 and <= 599 or 408 or 429)
            return new(StartupFailureKind.ServiceUnavailable, ServiceUnavailableMessage, CanRetry: true);

        if (IsConnectivityFailure(exception))
            return new(StartupFailureKind.Offline, OfflineMessage, CanRetry: true);

        return new(StartupFailureKind.Unknown, UnknownMessage, CanRetry: true);
    }

    private static int? GetStatusCode(Exception exception) => exception switch
    {
        FamilyApiException api => (int)api.StatusCode,
        Api.FamilyApiException api when api.StatusCode > 0 => api.StatusCode,
        HttpRequestException { StatusCode: { } code } => (int)code,
        _ => null
    };

    private static bool IsConnectivityFailure(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is HttpRequestException { StatusCode: null }
                or SocketException
                or TimeoutException
                or TaskCanceledException
                or IOException)
                return true;
        }

        return false;
    }
}
