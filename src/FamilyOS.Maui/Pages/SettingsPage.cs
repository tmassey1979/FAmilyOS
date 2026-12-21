using FamilyOS.Maui.Configuration;
using FamilyOS.Maui.Controls;
using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

/// <summary>Account overview and quiet-hours controls.</summary>
public sealed class SettingsPage : ContentPage
{
    private readonly MeApiClient _me;
    private readonly FamilyApiClient _family;
    private readonly NotificationsApiClient _notifications;
    private readonly IThemeService _theme;
    private readonly Picker _themePreference = new() { Title = "Choose appearance" };
    private readonly Label _account = new() { FontSize = 14 };
    private readonly Label _profileName = new() { FontSize = 20, FontAttributes = FontAttributes.Bold };
    private readonly Image _profilePhoto = new()
    {
        WidthRequest = 76,
        HeightRequest = 76,
        Aspect = Aspect.AspectFill,
        Clip = new Microsoft.Maui.Controls.Shapes.EllipseGeometry
        {
            Center = new Point(38, 38),
            RadiusX = 38,
            RadiusY = 38
        }
    };
    private ProfileDto? _profile;
    private readonly Label _household = new() { FontSize = 14 };
    private readonly Entry _starValue = new() { Keyboard = Keyboard.Numeric, Placeholder = "0.01", WidthRequest = 140 };
    private readonly Button _saveStarValue = new() { Text = "Save Star value" };
    private View _starRateCard = new ContentView();
    private readonly Label _status = new() { FontSize = 12 };
    private readonly Label _googleStatus = new() { FontSize = 13 };
    private readonly Button _googleConnect = new() { Text = "Connect Google Calendar" };
    private readonly Button _googleSync = new() { Text = "Sync now" };
    private readonly Button _googleDisconnect = new() { Text = "Disconnect" };
    private readonly Button _sendTestNotification = new() { Text = "Send test notification" };
    private readonly Button _managePermissions = new() { Text = "Manage app permissions" };
    private readonly Switch _enabled = new();
    private readonly TimePicker _start = new() { Time = new TimeSpan(22, 0, 0), Format = "h:mm tt", WidthRequest = 120 };
    private readonly TimePicker _end = new() { Time = new TimeSpan(7, 0, 0), Format = "h:mm tt", WidthRequest = 120 };
    private readonly Button _save = new() { Text = "Save quiet hours" };
    private readonly Button _signOut = new() { Text = "Sign out", HeightRequest = 48 };
    private readonly Button _resetFamily = new() { Text = "Reset family data", IsVisible = false };
    private readonly Border _resetCard;
    private readonly View _googleCard;
    private bool _busy;
#if DEBUG
    private const bool IsDebugBuild = true;
#else
    private const bool IsDebugBuild = false;
#endif

