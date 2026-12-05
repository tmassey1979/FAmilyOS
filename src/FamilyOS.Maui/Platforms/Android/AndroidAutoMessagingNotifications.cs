#if ANDROID
using Android.App;
using Android.Content;
using Android.OS;
using AndroidX.Core.App;
using AndroidX.Core.Content;

namespace FamilyOS.Maui.Platforms.Android;

/// <summary>
/// Renders family chat messages using Android's standard MessagingStyle so Android Auto
/// can present them as conversation notifications. Message delivery is supplied by the
/// app's push/realtime transport; this class deliberately does not poll in the background.
/// </summary>
public static class AndroidAutoMessagingNotifications
{
    public const string ChannelId = "familyos_family_messages";
    public const string ReplyAction = "com.familyos.app.action.REPLY_TO_FAMILY";
    public const string ReplyTextKey = "familyos_reply_text";
    private const int PermissionRequestCode = 7401;

    public static void EnsureChannel(Context context)
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O) return;
        var manager = (NotificationManager?)context.GetSystemService(Context.NotificationService);
        if (manager is null) return;
        var channel = new NotificationChannel(ChannelId, "Family messages", NotificationImportance.High)
        {
            Description = "Messages from your FamilyOS household"
        };
        channel.SetShowBadge(true);
        manager.CreateNotificationChannel(channel);
    }

    public static void RequestNotificationPermission(Activity activity)
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.Tiramisu) return;
        if (ContextCompat.CheckSelfPermission(activity, global::global::Android.Manifest.Permission.PostNotifications)
            == global::global::Android.Content.PM.Permission.Granted) return;
        ActivityCompat.RequestPermissions(activity,
            new[] { global::Android.Manifest.Permission.PostNotifications }, PermissionRequestCode);
    }

    public static void ShowIncomingMessage(
        Context context,
        Guid channelId,
        Guid messageId,
        string conversationName,
        string senderName,
        string body,
        DateTime sentAtUtc)
    {
        if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu
            && ContextCompat.CheckSelfPermission(context, global::Android.Manifest.Permission.PostNotifications)
                != global::Android.Content.PM.Permission.Granted)
            return;

        EnsureChannel(context);

        var me = new AndroidX.Core.App.Person.Builder().SetName("You").Build();
        var sender = new AndroidX.Core.App.Person.Builder().SetName(senderName).Build();
        var style = new NotificationCompat.MessagingStyle(me)
            .AddMessage(body, new DateTimeOffset(sentAtUtc.ToUniversalTime()).ToUnixTimeMilliseconds(), sender)
            .SetConversationTitle(conversationName)
            .SetGroupConversation(false);

        var replyIntent = new Intent(context, typeof(FamilyMessageReplyReceiver));
        replyIntent.SetAction(ReplyAction);
        replyIntent.PutExtra("channel_id", channelId.ToString("D"));
        replyIntent.PutExtra("message_id", messageId.ToString("D"));
        var pendingIntent = PendingIntent.GetBroadcast(
            context,
            messageId.GetHashCode(),
            replyIntent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Mutable);

        var remoteInput = new AndroidX.Core.App.RemoteInput.Builder(ReplyTextKey)
            .SetLabel(new Java.Lang.String("Reply to your family"))
            .Build();
        var replyAction = new NotificationCompat.Action.Builder(
                global::Android.Resource.Drawable.IcMenuSend, "Reply", pendingIntent)
            .AddRemoteInput(remoteInput)
            .SetAllowGeneratedReplies(true)
            .Build();

        var notification = new NotificationCompat.Builder(context, ChannelId)
            .SetSmallIcon(global::Android.Resource.Drawable.IcDialogInfo)
            .SetContentTitle(senderName)
            .SetContentText(body)
            .SetCategory(NotificationCompat.CategoryMessage)
            .SetPriority((int)NotificationPriority.High)
            .SetVisibility(NotificationCompat.VisibilityPrivate)
            .SetAutoCancel(true)
            .SetStyle(style)
            .AddAction(replyAction)
            .Build();

        NotificationManagerCompat.From(context).Notify(messageId.GetHashCode(), notification);
    }
}
#endif
