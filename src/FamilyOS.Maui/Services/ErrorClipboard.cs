using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.DataTransfer;

namespace FamilyOS.Maui.Services;

/// <summary>Copies diagnostic details from API failures and verifies the clipboard write.</summary>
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
            return await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                await Clipboard.Default.SetTextAsync(text);
                var copied = await Clipboard.Default.GetTextAsync();
                return string.Equals(copied, text, StringComparison.Ordinal);
            });
        }
        catch
        {
            // A clipboard failure must never replace or hide the original API error.
            return false;
        }
    }
}
