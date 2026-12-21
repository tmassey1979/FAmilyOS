using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace FamilyOS.Api.Observability;

/// <summary>
/// Allowlist redaction for anything that leaves the API as telemetry (logs, PostHog).
/// Request paths keep only route literals; every other segment becomes a placeholder, because
/// some paths carry bearer secrets (invite codes) or personal file names.
/// </summary>
public static partial class TelemetryRedactor
{
    [GeneratedRegex("^[a-z][a-z-]*$")]
    private static partial Regex RouteLiteral();

    /// <summary>Segments after these literals are always values, even if they look like words.</summary>
    private static readonly HashSet<string> ValueFollows = new(StringComparer.OrdinalIgnoreCase) { "invites" };

    public static string RedactPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return string.Empty;

        var segments = path.Split('/');
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment.Length == 0)
                continue;
            var previous = i > 0 ? segments[i - 1] : string.Empty;
            if (ValueFollows.Contains(previous))
                segments[i] = Guid.TryParse(segment, out _) ? "{id}" : "{code}";
            else if (Guid.TryParse(segment, out _))
                segments[i] = "{id}";
            else if (segment.Length > 40 || !RouteLiteral().IsMatch(segment))
                segments[i] = "{value}";
        }
        return string.Join('/', segments);
    }

    /// <summary>Stable pseudonymous id for an account; the raw subject never leaves the API.</summary>
    public static string PseudonymousId(string subject) =>
        "u_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(subject)))[..16].ToLowerInvariant();

    /// <summary>Exception types, outermost first, without messages (messages can carry user data).</summary>
    public static string ExceptionTypes(Exception exception)
    {
        var types = new List<string>();
        for (var current = exception; current is not null; current = current.InnerException)
            types.Add(current.GetType().FullName ?? current.GetType().Name);
        return string.Join(" -> ", types);
    }

    /// <summary>Stack frames of the exception chain, without any message text.</summary>
    public static string StackTraces(Exception exception)
    {
        var builder = new StringBuilder();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            builder.AppendLine(current.GetType().FullName);
            if (!string.IsNullOrWhiteSpace(current.StackTrace))
                builder.AppendLine(current.StackTrace);
        }
        return builder.ToString().TrimEnd();
    }
}
