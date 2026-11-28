using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.DataTransfer;

namespace FamilyOS.Maui.Services;

/// <summary>Copies diagnostic details from API failures and verifies the platform clipboard write.</summary>
public static class ErrorClipboard
{
    public static Task<bool> TryCopyAsync(Exception exception) =>
        TryCopyTextAsync(exception.ToString());

    public static async Task<bool> TryCopyTextAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        try
        {
#if ANDROID
            // Use Android's native clipboard manager directly. The Essentials clipboard
            // abstraction can report success before Android has accepted the clip, and
            // immediate read-back is unreliable on newer Android releases.
            return await MainThread.InvokeOnMainThreadAsync(() =>
            {
                var context = Android.App.Application.Context;
                var clipboard = context.GetSystemService(Android.Content.Context.ClipboardService)
                    as Android.Content.ClipboardManager;
                if (clipboard is null)
                    return false;

                clipboard.PrimaryClip = Android.Content.ClipData.NewPlainText(
                    "FamilyOS error details", text);

                var storedText = clipboard.PrimaryClip?.GetItemAt(0)?.Text?.ToString();
                return clipboard.HasPrimaryClip &&
                    string.Equals(storedText, text, StringComparison.Ordinal);
            });
#else
            return await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                await Clipboard.Default.SetTextAsync(text);
                return true;
            });
#endif
        }
        catch
        {
            // A clipboard failure must never replace or hide the original API error.
            return false;
        }
    }
}
