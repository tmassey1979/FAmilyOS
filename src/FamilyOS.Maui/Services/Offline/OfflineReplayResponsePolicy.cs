using System.Net;

namespace FamilyOS.Maui.Services.Offline;

public enum OfflineReplayDisposition
{
    Remove,
    RequiresUserAction,
    RetryLater
}

/// <summary>
/// Classifies replay responses without discarding mutations that need correction or retry.
/// </summary>
public static class OfflineReplayResponsePolicy
{
    public static bool CanReplay(bool requiresUserAction) => !requiresUserAction;

    public static OfflineReplayDisposition Resolve(HttpStatusCode statusCode)
    {
        var code = (int)statusCode;
        if (code is >= 200 and <= 299)
            return OfflineReplayDisposition.Remove;

        if (code is >= 400 and <= 499
            && statusCode is not HttpStatusCode.RequestTimeout
            && statusCode is not HttpStatusCode.TooManyRequests)
        {
            return OfflineReplayDisposition.RequiresUserAction;
        }

        return OfflineReplayDisposition.RetryLater;
    }
}