    public SettingsPage(MeApiClient me, FamilyApiClient family, IThemeService theme, NotificationsApiClient notifications)
    {
        // Theme-aware colors: white on the dark-theme danger color is only 2.4:1.
        _resetFamily.SetDynamicResource(Button.BackgroundColorProperty, "AccentDanger");
        _resetFamily.SetDynamicResource(Button.TextColorProperty, "TextOnAccent");
        _me = me;
        _family = family;
        _theme = theme;
        _notifications = notifications;
        Title = "Settings";
        _save.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        _resetFamily.Clicked += async (_, _) => await ResetFamilyAsync();
        _signOut.SetDynamicResource(VisualElement.StyleProperty, "FoDangerButtonStyle");
        _signOut.Clicked += async (_, _) => await SignOutAsync();
        _status.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _account.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
        _household.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
        _save.Clicked += async (_, _) => await SaveAsync();
        _saveStarValue.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        _saveStarValue.Clicked += async (_, _) => await SaveStarValueAsync();
        _googleConnect.Clicked += async (_, _) => await ConnectGoogleCalendarAsync();
        _googleSync.Clicked += async (_, _) => await SyncGoogleCalendarAsync();
        _googleDisconnect.Clicked += async (_, _) => await DisconnectGoogleCalendarAsync();
        _sendTestNotification.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        _sendTestNotification.Clicked += async (_, _) => await SendTestNotificationAsync();
        _managePermissions.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        _managePermissions.Clicked += (_, _) => AppInfo.ShowSettingsUI();
        _themePreference.ItemsSource = SettingsThemePreferencePolicy.Options.ToList();
        _themePreference.SelectedIndex = SettingsThemePreferencePolicy.GetSelectedIndex(_theme.Preference.ToString());
        _themePreference.SelectedIndexChanged += (_, _) =>
        {
            var name = SettingsThemePreferencePolicy.GetPreferenceName(_themePreference.SelectedIndex);
            if (Enum.TryParse<AppThemePreference>(name, out var preference))
            {
                _theme.SetPreference(preference);
                _status.Text = $"Appearance set to {name.ToLowerInvariant()}.";
            }
        };

        var heading = new Label { Text = "Settings", FontSize = 26, FontAttributes = FontAttributes.Bold };
        heading.SetDynamicResource(VisualElement.StyleProperty, "TextDisplay");
        var photoFrame = new Border { WidthRequest = 80, HeightRequest = 80, StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 40 }, Content = _profilePhoto };
        var profileActions = new HorizontalStackLayout { Spacing = 8 };
        var changePhoto = new Button { Text = "Change picture", FontSize = 12 };
        changePhoto.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        changePhoto.Clicked += async (_, _) => await ChangeProfilePhotoAsync();
        var editProfile = new Button { Text = "Edit name", FontSize = 12 };
        editProfile.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        editProfile.Clicked += async (_, _) => await EditProfileNameAsync();
        profileActions.Children.Add(changePhoto);
        profileActions.Children.Add(editProfile);
        var profileCard = new Border { Padding = 16, Content = new VerticalStackLayout { Spacing = 10, Children = { new Label { Text = "My profile", FontSize = 18, FontAttributes = FontAttributes.Bold }, new HorizontalStackLayout { Spacing = 14, Children = { photoFrame, new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { _profileName, new Label { Text = "Your name and photo shown to your family", FontSize = 12 } } } } }, profileActions } } };
        profileCard.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        var appearanceCard = Card("Appearance", new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                new Label { Text = "Choose how FamilyOS looks on this device. System follows your device setting.", FontSize = 13 },
                _themePreference
            }
        });
        var accountCard = Card("Account & household", new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                new Label { Text = "Account", FontAttributes = FontAttributes.Bold },
                _account,
                new BoxView { HeightRequest = 1, Opacity = 0.18 },
                new Label { Text = "Household", FontAttributes = FontAttributes.Bold },
                _household
            }
        });
        _starRateCard = Card("Children's Star conversion", new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                new Label { Text = "Set the dollar value of one Star. The default is 100 Stars = $1.00.", FontSize = 13 },
                new HorizontalStackLayout { Spacing = 8, Children = { new Label { Text = "$ per Star", VerticalOptions = LayoutOptions.Center }, _starValue } },
                _saveStarValue
            }
        });
        _starRateCard = Card("Children's Star conversion", new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                new Label { Text = "Set the dollar value of one Star. The default is 100 Stars = $1.00.", FontSize = 13 },
                new HorizontalStackLayout { Spacing = 8, Children = { new Label { Text = "$ per Star", VerticalOptions = LayoutOptions.Center }, _starValue } },
                _saveStarValue
            }
        });
        var toggleRow = SettingsControlFactory.CreateSwitchRow("Enable quiet hours", _enabled);
        var timeRow = new HorizontalStackLayout
        {
            Spacing = 18,
            Children =
            {
                SettingsControlFactory.CreateTimePickerField("Start", _start),
                SettingsControlFactory.CreateTimePickerField("End", _end)
            }
        };
        var quietCard = SettingsControlFactory.CreateCollapsibleSection(
            "Quiet hours",
            "Mute non-urgent household notifications during this local-time window.",
            false,
            toggleRow,
            timeRow,
            _save);
        _googleCard = SettingsControlFactory.CreateCollapsibleSection(
            "Google Calendar",
            "Connect your personal Google Calendar to sync events with the household calendar.",
            false,
            _googleStatus,
            new HorizontalStackLayout { Spacing = 8, Children = { _googleConnect, _googleSync, _googleDisconnect } });
        _googleCard.IsVisible = false;
        var notificationCard = Card("Push notifications", new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                new Label { Text = "Send a test push notification to this account's registered devices. Your phone must have notification permission enabled.", FontSize = 13 },
                _sendTestNotification,
                new Label { Text = "Approved permissions remain granted across normal app updates. To change a permission later, use Android app settings.", FontSize = 12 },
                _managePermissions
            }
        });
        var pendingChangesButton = new Button { Text = "Review pending changes" };
        pendingChangesButton.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        pendingChangesButton.Clicked += async (_, _) => await Shell.Current.GoToAsync(nameof(PendingChangesPage));
        var pendingChangesCard = Card("Offline changes", new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                new Label { Text = "Review changes waiting to sync. Failed changes stay here until you retry or discard them.", FontSize = 13 },
                pendingChangesButton
            }
        });
        var developerTools = new VerticalStackLayout { Spacing = 8 };
        developerTools.Children.Add(new Label { Text = "Debug builds only. These screens are not in release builds.", FontSize = 12 });
        foreach (var (label, route) in new[]
        {
            ("Startup diagnostics", nameof(StartupDiagnosticsPage)),
            ("Design system gallery", nameof(DesignSystemGalleryPage)),
            ("Access token", nameof(AccessTokenPage)),
        })
        {
            var open = new Button { Text = label };
            open.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
            open.Clicked += async (_, _) => await Shell.Current.GoToAsync(route);
            developerTools.Children.Add(open);
        }
        var developerCard = Card("Developer tools", developerTools);
        developerCard.IsVisible = SettingsAccessPolicy.CanOpenDeveloperTools(IsDebugBuild);
        var resetHeading = new Label { Text = "Reset family data", FontSize = 18, FontAttributes = FontAttributes.Bold };
        resetHeading.SetDynamicResource(VisualElement.StyleProperty, "TextTitle");
        var resetCard = new Border
        {
            Padding = 16,
            Content = new VerticalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    resetHeading,
                    new Label { Text = "Permanently erase this household, its members and family activity. Sign-in accounts are preserved. Only the household owner can do this.", FontSize = 13 },
                    _resetFamily
                }
            }
        };
        resetCard.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        _resetCard = resetCard;
        Content = new RefreshView
        {
            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Padding = new Thickness(18, 12),
                    Spacing = 14,
                    Children = { heading, _status, profileCard, appearanceCard, accountCard, _starRateCard, quietCard, _googleCard, notificationCard, pendingChangesCard, developerCard, resetCard, _signOut }
                }
            },
            Command = new Command(async () => await LoadAsync())
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (string.IsNullOrEmpty(_account.Text)) await LoadAsync();
    }

    private async Task SignOutAsync()
    {
        var confirmed = await DisplayAlert("Sign out?", "You’ll need to sign in again to use FamilyOS on this device.", "Sign out", "Cancel");
        if (!confirmed) return;

        _signOut.IsEnabled = false;
        _status.Text = "Signing out…";
        try
        {
            if (Application.Current is not App app)
                throw new InvalidOperationException("The application session is unavailable.");
            await app.SignOutAsync();
        }
        catch (Exception ex)
        {
            _status.Text = $"Could not sign out: {UserErrorMessage.From(ex)}";
            _signOut.IsEnabled = true;
        }
    }

    private static Border Card(string title, View content)
    {
        var heading = new Label { Text = title, FontSize = 18, FontAttributes = FontAttributes.Bold };
        heading.SetDynamicResource(VisualElement.StyleProperty, "TextTitle");
        var card = new Border { Padding = 16, Content = new VerticalStackLayout { Spacing = 10, Children = { heading, content } } };
        card.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return card;
    }

    private async Task LoadAsync()
    {
        if (_busy) return;
        _busy = true;
        _status.Text = "Loading settings…";
        try
        {
            var meTask = _me.GetAsync();
            var profileTask = _me.GetProfileAsync();
            var familyTask = _family.GetFamilyAsync();
            var quietTask = _me.GetQuietHoursAsync();
            await Task.WhenAll(meTask, profileTask, familyTask, quietTask);
            var me = await meTask;
            _profile = await profileTask;
            _profileName.Text = _profile.DisplayName;
            if (!string.IsNullOrWhiteSpace(_profile.AvatarUrl))
            {
                // Household-private photo: loaded with the session token, never as a public URI.
                _profilePhoto.Source = null;
                AvatarImageBinding.LoadInto(_profilePhoto, _profile.AvatarUrl);
            }
            else
            {
                _profilePhoto.Source = null;
                _profilePhoto.BackgroundColor = (Color)Application.Current!.Resources["BgGlow"];
            }
            var family = await familyTask;
            var quiet = await quietTask;
            var isChild = string.Equals(me.Role, "Child", StringComparison.OrdinalIgnoreCase);
            _googleCard.IsVisible = !isChild;

            GoogleCalendarStatusDto? google = null;
            if (!isChild)
            {
                try
                {
                    google = await _me.GetGoogleCalendarStatusAsync();
                }
                catch (FamilyApiException)
                {
                    // An optional integration must never block core account settings.
                }
            }

            _googleStatus.Text = google is null
                ? "Google Calendar status is temporarily unavailable."
                : !google.Configured
                    ? "Google Calendar integration is not configured on the server."
                    : google.Connected
                        ? $"Connected{(string.IsNullOrWhiteSpace(google.Email) ? "" : $" as {google.Email}")}. Last sync: {(google.LastSyncAtUtc.HasValue ? google.LastSyncAtUtc.Value.ToLocalTime().ToString("g") : "not yet synced")}."
                        : "Not connected.";
            _googleConnect.IsVisible = google?.Configured == true && google.Connected == false;
            _googleSync.IsVisible = google?.Configured == true && google.Connected;
            _googleDisconnect.IsVisible = google?.Configured == true && google.Connected;
            _account.Text = isChild ? $"Signed in as {_profile.DisplayName}" : $"Role: {me.Role ?? "Member"}";
            _household.Text = $"{family.Name}\n{family.Members.Count(x => x.IsActive)} active members";
            _starValue.Text = family.StarValueInUsd.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
            _starRateCard.IsVisible = string.Equals(me.Role, "Owner", StringComparison.OrdinalIgnoreCase);
            _starValue.Text = family.StarValueInUsd.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
            _starRateCard.IsVisible = string.Equals(me.Role, "Owner", StringComparison.OrdinalIgnoreCase);
            _resetFamily.IsVisible = SettingsAccessPolicy.CanResetFamilyData(
                isDebugBuild: IsDebugBuild,
                isOwner: string.Equals(me.Role, "Owner", StringComparison.OrdinalIgnoreCase));
            _resetCard.IsVisible = _resetFamily.IsVisible;
            _themePreference.SelectedIndex = SettingsThemePreferencePolicy.GetSelectedIndex(_theme.Preference.ToString());
            _enabled.IsToggled = quiet.Enabled;
            _start.Time = TimeSpan.FromMinutes(quiet.StartMinutes ?? 1320);
            _end.Time = TimeSpan.FromMinutes(quiet.EndMinutes ?? 420);
            _status.Text = "Settings loaded.";
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch (HttpRequestException) { _status.Text = "FamilyOS could not be reached. Check your connection."; }
        catch (Exception) { _status.Text = "Could not load settings. Try refreshing."; }
        finally { _busy = false; }
    }

    private async Task EditProfileNameAsync()
    {
        if (_profile is null) return;
        var name = await DisplayPromptAsync("Your name", "How should your family see you?", "Save", "Cancel", initialValue: _profile.DisplayName);
        if (name is null) return;
        name = name.Trim();
        if (string.IsNullOrWhiteSpace(name)) { _status.Text = "Enter a display name."; return; }
        try { await _me.UpdateProfileAsync(name); _status.Text = "Profile updated."; await LoadAsync(); }
        catch (Exception ex) { _status.Text = ex is FamilyApiException ? UserErrorMessage.From(ex) : "Could not update your profile."; }
    }

    private async Task ChangeProfilePhotoAsync()
    {
        try
        {
            var choice = await DisplayActionSheetAsync("Profile picture", "Cancel", null, "Take photo", "Choose from library", "Remove photo");
            if (choice is null or "Cancel") return;
            if (choice == "Remove photo") await _me.ClearAvatarAsync();
            else
            {
                var file = choice == "Take photo" ? await MediaPicker.Default.CapturePhotoAsync() : await MediaPicker.Default.PickPhotoAsync();
                if (file is null) return;
                await using var original = await file.OpenReadAsync();
                using var buffer = new MemoryStream();
                await original.CopyToAsync(buffer);
                if (buffer.Length > 20_000_000)
                {
                    _status.Text = "Choose an image smaller than 20 MB.";
                    return;
                }
                await Navigation.PushModalAsync(new AvatarCropPage(buffer.ToArray(), async (cropped, name) =>
                {
                    await _me.UploadAvatarAsync(cropped, name, "image/jpeg");
                    _status.Text = "Profile picture updated.";
                }));
                await LoadAsync();
                return;
            }
            _status.Text = "Profile picture updated.";
            await LoadAsync();
        }
        catch (PermissionException) { _status.Text = "Allow camera or photo-library access to change your picture."; }
        catch (Exception ex) { _status.Text = ex is FamilyApiException ? UserErrorMessage.From(ex) : "Could not update your profile picture."; }
    }

    private async Task ConnectGoogleCalendarAsync()
    {
        try
        {
            var result = await _me.GetGoogleCalendarAuthUrlAsync();
            await Launcher.OpenAsync(result.Url);
            _status.Text = "Finish authorization in your browser, then return here and pull down to refresh.";
        }
        catch (Exception ex) { _status.Text = ex is FamilyApiException ? UserErrorMessage.From(ex) : "Could not open Google authorization."; }
    }

    private async Task SyncGoogleCalendarAsync()
    {
        if (_busy) return;
        _busy = true;
        _googleSync.IsEnabled = false;
        try
        {
            var result = await _me.SyncGoogleCalendarAsync();
            _status.Text = $"Google Calendar sync complete. {result.Changed} event(s) updated.";
            _busy = false;
            await LoadAsync();
        }
        catch (Exception ex) { _status.Text = ex is FamilyApiException ? UserErrorMessage.From(ex) : "Google Calendar sync failed."; }
        finally { _busy = false; _googleSync.IsEnabled = true; }
    }

    private async Task DisconnectGoogleCalendarAsync()
    {
        if (_busy) return;
        var confirm = await DisplayAlertAsync("Disconnect Google Calendar", "Stop syncing this Google account with FamilyOS?", "Disconnect", "Cancel");
        if (!confirm) return;
        _busy = true;
        _googleDisconnect.IsEnabled = false;
        try
        {
            await _me.DisconnectGoogleCalendarAsync();
            _status.Text = "Google Calendar disconnected.";
            _busy = false;
            await LoadAsync();
        }
        catch (Exception ex) { _status.Text = ex is FamilyApiException ? UserErrorMessage.From(ex) : "Could not disconnect Google Calendar."; }
        finally { _busy = false; _googleDisconnect.IsEnabled = true; }
    }

    private async Task SendTestNotificationAsync()
    {
        if (_busy) return;
        _busy = true;
        _sendTestNotification.IsEnabled = false;
        _status.Text = "Sending test notification…";
        try
        {
            var result = await _notifications.SendTestNotificationAsync();
            _status.Text = result.Sent
                ? "Test notification sent. Check your notification shade."
                : "FamilyOS did not confirm the test notification.";
        }
        catch (FamilyApiException ex)
        {
            _status.Text = UserErrorMessage.From(ex);
        }
        catch (HttpRequestException)
        {
            _status.Text = "FamilyOS could not be reached. Check your connection.";
        }
        catch (Exception)
        {
            _status.Text = "Could not send the test notification. Try again.";
        }
        finally
        {
            _busy = false;
            _sendTestNotification.IsEnabled = true;
        }
    }

    private async Task ResetFamilyAsync()
    {
#if !DEBUG
        _status.Text = "Family data reset is available only in debug builds.";
        return;
#else
        if (!_resetFamily.IsVisible || _busy) return;
        var typed = await DisplayPromptAsync(
            "Reset family data",
            "This permanently deletes household locations, history, tasks, messages, calendar data, invitations and other family records. All sign-in accounts are preserved.\n\nType RESET FAMILY exactly to continue.",
            "Continue", "Cancel", "RESET FAMILY");
        if (!string.Equals(typed, "RESET FAMILY", StringComparison.Ordinal)) return;

        var confirmed = await DisplayAlertAsync(
            "Permanently erase household?",
            "There is no undo. Your account will return to household setup after the reset.",
            "Erase family data", "Keep my family");
        if (!confirmed) return;

        _busy = true;
        _resetFamily.IsEnabled = false;
        _status.Text = "Resetting family data…";
        try
        {
            await _family.ResetFamilyAsync("RESET FAMILY");
            await DisplayAlertAsync("Family data reset", "Your sign-in is preserved. You can now create a new household or join one.", "Continue");
            await Shell.Current.GoToAsync(nameof(OnboardingPage));
        }
        catch (FamilyApiException ex)
        {
            _status.Text = UserErrorMessage.From(ex);
        }
        catch (Exception)
        {
            _status.Text = "Family data could not be reset. Check your connection and try again.";
        }
        finally
        {
            _busy = false;
            _resetFamily.IsEnabled = true;
        }
#endif
    }

    private async Task SaveStarValueAsync()
    {
        if (_busy) return;
        if (!decimal.TryParse(_starValue.Text, System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out var value) || value <= 0m || value > 1m)
        {
            _status.Text = "Enter a Star value greater than $0 and no more than $1 (for example, 0.01).";
            return;
        }

        _busy = true;
        _saveStarValue.IsEnabled = false;
        try
        {
            var family = await _family.GetFamilyAsync();
            await _family.UpdateHouseholdAsync(family.Name, family.TimeZone, family.Currency, value);
            _starValue.Text = value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
            _status.Text = $"Star value saved: 1 Star = {value:C}.";
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not save the Star conversion rate. Try again."; }
        finally { _busy = false; _saveStarValue.IsEnabled = true; }
    }

    private async Task SaveAsync()
    {
        if (_busy) return;
        var start = (int)(_start.Time ?? TimeSpan.Zero).TotalMinutes;
        var end = (int)(_end.Time ?? TimeSpan.Zero).TotalMinutes;
        if (!QuietHoursSettingsPolicy.TryValidate(_enabled.IsToggled, start, end, out var validationError))
        {
            _status.Text = validationError;
            return;
        }
        _busy = true;
        _save.IsEnabled = false;
        try
        {
            var saved = await _me.SetQuietHoursAsync(_enabled.IsToggled, start, end);
            _enabled.IsToggled = saved.Enabled;
            _start.Time = TimeSpan.FromMinutes(saved.StartMinutes ?? 1320);
            _end.Time = TimeSpan.FromMinutes(saved.EndMinutes ?? 420);
            _status.Text = "Quiet hours saved.";
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch (Exception) { _status.Text = "Could not save quiet hours. Try again."; }
        finally { _busy = false; _save.IsEnabled = true; }
    }

}
