namespace FamilyOS.Maui.Services;

public static class FamilyChatHubEndpoint
{
    public static Uri Create(Uri apiBaseUri)
    {
        ArgumentNullException.ThrowIfNull(apiBaseUri);
        if (!apiBaseUri.IsAbsoluteUri)
            throw new ArgumentException("The API base URI must be absolute.", nameof(apiBaseUri));

        return new Uri(apiBaseUri, "hubs/chat");
    }
}
