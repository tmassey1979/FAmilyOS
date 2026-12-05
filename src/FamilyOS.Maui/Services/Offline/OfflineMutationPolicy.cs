namespace FamilyOS.Maui.Services.Offline;

/// <summary>
/// Only queues mutations whose repeated application has safe, replacement-style semantics.
/// State-transition POSTs, financial actions, invitations, and uploads are intentionally excluded.
/// </summary>
public static class OfflineMutationPolicy
{
    public static bool CanQueue(string method, string path)
    {
        if (string.IsNullOrWhiteSpace(method) || string.IsNullOrWhiteSpace(path))
            return false;

        if (!string.Equals(method, "PUT", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(method, "DELETE", StringComparison.OrdinalIgnoreCase))
            return false;

        if (path.Contains('\\') || path.StartsWith("//", StringComparison.Ordinal))
            return false;

        var pathOnly = path.Split('?', 2)[0].Trim('/');
        if (pathOnly.Contains('%'))
            return false;

        var segments = pathOnly.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 2
            && segments[0] == "api"
            && segments[1] == "family")
            return method.Equals("PUT", StringComparison.OrdinalIgnoreCase);

        if (segments.Length == 3 && segments[0] == "api" && segments[1] == "me"
            && segments[2] is "profile" or "quiet-hours")
            return method.Equals("PUT", StringComparison.OrdinalIgnoreCase);

        if (segments.Length == 3 && segments[0] == "api" && segments[1] == "tasks"
            && Guid.TryParse(segments[2], out _))
            return method.Equals("DELETE", StringComparison.OrdinalIgnoreCase)
                || method.Equals("PUT", StringComparison.OrdinalIgnoreCase);

        if (segments.Length == 4 && segments[0] == "api" && segments[1] == "tasks"
            && Guid.TryParse(segments[2], out _) && segments[3] == "planned-times")
            return method.Equals("PUT", StringComparison.OrdinalIgnoreCase);

        if (segments.Length == 3 && segments[0] == "api" && segments[1] == "requests"
            && Guid.TryParse(segments[2], out _))
            return method.Equals("PUT", StringComparison.OrdinalIgnoreCase);

        if (segments.Length == 5 && segments[0] == "api" && segments[1] == "family"
            && segments[2] == "members" && Guid.TryParse(segments[3], out _)
            && segments[4] == "role")
            return method.Equals("PUT", StringComparison.OrdinalIgnoreCase);

        return false;
    }
}
