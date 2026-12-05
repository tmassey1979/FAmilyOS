#if ANDROID
using Android.App;
using Android.Content;
using AndroidX.Core.App;
using FamilyOS.Maui.Services;
using Microsoft.Maui;

namespace FamilyOS.Maui.Platforms.Android;

/// <summary>Handles Android Auto/notification inline replies without opening the chat screen.</summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class FamilyMessageReplyReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null
            || intent.Action != AndroidAutoMessagingNotifications.ReplyAction)
            return;

        var results = AndroidX.Core.App.RemoteInput.GetResultsFromIntent(intent);
        var reply = results?.GetCharSequence(AndroidAutoMessagingNotifications.ReplyTextKey)?.ToString()?.Trim();
        if (string.IsNullOrWhiteSpace(reply)) return;

        if (!Guid.TryParse(intent.GetStringExtra("channel_id"), out var channelId))
            return;

        var pending = GoAsync();
        _ = SendReplyAsync(reply, channelId, pending);
    }

    private static async Task SendReplyAsync(string reply, Guid channelId, BroadcastReceiver.PendingResult pending)
    {
        try
        {
            var services = IPlatformApplication.Current?.Services;
            var chat = services?.GetService<ChatApiClient>();
            if (chat is not null)
                await chat.SendAsync(reply, channelId);
        }
        catch
        {
            // A failed inline reply remains recoverable in the FamilyOS chat history/composer.
        }
        finally
        {
            pending.Finish();
        }
    }
}
#endif
