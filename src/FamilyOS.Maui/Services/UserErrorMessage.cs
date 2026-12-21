using System.Net.Sockets;
using System.Text.Json;

namespace FamilyOS.Maui.Services;

/// <summary>
/// Turns an exception into text that is safe to show on screen. FamilyOS's own
/// exceptions (API errors, sign-in outcomes, offline queueing, validation) already carry
/// user-facing messages and pass through. Transport, timeout and parsing failures from
/// the framework carry host names, addresses or internal detail, so they are replaced
/// with fixed, actionable messages.
/// </summary>
public static class UserErrorMessage
{
    public const string Offline = "FamilyOS could not be reached. Check your connection and try again.";
    public const string TimedOut = "FamilyOS took too long to respond. Check your connection and try again.";
    public const string Cancelled = "The request was cancelled. Try again.";
    public const string UnexpectedResponse = "FamilyOS returned an unexpected response. Try again shortly.";
    public const string Generic = "Something went wrong. Try again.";

    public static string From(Exception? exception)
    {
        if (exception is null)
            return Generic;

        switch (exception)
        {
            case HttpRequestException { StatusCode: { } status }:
                return Api.FamilyApiErrorParser.GetMessage(status, null, Generic);
            case HttpRequestException:
            case SocketException:
                return Offline;
            case TaskCanceledException:
            case TimeoutException:
                // HttpClient timeouts and per-request CancelAfter deadlines surface as
                // TaskCanceledException; user-initiated cancellation is handled by callers.
                return TimedOut;
            case OperationCanceledException:
                return Cancelled;
            case JsonException:
            case NotSupportedException when HasInner<JsonException>(exception):
                return UnexpectedResponse;
            case IOException:
                return Offline;
            case AggregateException aggregate when aggregate.InnerExceptions.Count == 1:
                return From(aggregate.InnerException);
        }

        return string.IsNullOrWhiteSpace(exception.Message) ? Generic : exception.Message;
    }

    private static bool HasInner<T>(Exception exception) where T : Exception
    {
        for (var current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is T)
                return true;
        }

        return false;
    }
}
