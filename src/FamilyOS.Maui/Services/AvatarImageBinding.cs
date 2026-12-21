using Microsoft.Extensions.DependencyInjection;

namespace FamilyOS.Maui.Services;

/// <summary>Binds a household-private profile photo to an <see cref="Image"/> via <see cref="AvatarImageLoader"/>.</summary>
public static class AvatarImageBinding
{
    public static void LoadInto(Image image, string? avatarUrl, Action? onUnavailable = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        _ = LoadAsync(image, avatarUrl, onUnavailable);
    }

    private static async Task LoadAsync(Image image, string? avatarUrl, Action? onUnavailable)
    {
        byte[]? bytes = null;
        try
        {
            var loader = IPlatformApplication.Current?.Services.GetService<AvatarImageLoader>();
            if (loader is not null)
                bytes = await loader.GetAsync(avatarUrl);
        }
        catch (Exception)
        {
            // A missing photo must never break the page; initials or the placeholder remain.
            bytes = null;
        }

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            if (bytes is null)
            {
                onUnavailable?.Invoke();
                return;
            }

            image.Source = ImageSource.FromStream(() => new MemoryStream(bytes));
        });
    }
}
