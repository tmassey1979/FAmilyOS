using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

/// <summary>
/// Manages separate device permission and household-sharing consent. Each
/// shared location requires a user-initiated foreground fix and explicit upload.
/// </summary>
public sealed class LocationPage : ContentPage
{
    private readonly DeviceLocationService _location;
    private readonly FamilyApiClient _api;
    private readonly Label _sharingStatus;
    private readonly Label _familyStatus;
    private readonly VerticalStackLayout _viewerControls;
    private readonly Label _viewerStatus;
    private bool _sharingEnabled;
    private bool _hasViewerGrant;
    private bool _historyEnabled;
    private bool _batterySharingEnabled;
    private readonly Switch _batterySwitch;
    private readonly Label _batteryStatus;
    private readonly Label _trackingStatus;
    private readonly Button _startTracking;
    private readonly Button _stopTracking;
    private readonly Switch _historySwitch;
    private readonly Label _historyStatus;
    private readonly Button _clearHistory;
    private bool _loadingHistorySwitch;
    private bool _loadingBatterySwitch;
    private readonly Label _consentStatus;
    private readonly Label _fixStatus;
    private readonly Button _enable;
    private readonly Button _update;
    private readonly Button _disable;
    private readonly Switch _sharingSwitch = new() { HorizontalOptions = LayoutOptions.End };
    private bool _loadingSharingSwitch;
    private readonly Button _shareNow;
    private readonly Button _refreshFamily;
    private Location? _lastLocation;
    private bool _busy;
    private bool _loadingViewerSwitches;
    private readonly HashSet<Guid> _updatingViewerGrants = new();

