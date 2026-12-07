using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using Plugin.Firebase.CloudMessaging;
using Plugin.Fingerprint;
using NativeView = Android.Views.View;

namespace FamilyOS.Maui;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.ScreenSize
        | ConfigChanges.Orientation
        | ConfigChanges.UiMode
        | ConfigChanges.ScreenLayout
        | ConfigChanges.SmallestScreenSize
        | ConfigChanges.Density)]
[IntentFilter(new[] { Intent.ActionView },
    Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable },
    DataScheme = "familyos",
    DataHost = "invite")]
public class MainActivity : MauiAppCompatActivity
{
    private NavigationLayoutListener? _navigationLayoutListener;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        CrossFingerprint.SetCurrentActivityResolver(() => this);
        CreateNotificationChannel();
        FirebaseCloudMessagingImplementation.OnNewIntent(Intent);

        // Shell creates its native bottom navigation after Activity.OnCreate.
        // Observe layout until it exists instead of making a one-shot lookup too early.
        var decor = Window?.DecorView;
        if (decor is null) return;

        _navigationLayoutListener = new NavigationLayoutListener(this);
        decor.ViewTreeObserver?.AddOnGlobalLayoutListener(_navigationLayoutListener);
        decor.Post(EnsureBottomNavigationVisible);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        if (intent is not null)
            FirebaseCloudMessagingImplementation.OnNewIntent(intent);
    }

    protected override void OnResume()
    {
        base.OnResume();
        // Reassert visibility after Android resumes or Shell recreates its native chrome.
        Window?.DecorView?.Post(EnsureBottomNavigationVisible);
    }

    private void CreateNotificationChannel()
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O)
            return;

        var channelId = $"{PackageName}.general";
        var notificationManager = (NotificationManager?)GetSystemService(NotificationService);
        notificationManager?.CreateNotificationChannel(
            new NotificationChannel(channelId, "FamilyOS notifications", NotificationImportance.Default));
        FirebaseCloudMessagingImplementation.ChannelId = channelId;
    }

    private void EnsureBottomNavigationVisible()
    {
        var root = Window?.DecorView;
        if (root is null) return;

        var bottomNavigation = FindBottomNavigation(root);
        if (bottomNavigation is null) return;

        bottomNavigation.Visibility = ViewStates.Visible;
        bottomNavigation.Alpha = 1f;
        bottomNavigation.Elevation = Dp(12);
        bottomNavigation.BringToFront();

        // Do not replace Material's internal ImageView layout parameters: Shell owns
        // icon measurement and changing those child layouts can clip or hide glyphs.
        MakeNavigationChildrenVisible(bottomNavigation);
        bottomNavigation.RequestLayout();

        var listener = _navigationLayoutListener;
        if (listener is not null)
        {
            root.ViewTreeObserver?.RemoveOnGlobalLayoutListener(listener);
            _navigationLayoutListener = null;
        }
    }

    private int Dp(float value) => (int)Android.Util.TypedValue.ApplyDimension(
        Android.Util.ComplexUnitType.Dip, value, Resources!.DisplayMetrics!);

    private static ViewGroup? FindBottomNavigation(NativeView view)
    {
        if (view is ViewGroup group)
        {
            if (view.GetType().FullName?.Contains("BottomNavigationView", StringComparison.Ordinal) == true)
                return group;

            for (var i = 0; i < group.ChildCount; i++)
            {
                var found = FindBottomNavigation(group.GetChildAt(i)!);
                if (found is not null) return found;
            }
        }

        return null;
    }

    private static void MakeNavigationChildrenVisible(NativeView view)
    {
        if (view is not ViewGroup group) return;

        for (var i = 0; i < group.ChildCount; i++)
        {
            var child = group.GetChildAt(i)!;
            child.Visibility = ViewStates.Visible;
            child.Alpha = 1f;
            MakeNavigationChildrenVisible(child);
        }
    }

    private sealed class NavigationLayoutListener(MainActivity activity)
        : Java.Lang.Object, ViewTreeObserver.IOnGlobalLayoutListener
    {
        public void OnGlobalLayout() => activity.EnsureBottomNavigationVisible();
    }
}
