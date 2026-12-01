using Android.App;
using Android.Content.PM;
using Android.Views;
using Android.Widget;
using FamilyOS.Maui.Platforms.Android;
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
public class MainActivity : MauiAppCompatActivity
{
    private NavigationLayoutListener? _navigationLayoutListener;

    protected override void OnCreate(Android.OS.Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        AndroidAutoMessagingNotifications.EnsureChannel(this);
        AndroidAutoMessagingNotifications.RequestNotificationPermission(this);

        // Shell creates its native bottom navigation after Activity.OnCreate.
        // Observe layout until it exists instead of making a one-shot lookup too early.
        var decor = Window?.DecorView;
        if (decor is null) return;

        _navigationLayoutListener = new NavigationLayoutListener(this);
        decor.ViewTreeObserver?.AddOnGlobalLayoutListener(_navigationLayoutListener);
        decor.Post(EnsureBottomNavigationVisible);
    }

    protected override void OnResume()
    {
        base.OnResume();
        // Reassert visibility after Android resumes or Shell recreates its native chrome.
        Window?.DecorView?.Post(EnsureBottomNavigationVisible);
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