    public LocationPage(DeviceLocationService location, FamilyApiClient api)
    {
        _location = location;
        _api = api;
        Title = "Location";

        var heading = new Label
        {
            Text = "Your location",
            FontSize = 26,
            FontAttributes = FontAttributes.Bold
        };
        heading.SetDynamicResource(VisualElement.StyleProperty, "TextDisplay");

        var explanation = new Label
        {
            Text = "Location access is optional. FamilyOS only checks your location when you ask. Household sharing is a separate opt-in, and coordinates are sent only when you explicitly tap Share this location. Continuous tracking is available only after you explicitly start it; Android keeps a visible foreground-service notification while it runs.",
            FontSize = 14,
            LineBreakMode = LineBreakMode.WordWrap
        };
        explanation.SetDynamicResource(VisualElement.StyleProperty, "TextBody");

        _consentStatus = new Label { FontSize = 13 };
        _consentStatus.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _fixStatus = new Label
        {
            Text = "No location has been requested.",
            FontSize = 14,
            LineBreakMode = LineBreakMode.WordWrap
        };
        _fixStatus.SetDynamicResource(VisualElement.StyleProperty, "TextBody");

        _enable = new Button { Text = "Enable location on this device" };
        _enable.Clicked += async (_, _) => await EnableAsync();
        _update = new Button { Text = "Get my current location", IsEnabled = false };
        _update.Clicked += async (_, _) => await UpdateAsync();
        _disable = new Button { Text = "Turn off device location access", IsEnabled = false };
        _disable.Clicked += async (_, _) => await DisableAsync();

        _sharingStatus = new Label { FontSize = 13 };
        _sharingStatus.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _sharingSwitch.Toggled += async (_, e) =>
        {
            if (!_loadingSharingSwitch) await SetSharingAsync(e.Value);
        };
        _shareNow = new Button { Text = "Share this location with my household", IsEnabled = false };
        _trackingStatus = new Label { Text = "Continuous tracking is off.", FontSize = 13, LineBreakMode = LineBreakMode.WordWrap };
        _trackingStatus.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
        _startTracking = new Button { Text = "Start continuous location sharing", IsEnabled = false };
        _startTracking.Clicked += async (_, _) => await StartTrackingAsync();
        _stopTracking = new Button { Text = "Stop continuous location sharing", IsEnabled = false };
        _stopTracking.Clicked += (_, _) => StopTracking();
        _historySwitch = new Switch { IsToggled = false, HorizontalOptions = LayoutOptions.Start };
        _batterySwitch = new Switch { IsToggled = false, HorizontalOptions = LayoutOptions.Start };
        _batterySwitch.Toggled += async (_, e) => { if (!_loadingBatterySwitch) await SetBatterySharingAsync(e.Value); };
        _batteryStatus = new Label { Text = "Battery sharing is off. Battery details are not uploaded.", FontSize = 12, LineBreakMode = LineBreakMode.WordWrap };
        _batteryStatus.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _historySwitch.Toggled += async (_, e) =>
        {
            if (!_loadingHistorySwitch) await SetHistoryEnabledAsync(e.Value);
        };
        _historyStatus = new Label { Text = "Location history is off. When enabled, uploaded points are retained for up to 30 days.", FontSize = 12, LineBreakMode = LineBreakMode.WordWrap };
        _historyStatus.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _clearHistory = new Button { Text = "Delete my saved location history", FontSize = 12 };
        _clearHistory.Clicked += async (_, _) => await ClearHistoryAsync();
        _shareNow.Clicked += async (_, _) => await ShareCurrentLocationAsync();
        _viewerStatus = new Label { Text = "Choose exactly who can view your shared location.", FontSize = 13, LineBreakMode = LineBreakMode.WordWrap };
        _viewerStatus.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
        _viewerControls = new VerticalStackLayout { Spacing = 8 };
        _familyStatus = new Label { Text = "Household locations have not been loaded.", FontSize = 13, LineBreakMode = LineBreakMode.WordWrap };
        _familyStatus.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
        _refreshFamily = new Button { Text = "Refresh household locations", IsEnabled = true };
        _refreshFamily.Clicked += async (_, _) => await RefreshFamilyLocationsAsync();

        var privacy = new Label
        {
            Text = "Privacy: device permission and household sharing are separate choices. You choose each household member who can view your location. New members get no access automatically. Stopping sharing immediately removes saved coordinates and all viewer grants.",
            FontSize = 12,
            LineBreakMode = LineBreakMode.WordWrap
        };
        privacy.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");

        var deviceActions = new HorizontalStackLayout
        {
            Spacing = 8,
            Children = { _update, _disable }
        };

        var historyRow = new HorizontalStackLayout
        {
            Spacing = 12,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = "Save location history", VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.FillAndExpand },
                _historySwitch
            }
        };
        var batteryRow = new HorizontalStackLayout
        {
            Spacing = 12,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = "Share battery status", VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.FillAndExpand },
                _batterySwitch
            }
        };

        var deviceCard = BuildSection(
            "Device location",
            "Controls whether this device can provide a location fix.",
            false,
            _consentStatus, _enable, deviceActions, _fixStatus);

        var sharingCard = BuildSection(
            "Household sharing",
            "Choose who can see your shared location. Sharing does not start tracking.",
            true,
            _sharingStatus,
            new HorizontalStackLayout
            {
                Spacing = 12,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label { Text = "Allow household location sharing", VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.FillAndExpand },
                    _sharingSwitch
                }
            },
            _viewerStatus, _viewerControls, _shareNow);

        var trackingCard = BuildSection(
            "Live tracking",
            "Updates your location while the Android tracking service is running.",
            false,
            _trackingStatus, _startTracking, _stopTracking);

        var privacyCard = BuildSection(
            "History & battery",
            "Optional details. These settings are separate from live location access.",
            false,
            historyRow, _historyStatus, _clearHistory, batteryRow, _batteryStatus);

        var householdCard = BuildSection(
            "Household locations",
            "Recent locations shared with you by other members.",
            false,
            _familyStatus, _refreshFamily);

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(16, 12),
                Spacing = 12,
                Children =
                {
                    heading,
                    explanation,
                    deviceCard,
                    sharingCard,
                    trackingCard,
                    privacyCard,
                    householdCard,
                    privacy
                }
            }
        };

        RefreshState();
    }

    private static Border BuildSection(string title, string description, bool expanded, params View[] content)
    {
        var toggle = new Button
        {
            Text = $"{title}  {(expanded ? "−" : "+")}",
            FontSize = 16,
            FontAttributes = FontAttributes.Bold,
            HorizontalOptions = LayoutOptions.Fill,
            Padding = new Thickness(8, 6)
        };
        toggle.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");

        var caption = new Label
        {
            Text = description,
            FontSize = 12,
            LineBreakMode = LineBreakMode.WordWrap
        };
        caption.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");

        var body = new VerticalStackLayout { Spacing = 9, IsVisible = expanded };
        body.Children.Add(caption);
        foreach (var view in content)
            body.Children.Add(view);

        toggle.Clicked += (_, _) =>
        {
            body.IsVisible = !body.IsVisible;
            toggle.Text = $"{title}  {(body.IsVisible ? "−" : "+")}";
        };

        var stack = new VerticalStackLayout { Spacing = 8, Children = { toggle, body } };
        var card = new Border
        {
            Padding = new Thickness(12),
            Content = stack
        };
        card.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return card;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        RefreshState();
        await LoadSharingStateAsync();
    }

    private void RefreshState()
    {
        var enabled = _location.IsEnabled;
        _consentStatus.Text = enabled
            ? "Device location access is enabled by your choice."
            : "Device location access is off.";
        _enable.IsVisible = !enabled;
        _update.IsEnabled = enabled && !_busy;
        _disable.IsEnabled = enabled && !_busy;
        _sharingSwitch.IsEnabled = !_busy;
        _loadingSharingSwitch = true;
        _sharingSwitch.IsToggled = _sharingEnabled;
        _loadingSharingSwitch = false;
        _shareNow.IsEnabled = !_busy && enabled && _sharingEnabled && _hasViewerGrant && _lastLocation is not null;
        _startTracking.IsEnabled = !_busy && enabled && _sharingEnabled && (_hasViewerGrant || _historyEnabled);
        _batterySwitch.IsEnabled = !_busy && _sharingEnabled;
#if ANDROID
        var tracking = FamilyOS.Maui.Platforms.Android.LocationTrackingForegroundService.IsTracking;
        _trackingStatus.Text = tracking
            ? "Continuous tracking is active. Android's persistent notification lets you stop it at any time."
            : "Continuous tracking is off.";
        _stopTracking.IsEnabled = !_busy && tracking;
#else
        _trackingStatus.Text = "Continuous tracking is currently supported on Android only.";
        _stopTracking.IsEnabled = false;
#endif
    }

    private async Task LoadSharingStateAsync()
    {
        try
        {
            var consent = await _api.GetLocationConsentAsync();
            _sharingEnabled = consent.SharingEnabled;
            _sharingStatus.Text = _sharingEnabled
                ? "Household sharing is enabled. Locations are shared while continuous tracking is active or when you manually submit a reading."
                : "Household sharing is off. Your coordinates are not sent to the server.";
            await LoadViewerGrantsAsync();
            await LoadHistoryConsentAsync();
            await LoadBatteryConsentAsync();
            await RefreshFamilyLocationsAsync();
        }
        catch (Exception ex)
        {
            _sharingStatus.Text = $"Could not load household sharing settings: {ex.Message}";
        }
        RefreshState();
    }

    private async Task SetSharingAsync(bool enabled)
    {
        if (enabled && !await DisplayAlertAsync("Enable household location sharing?",
            "Only household members you explicitly allow in the access list below can see the latest location you share. This does not enable background tracking.",
            "Enable sharing", "Cancel"))
        {
            _loadingSharingSwitch = true;
            _sharingSwitch.IsToggled = _sharingEnabled;
            _loadingSharingSwitch = false;
            return;
        }
        try
        {
            if (!enabled) StopTracking();
            var result = await _api.SetLocationSharingAsync(enabled);
            _sharingEnabled = result.SharingEnabled;
            _loadingSharingSwitch = true;
            _sharingSwitch.IsToggled = _sharingEnabled;
            _loadingSharingSwitch = false;
            if (!enabled) _lastLocation = null;
            _sharingStatus.Text = enabled
                ? "Household sharing is on. Only people you explicitly allow can see a reading, and nothing is sent until you start tracking or manually share a reading."
                : "Household sharing is off. Your saved coordinates have been removed.";
            RefreshState();
            await LoadViewerGrantsAsync();
            await LoadHistoryConsentAsync();
            await LoadBatteryConsentAsync();
            await RefreshFamilyLocationsAsync();
        }
        catch (Exception ex)
        {
            _loadingSharingSwitch = true;
            _sharingSwitch.IsToggled = _sharingEnabled;
            _loadingSharingSwitch = false;
            _sharingStatus.Text = $"Could not update household sharing: {ex.Message}";
            RefreshState();
        }
    }

    private async Task LoadBatteryConsentAsync()
    {
        try
        {
            var consent = await _api.GetBatteryConsentAsync();
            _batterySharingEnabled = consent.BatterySharingEnabled;
            _loadingBatterySwitch = true;
            _batterySwitch.IsToggled = _batterySharingEnabled;
            _loadingBatterySwitch = false;
            _batterySwitch.IsEnabled = _sharingEnabled && !_busy;
            var status = await _api.GetFamilyBatteryAsync();
            var ownStatus = _batterySharingEnabled
                ? "Your battery sharing is on."
                : "Your battery sharing is off; your battery details are not uploaded.";
            var familyStatus = status.Count == 0
                ? "No household members with an active viewer grant have a recent battery update."
                : string.Join("\\n", status.Select(x =>
                    $"{x.DisplayName}: {(x.BatteryPercent.HasValue ? $"{x.BatteryPercent.Value}%" : "unknown")}{(x.IsCharging == true ? " · charging" : "")} · {x.UpdatedAtUtc?.ToLocalTime():g}"));
            _batteryStatus.Text = ownStatus + "\\n" + familyStatus;
        }
        catch (Exception ex)
        {
            _batteryStatus.Text = $"Could not load battery sharing settings: {ex.Message}";
        }
    }

    private async Task SetBatterySharingAsync(bool enabled)
    {
        if (enabled && !_sharingEnabled)
        {
            _loadingBatterySwitch = true;
            _batterySwitch.IsToggled = false;
            _loadingBatterySwitch = false;
            _batteryStatus.Text = "Enable household sharing before enabling battery status sharing.";
            return;
        }
        if (!await DisplayAlertAsync(enabled ? "Share battery status?" : "Stop sharing battery status?",
            enabled
                ? "FamilyOS will upload your battery percentage and charging state while continuous location tracking is active. Only household members you have explicitly allowed to view your location can see it. No additional Android permission is needed."
                : "FamilyOS will stop uploading battery status and immediately remove your saved battery details.",
            enabled ? "Enable battery sharing" : "Stop sharing", "Cancel"))
        {
            _loadingBatterySwitch = true;
            _batterySwitch.IsToggled = !enabled;
            _loadingBatterySwitch = false;
            return;
        }
        try
        {
            var result = await _api.SetBatterySharingAsync(enabled);
            _batterySharingEnabled = result.BatterySharingEnabled;
            _loadingBatterySwitch = true;
            _batterySwitch.IsToggled = _batterySharingEnabled;
            _loadingBatterySwitch = false;
            _batteryStatus.Text = enabled
                ? "Battery sharing is on. Status updates while continuous tracking is active."
                : "Battery sharing is off and saved battery details have been removed.";
        }
        catch (Exception ex)
        {
            _loadingBatterySwitch = true;
            _batterySwitch.IsToggled = !enabled;
            _loadingBatterySwitch = false;
            _batteryStatus.Text = $"Could not update battery sharing: {ex.Message}";
        }
    }

    private async Task LoadHistoryConsentAsync()
    {
        _loadingHistorySwitch = true;
        try
        {
            var result = await _api.GetLocationHistoryConsentAsync();
            _historyEnabled = result.HistoryEnabled;
            _historySwitch.IsToggled = result.HistoryEnabled;
            _historyStatus.Text = result.HistoryEnabled
                ? "Location history is on. Uploaded points are visible only to people you allowed and are automatically deleted after 30 days."
                : "Location history is off. No route history is being stored.";
        }
        catch (Exception ex)
        {
            _historyEnabled = false;
            _historyStatus.Text = $"Could not load history settings: {ex.Message}";
        }
        finally
        {
            _loadingHistorySwitch = false;
            _historySwitch.IsEnabled = _sharingEnabled && !_busy;
            _clearHistory.IsEnabled = _sharingEnabled && !_busy;
        }
    }

    private async Task SetHistoryEnabledAsync(bool enabled)
    {
        if (enabled && !_sharingEnabled)
        {
            _loadingHistorySwitch = true;
            _historySwitch.IsToggled = false;
            _loadingHistorySwitch = false;
            _historyStatus.Text = "Enable household sharing before turning on location history.";
            return;
        }
        var accepted = await DisplayAlertAsync(
            enabled ? "Enable location history?" : "Turn off and delete location history?",
            enabled
                ? "FamilyOS will save future uploaded location points for up to 30 days. Only household members you explicitly allow can view them. You can delete them at any time."
                : "This immediately deletes your stored location history and stops recording future points.",
            enabled ? "Enable history" : "Turn off and delete", "Cancel");
        if (!accepted)
        {
            _loadingHistorySwitch = true;
            _historySwitch.IsToggled = !enabled;
            _loadingHistorySwitch = false;
            return;
        }
        try
        {
            var result = await _api.SetLocationHistoryConsentAsync(enabled);
            _loadingHistorySwitch = true;
            _historyEnabled = result.HistoryEnabled;
            _historySwitch.IsToggled = result.HistoryEnabled;
            _loadingHistorySwitch = false;
            _historyStatus.Text = result.HistoryEnabled
                ? "Location history is on. Uploaded points are retained for up to 30 days."
                : "Location history is off and stored points have been deleted.";
            RefreshState();
        }
        catch (Exception ex)
        {
            _loadingHistorySwitch = true;
            _historySwitch.IsToggled = !enabled;
            _historyEnabled = !enabled;
            _loadingHistorySwitch = false;
            _historyStatus.Text = $"Could not update history settings: {ex.Message}";
            RefreshState();
        }
    }

    private async Task ClearHistoryAsync()
    {
        if (!await DisplayAlertAsync("Delete location history?",
            "Permanently delete all location history currently stored for your account? This does not turn off future history recording.",
            "Delete history", "Cancel")) return;
        try
        {
            await _api.ClearLocationHistoryAsync();
            _historyStatus.Text = _historySwitch.IsToggled
                ? "Saved history deleted. New points will be recorded while history remains enabled."
                : "Saved location history deleted.";
        }
        catch (Exception ex)
        {
            _historyStatus.Text = $"Could not delete location history: {ex.Message}";
        }
    }

    private async Task<bool> LoadViewerGrantsAsync()
    {
        _viewerControls.Children.Clear();
        if (!_sharingEnabled)
        {
            _hasViewerGrant = false;
            _viewerStatus.Text = "Enable household sharing before choosing who can see your location.";
            RefreshState();
            return true;
        }

        try
        {
            var viewers = await _api.GetLocationViewersAsync();
            _viewerControls.Children.Clear();
            _hasViewerGrant = viewers.Any(x => x.CanView);
            if (viewers.Count == 0)
            {
                _viewerStatus.Text = "There are no other active household members to share with.";
                RefreshState();
                return true;
            }

            _viewerStatus.Text = "Choose who can see your location. Each switch shows the saved access state.";
            RefreshState();
            foreach (var viewer in viewers)
            {
                var row = new HorizontalStackLayout
                {
                    Spacing = 12,
                    VerticalOptions = LayoutOptions.Center
                };
                var name = new Label
                {
                    Text = viewer.DisplayName,
                    VerticalOptions = LayoutOptions.Center,
                    HorizontalOptions = LayoutOptions.FillAndExpand
                };
                name.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
                var state = new Label
                {
                    Text = viewer.CanView ? "Allowed" : "Not allowed",
                    FontSize = 12,
                    VerticalOptions = LayoutOptions.Center
                };
                state.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
                var accessSwitch = new Switch
                {
                    IsToggled = viewer.CanView,
                    IsEnabled = true,
                    HorizontalOptions = LayoutOptions.End,
                    VerticalOptions = LayoutOptions.Center
                };
                accessSwitch.Toggled += async (_, e) =>
                {
                    if (_loadingViewerSwitches) return;
                    state.Text = "Saving…";
                    await ChangeViewerGrantAsync(viewer.MemberId, e.Value, viewer.DisplayName, accessSwitch, state);
                };
                row.Children.Add(name);
                row.Children.Add(state);
                row.Children.Add(accessSwitch);
                _viewerControls.Children.Add(row);
            }
            return true;
        }
        catch (Exception ex)
        {
            _hasViewerGrant = false;
            _viewerStatus.Text = $"Could not load location access list: {ex.Message}";
            RefreshState();
            return false;
        }
    }

    private async Task ChangeViewerGrantAsync(
        Guid viewerMemberId, bool enabled, string displayName, Switch accessSwitch, Label state)
    {
        if (!_updatingViewerGrants.Add(viewerMemberId)) return;
        var previousValue = !enabled;
        var stateVerified = false;
        accessSwitch.IsEnabled = false;
        _viewerStatus.Text = $"Saving location access for {displayName}…";

        try
        {
            await _api.SetLocationViewerAsync(viewerMemberId, enabled);

            // Re-read the persisted server state before presenting the change as saved.
            var viewers = await _api.GetLocationViewersAsync();
            var savedViewer = viewers.FirstOrDefault(x => x.MemberId == viewerMemberId);
            if (savedViewer is null)
                throw new InvalidOperationException("The server did not return this household member in the location access list.");

            stateVerified = true;
            _loadingViewerSwitches = true;
            accessSwitch.IsToggled = savedViewer.CanView;
            _loadingViewerSwitches = false;
            state.Text = savedViewer.CanView ? "Allowed" : "Not allowed";
            _hasViewerGrant = viewers.Any(x => x.CanView);
            RefreshState();

            await LoadHistoryConsentAsync();
            await RefreshFamilyLocationsAsync();
            _viewerStatus.Text = savedViewer.CanView
                ? $"{displayName} is allowed to see the locations you share."
                : $"{displayName} can no longer see your location.";
        }
        catch (Exception ex)
        {
            // The write may have succeeded even if the confirmation read failed.
            // Reconcile from the server rather than assuming the requested value.
            try
            {
                var viewers = await _api.GetLocationViewersAsync();
                var currentViewer = viewers.FirstOrDefault(x => x.MemberId == viewerMemberId);
                if (currentViewer is not null)
                {
                    stateVerified = true;
                    _loadingViewerSwitches = true;
                    accessSwitch.IsToggled = currentViewer.CanView;
                    _loadingViewerSwitches = false;
                    state.Text = currentViewer.CanView ? "Allowed" : "Not allowed";
                    _hasViewerGrant = viewers.Any(x => x.CanView);
                    accessSwitch.IsEnabled = true;
                    RefreshState();
                    _viewerStatus.Text = $"Server state confirmed: {displayName} is {(currentViewer.CanView ? "allowed" : "not allowed")} to view your location. The original operation reported: {ex.Message}";
                    return;
                }
            }
            catch
            {
                // Keep the control disabled below when persisted state cannot be verified.
            }

            _loadingViewerSwitches = true;
            accessSwitch.IsToggled = previousValue;
            _loadingViewerSwitches = false;
            state.Text = "State not verified";
            accessSwitch.IsEnabled = false;
            _viewerStatus.Text = $"Could not verify the saved access for {displayName}. This control is disabled until the access list can be reloaded. {ex.Message}";
        }
        finally
        {
            _updatingViewerGrants.Remove(viewerMemberId);
            accessSwitch.IsEnabled = stateVerified;
        }
    }

    private async Task ShareCurrentLocationAsync()
    {
        if (!_sharingEnabled || !_hasViewerGrant || _lastLocation is null) return;
        if (!_lastLocation.Accuracy.HasValue)
        {
            _fixStatus.Text = "Android did not provide an accuracy estimate. Get another fix before sharing.";
            return;
        }
        try
        {
            await _api.ShareLocationAsync(
                _lastLocation.Latitude,
                _lastLocation.Longitude,
                _lastLocation.Accuracy.Value,
                _lastLocation.Timestamp.UtcDateTime);
            _fixStatus.Text = "Your current location was shared with the household members you explicitly allowed.";
            await RefreshFamilyLocationsAsync();
        }
        catch (Exception ex)
        {
            _fixStatus.Text = $"Could not share this location: {ex.Message}";
        }
    }

    private async Task RefreshFamilyLocationsAsync()
    {
        try
        {
            var locations = await _api.GetFamilyLocationsAsync();
            _familyStatus.Text = locations.Count == 0
                ? "No household members have shared a recent location."
                : string.Join("\n", locations.Select(x =>
                    $"{x.DisplayName}: {x.Latitude:F5}, {x.Longitude:F5} · {x.UpdatedAtUtc?.ToLocalTime():g}"));
        }
        catch (Exception ex)
        {
            _familyStatus.Text = $"Could not load household locations: {ex.Message}";
        }
    }

    private async Task EnableAsync()
    {
        if (_busy) return;
        SetBusy(true);
        try
        {
            var enabled = await _location.EnableAsync();
            if (!enabled)
            {
                _fixStatus.Text = "Android did not grant location permission. You can enable it later in Android app settings.";
                return;
            }
            _fixStatus.Text = "Location is enabled on this device. Nothing is being shared. Choose Get my current location when you want a one-time reading.";
        }
        catch (Exception ex)
        {
            _fixStatus.Text = $"Could not enable location: {ex.Message}";
        }
        finally { SetBusy(false); }
    }

    private async Task UpdateAsync()
    {
        if (_busy || !_location.IsEnabled) return;
        SetBusy(true);
        _fixStatus.Text = "Checking location permission and getting a fix…";
        try
        {
            if (!await _location.EnableAsync())
            {
                _fixStatus.Text = "Location permission was not granted. You can still use FamilyOS without location access.";
                return;
            }
            _lastLocation = await _location.GetCurrentLocationAsync();
            if (_lastLocation is null)
            {
                _fixStatus.Text = "Android could not determine your location. Check that device location services are on and try again.";
                return;
            }

            var accuracy = _lastLocation.Accuracy.HasValue
                ? $"±{_lastLocation.Accuracy.Value:0} m"
                : "accuracy unavailable";
            _fixStatus.Text =
                $"Latitude: {_lastLocation.Latitude:F6}\n" +
                $"Longitude: {_lastLocation.Longitude:F6}\n" +
                $"Accuracy: {accuracy}\n" +
                $"Recorded: {_lastLocation.Timestamp.ToLocalTime():g}";
        }
        catch (FeatureNotEnabledException)
        {
            _fixStatus.Text = "Device location services are turned off. Turn them on in Android settings and try again.";
        }
        catch (PermissionException)
        {
            _fixStatus.Text = "Location permission is no longer available. Turn it on in Android app settings.";
        }
        catch (Exception ex)
        {
            _fixStatus.Text = $"Could not get a location fix: {ex.Message}";
        }
        finally { SetBusy(false); }
        RefreshState();
    }

    private async Task DisableAsync()
    {
        if (_busy) return;
        if (!await DisplayAlertAsync("Turn off location access?",
            "FamilyOS will stop requesting your device location. Android permission can also be revoked in app settings.",
            "Turn off", "Cancel")) return;

        StopTracking();
        _location.Disable();
        _lastLocation = null;
        if (_sharingEnabled)
        {
            try
            {
                await _api.SetLocationSharingAsync(false);
                _sharingEnabled = false;
                _sharingStatus.Text = "Household sharing is off and saved coordinates have been removed.";
                await LoadViewerGrantsAsync();
            }
            catch (Exception ex)
            {
                _sharingStatus.Text = $"Device location is off, but server sharing could not be revoked. Reconnect and tap Stop household sharing. {ex.Message}";
            }
        }
        _fixStatus.Text = "Device location access is off. No new location readings can be requested from this screen.";
        RefreshState();
    }

    private async Task StartTrackingAsync()
    {
        if (!_location.IsEnabled || !_sharingEnabled || (!_hasViewerGrant && !_historyEnabled))
            return;
        if (!await DisplayAlertAsync("Start continuous location sharing?",
            _hasViewerGrant
                ? "FamilyOS will update your location about once a minute while this Android foreground service is running. A persistent notification will remain visible, and you can stop tracking at any time. Your location is visible only to household members you explicitly allowed."
                : "FamilyOS will record your location history about once a minute while this Android foreground service is running. No household member can see your location unless you separately grant access. A persistent notification will remain visible, and you can stop tracking at any time.",
            "Start tracking", "Cancel")) return;

#if ANDROID
        try
        {
            if (!await _location.EnableAsync())
            {
                _trackingStatus.Text = "Location permission is required to start tracking. No location is being collected.";
                return;
            }
            if (OperatingSystem.IsAndroidVersionAtLeast(33))
            {
                var notificationPermission = await Permissions.RequestAsync<Permissions.PostNotifications>();
                if (notificationPermission != PermissionStatus.Granted)
                {
                    _trackingStatus.Text = "Notification permission is required so tracking remains visible. Enable notifications in Android settings and try again.";
                    return;
                }
            }
            FamilyOS.Maui.Platforms.Android.LocationTrackingController.Start();
            _trackingStatus.Text = "Starting continuous tracking…";
            RefreshState();
        }
        catch (Exception ex)
        {
            _trackingStatus.Text = $"Could not start location tracking: {ex.Message}";
        }
#else
        _trackingStatus.Text = "Continuous tracking is currently supported on Android only.";
#endif
    }

    private void StopTracking()
    {
#if ANDROID
        try
        {
            FamilyOS.Maui.Platforms.Android.LocationTrackingController.Stop();
            _trackingStatus.Text = "Tracking stopped. No further updates should be sent.";
            RefreshState();
        }
        catch (Exception ex)
        {
            _trackingStatus.Text = $"Could not stop location tracking: {ex.Message}";
        }
#else
        _trackingStatus.Text = "Continuous tracking is currently supported on Android only.";
#endif
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _enable.IsEnabled = !busy;
        RefreshState();
    }
}
