namespace FamilyOS.Maui.Services.Offline;

public static class OfflineMutationUrl
{
    public static Uri Create(Uri apiBaseUri, string path)
    {
        ArgumentNullException.ThrowIfNull(apiBaseUri);
        if (!apiBaseUri.IsAbsoluteUri)
            throw new ArgumentException("The API base URI must be absolute.", nameof(apiBaseUri));
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("An API-relative mutation path is required.", nameof(path));

        var candidate = path.Trim();
        if (candidate.StartsWith("//", StringComparison.Ordinal)
            || candidate.Contains('\\')
            || Uri.TryCreate(candidate, UriKind.Absolute, out _))
            throw new ArgumentException("Offline mutations must target a relative API path.", nameof(path));

        var normalizedBase = apiBaseUri.AbsoluteUri.EndsWith("/", StringComparison.Ordinal)
            ? apiBaseUri
            : new Uri(apiBaseUri.AbsoluteUri + "/", UriKind.Absolute);
        var result = new Uri(normalizedBase, candidate.TrimStart('/'));

        if (result.Scheme != normalizedBase.Scheme
            || result.Host != normalizedBase.Host
            || result.Port != normalizedBase.Port
            || !result.AbsolutePath.StartsWith(normalizedBase.AbsolutePath, StringComparison.Ordinal))
            throw new ArgumentException("Offline mutation path escapes the configured API base path.", nameof(path));

        return result;
    }
}
