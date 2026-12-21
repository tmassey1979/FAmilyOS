using System.Globalization;
using System.Text.Json;
using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

/// <summary>
/// Full-screen household map with explicit location sharing controls.
/// Sharing is opt-in; coordinates only leave the device when the user shares.
/// OpenStreetMap basemap; labeled place markers; no API key.
/// </summary>
public sealed class FamilyMapPage : ContentPage, IQueryAttributable
{
    private readonly FamilyApiClient _api;
    private readonly DeviceLocationService _deviceLocation;
    private Location? _ownLocation;
    private DateTimeOffset _ownLocationReadAtUtc;
    private readonly WebView _map = new()
    {
        HorizontalOptions = LayoutOptions.Fill,
        VerticalOptions = LayoutOptions.Fill
    };
    private readonly Label _status = new()
    {
        FontSize = 12,
        LineBreakMode = LineBreakMode.WordWrap,
        HorizontalTextAlignment = TextAlignment.Center
    };
    private readonly Button _locate = new() { Text = "\u2316", FontSize = 20, WidthRequest = 48, HeightRequest = 48 };
    private readonly Button _refresh = new() { Text = "\u21BB", FontSize = 20, WidthRequest = 48, HeightRequest = 48 };
    private readonly Picker _historyMember = new()
    {
        Title = "Member",
        ItemDisplayBinding = new Binding(nameof(FamilyMemberDto.DisplayName)),
        FontSize = 13
    };
    private readonly Button _showHistory = new() { Text = "24h", FontSize = 13, IsEnabled = false };
    private readonly Button _showTrips = new() { Text = "30d trips", FontSize = 13, IsEnabled = false };
    private readonly Label _historyStatus = new() { FontSize = 11, LineBreakMode = LineBreakMode.WordWrap, IsVisible = false };
    private FamilyDto? _family;
    private List<FamilyLocationDto> _currentLocations = [];
    private List<LocationHistoryPointDto> _visibleHistory = [];
    private bool _historyViewActive;
    private Guid? _historyTargetMemberId;
    private bool _loading;
    private bool _isVisible;
    private bool _timerStarted;
    private bool _autoLocated;
    private Guid? _requestedMemberId;
    private bool _sharingEnabled;
    private bool _loadingShareToggle;
    private bool _savingShareToggle;
    private readonly Switch _shareToggle = new() { HorizontalOptions = LayoutOptions.Start };
    private readonly Label _shareLabel = new() { FontSize = 13, VerticalOptions = LayoutOptions.Center };
    private readonly Button _shareNow = new() { Text = "Share now", FontSize = 13 };
    private readonly Button _placesBtn = new() { Text = "Places", FontSize = 13 };
    private readonly Button _locationSettings = new() { Text = "Settings", FontSize = 13 };

    public FamilyMapPage(FamilyApiClient api, DeviceLocationService deviceLocation)
    {
        _api = api;
        _deviceLocation = deviceLocation;
        Title = "Map";

        _status.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        _status.Text = "Finding your location\u2026";

        foreach (var fab in new[] { _locate, _refresh })
        {
            fab.BackgroundColor = Color.FromArgb("#121A2B");
            fab.TextColor = Color.FromArgb("#22D3EE");
            fab.CornerRadius = 14;
            fab.BorderColor = Color.FromArgb("#22D3EE");
            fab.BorderWidth = 1.5;
            fab.Padding = 0;
            fab.FontAttributes = FontAttributes.Bold;
        }

        _showHistory.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _showTrips.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _shareNow.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        _placesBtn.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _locationSettings.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _shareLabel.Text = "Sharing: \u2026";

        _locate.Clicked += async (_, _) => await EnsureOwnLocationAsync(forcePrompt: true);
        _refresh.Clicked += async (_, _) => await RefreshAsync();
        _historyMember.SelectedIndexChanged += (_, _) =>
        {
            var selectedMember = _historyMember.SelectedItem as FamilyMemberDto;
            _showHistory.IsEnabled = selectedMember is not null;
            _showTrips.IsEnabled = selectedMember is not null;

            if (_historyViewActive && selectedMember?.Id != _historyTargetMemberId)
            {
                _visibleHistory = [];
                _historyViewActive = false;
                _historyTargetMemberId = null;
                _historyStatus.IsVisible = false;
                if (!_loading)
                    _ = RefreshAsync();
            }
        };
        _showHistory.Clicked += async (_, _) => await ShowHistoryAsync();
        _showTrips.Clicked += async (_, _) => await ShowTripsAsync();
        _shareToggle.Toggled += async (_, e) =>
        {
            if (!_loadingShareToggle && !_savingShareToggle)
                await SetSharingAsync(e.Value);
        };
        _shareNow.Clicked += async (_, _) => await ShareNowAsync();
        _placesBtn.Clicked += async (_, _) => await Shell.Current.GoToAsync(nameof(SavedPlacesPage));
        _locationSettings.Clicked += async (_, _) => await Shell.Current.GoToAsync(nameof(LocationPage));

        var statusChip = new Border
        {
            Padding = new Thickness(12, 8),
            StrokeThickness = 0,
            Content = _status,
            HorizontalOptions = LayoutOptions.Fill
        };
        statusChip.SetDynamicResource(Border.BackgroundColorProperty, "BgSurface");
        statusChip.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 };

        var shareBar = new Border
        {
            Padding = new Thickness(12, 8),
            StrokeThickness = 0,
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    new HorizontalStackLayout
                    {
                        Spacing = 10,
                        Children = { _shareToggle, _shareLabel }
                    },
                    new HorizontalStackLayout
                    {
                        Spacing = 8,
                        Children = { _shareNow, _placesBtn, _locationSettings }
                    }
                }
            }
        };
        shareBar.SetDynamicResource(Border.BackgroundColorProperty, "BgSurface");
        shareBar.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 };

        var topOverlay = new VerticalStackLayout
        {
            Padding = new Thickness(12, 8, 12, 0),
            Spacing = 6,
            VerticalOptions = LayoutOptions.Start,
            Children = { statusChip, shareBar }
        };

        var fabColumn = new VerticalStackLayout
        {
            Spacing = 8,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Center,
            Margin = new Thickness(0, 0, 12, 0),
            Children = { _locate, _refresh }
        };

        var bottomBar = new Border
        {
            Padding = new Thickness(12, 10),
            StrokeThickness = 0,
            Content = new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    new HorizontalStackLayout
                    {
                        Spacing = 8,
                        Children = { _historyMember, _showHistory, _showTrips }
                    },
                    _historyStatus
                }
            }
        };
        bottomBar.SetDynamicResource(Border.BackgroundColorProperty, "BgSurface");
        bottomBar.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 };

        var root = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star) } };
        root.Add(_map, 0, 0);
        root.Add(topOverlay, 0, 0);
        root.Add(fabColumn, 0, 0);
        var bottomHost = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.End,
            Padding = new Thickness(12, 0, 72, 12),
            Children = { bottomBar }
        };
        root.Add(bottomHost, 0, 0);

        Content = root;
        _map.Source = new HtmlWebViewSource { Html = BuildMapHtml([], []) };
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("memberId", out var raw) && Guid.TryParse(raw?.ToString(), out var memberId))
        {
            _requestedMemberId = memberId;
            if (_family is not null)
                _historyMember.SelectedItem = _family.Members.FirstOrDefault(x => x.Id == memberId);
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _isVisible = true;
        if (!_timerStarted)
        {
            _timerStarted = true;
            Dispatcher.StartTimer(TimeSpan.FromSeconds(30), () =>
            {
                if (!_isVisible)
                {
                    _timerStarted = false;
                    return false;
                }
                _ = RefreshAsync();
                return true;
            });
        }

        await LoadFamilyMembersAsync();
        await LoadSharingStateAsync();
        if (!_autoLocated)
        {
            _autoLocated = true;
            await EnsureOwnLocationAsync(forcePrompt: false);
        }
        await RefreshAsync();
    }

    protected override void OnDisappearing()
    {
        _isVisible = false;
        base.OnDisappearing();
    }

    private async Task LoadSharingStateAsync()
    {
        try
        {
            var consent = await _api.GetLocationConsentAsync();
            _sharingEnabled = consent.SharingEnabled;
            _loadingShareToggle = true;
            _shareToggle.IsToggled = _sharingEnabled;
            _loadingShareToggle = false;
            UpdateShareUi();
        }
        catch (Exception ex)
        {
            _shareLabel.Text = $"Sharing: unavailable ({UserErrorMessage.From(ex)})";
            _shareNow.IsEnabled = false;
        }
    }

    private void UpdateShareUi()
    {
        _shareLabel.Text = _sharingEnabled
            ? "Sharing on \u2014 household can see your pin when you share"
            : "Sharing off \u2014 only you see your location on this device";
        _shareNow.IsEnabled = _sharingEnabled && _deviceLocation.IsEnabled;
        _shareToggle.IsEnabled = true;
    }

    private async Task SetSharingAsync(bool enabled)
    {
        if (_savingShareToggle) return;
        _savingShareToggle = true;
        _shareToggle.IsEnabled = false;
        var stateConfirmed = false;
        var stateUnverified = false;

        try
        {
            if (enabled)
            {
                var ok = await DisplayAlert(
                    "Share location with household?",
                    "Only people you allow in Location settings can see coordinates you share. Nothing is sent until you tap Share now or start continuous tracking.",
                    "Turn on sharing",
                    "Cancel");
                if (!ok) return;

                if (!_deviceLocation.IsEnabled && !await _deviceLocation.EnableAsync())
                {
                    await DisplayAlert("Permission needed", "Allow location access on this device to share.", "OK");
                    return;
                }
            }
            else
            {
                var ok = await DisplayAlert(
                    "Stop sharing?",
                    "Your last shared coordinates will be removed from the household map.",
                    "Stop sharing",
                    "Cancel");
                if (!ok) return;
            }

            var result = await _api.SetLocationSharingAsync(enabled);
            _sharingEnabled = result.SharingEnabled;
            stateConfirmed = true;
            _loadingShareToggle = true;
            _shareToggle.IsToggled = _sharingEnabled;
            _loadingShareToggle = false;
            _status.Text = _sharingEnabled
                ? "Sharing is on. Tap Share now to publish your current position."
                : "Sharing is off. Your pin is only local until you turn it on again.";
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            // The server may have saved the change even if the response was lost.
            try
            {
                var current = await _api.GetLocationConsentAsync();
                _sharingEnabled = current.SharingEnabled;
                stateConfirmed = true;
                _loadingShareToggle = true;
                _shareToggle.IsToggled = _sharingEnabled;
                _loadingShareToggle = false;
                _status.Text = $"Sharing state reloaded from FamilyOS. {UserErrorMessage.From(ex)}";
            }
            catch
            {
                _status.Text = "Could not confirm whether sharing changed. Reopen Location settings when connected to verify the saved state.";
                stateUnverified = true;
            }
        }
        finally
        {
            _savingShareToggle = false;
            if (stateConfirmed)
                UpdateShareUi();
            else if (!stateUnverified)
            {
                _loadingShareToggle = true;
                _shareToggle.IsToggled = _sharingEnabled;
                _loadingShareToggle = false;
                _shareToggle.IsEnabled = true;
            }
            else
            {
                _shareToggle.IsEnabled = false;
            }
        }
    }

    private async Task ShareNowAsync()
    {
        if (!_sharingEnabled)
        {
            _status.Text = "Turn sharing on first.";
            return;
        }
        try
        {
            _shareNow.IsEnabled = false;
            if (!_deviceLocation.IsEnabled && !await _deviceLocation.EnableAsync())
            {
                _status.Text = "Location permission is required to share.";
                return;
            }

            _status.Text = "Getting your location\u2026";
            _ownLocation = await _deviceLocation.GetCurrentLocationAsync();
            _ownLocationReadAtUtc = DateTimeOffset.UtcNow;
            if (_ownLocation is null)
            {
                _status.Text = "Could not read a GPS fix.";
                return;
            }

            await _api.ShareLocationAsync(
                _ownLocation.Latitude,
                _ownLocation.Longitude,
                _ownLocation.Accuracy ?? 0,
                _ownLocation.Timestamp.UtcDateTime);
            _status.Text = $"Shared {DateTime.Now:t} \u00B7 {_ownLocation.Latitude:F5}, {_ownLocation.Longitude:F5}";
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            _status.Text = $"Share failed: {UserErrorMessage.From(ex)}";
        }
        finally
        {
            UpdateShareUi();
        }
    }

    private async Task EnsureOwnLocationAsync(bool forcePrompt)
    {
        try
        {
            _locate.IsEnabled = false;
            if (!_deviceLocation.IsEnabled || forcePrompt)
            {
                if (!await _deviceLocation.EnableAsync())
                {
                    _status.Text = "Location permission off \u2014 shared household pins still load.";
                    return;
                }
            }

            _status.Text = "Getting your location\u2026";
            _ownLocation = await _deviceLocation.GetCurrentLocationAsync();
            _ownLocationReadAtUtc = DateTimeOffset.UtcNow;
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            _status.Text = $"Could not get your location: {UserErrorMessage.From(ex)}";
        }
        finally
        {
            _locate.IsEnabled = true;
        }
    }

    private async Task LoadFamilyMembersAsync()
    {
        try
        {
            _family = await _api.GetFamilyAsync();
            _historyMember.ItemsSource = _family.Members
                .Where(x => x.IsActive)
                .ToList();
            _historyMember.SelectedItem = _family.Members.FirstOrDefault(x => x.Id == (_requestedMemberId ?? _family.CurrentMemberId));
            _requestedMemberId = null;
            var selected = _historyMember.SelectedItem is FamilyMemberDto;
            _showHistory.IsEnabled = selected;
            _showTrips.IsEnabled = selected;
        }
        catch (Exception ex)
        {
            _historyStatus.IsVisible = true;
            _historyStatus.Text = $"Household: {UserErrorMessage.From(ex)}";
        }
    }

    private async Task ShowHistoryAsync()
    {
        if (_historyMember.SelectedItem is not FamilyMemberDto member) return;
        try
        {
            var from = DateTimeOffset.UtcNow.AddHours(-24);
            var history = await _api.GetLocationHistoryAsync(member.Id, from);
            var places = await _api.GetSavedPlacesAsync();
            _visibleHistory = history;
            _historyTargetMemberId = member.Id;
            _historyViewActive = true;
            _map.Source = new HtmlWebViewSource { Html = BuildMapHtml(_currentLocations, places, _visibleHistory, member.Id) };
            _historyStatus.IsVisible = true;
            _historyStatus.Text = history.Count < 2
                ? $"{member.DisplayName}: not enough points in the last 24 hours."
                : $"{member.DisplayName}: {history.Count} points \u00B7 last 24 hours.";
        }
        catch (Exception ex)
        {
            _historyStatus.IsVisible = true;
            _historyStatus.Text = $"History unavailable: {UserErrorMessage.From(ex)}";
        }
    }

    private async Task ShowTripsAsync()
    {
        if (_historyMember.SelectedItem is not FamilyMemberDto member) return;

        _showTrips.IsEnabled = false;
        _historyStatus.IsVisible = true;
        _historyStatus.Text = $"Loading {member.DisplayName}'s trips…";

        try
        {
            // The API caps each request at seven days and retains up to thirty days.
            var now = DateTimeOffset.UtcNow;
            var rangeStart = now.AddDays(-30);
            var trips = new List<LocationTripDto>();
            var windowStart = rangeStart;

            while (windowStart < now)
            {
                var windowEnd = windowStart.AddDays(7);
                if (windowEnd > now) windowEnd = now;

                var windowTrips = await _api.GetLocationTripsAsync(member.Id, windowStart, windowEnd);
                trips.AddRange(windowTrips);
                if (windowEnd >= now) break;

                // A small overlap avoids dropping trips at query boundaries.
                windowStart = windowEnd.AddMinutes(-11);
            }

            trips = trips
                .GroupBy(x => (x.StartedAtUtc, x.EndedAtUtc))
                .Select(g => g.First())
                .OrderByDescending(x => x.StartedAtUtc)
                .ToList();

            if (trips.Count == 0)
            {
                _historyStatus.Text =
                    $"{member.DisplayName}: no trips found in the last 30 days. " +
                    "Trips require household sharing, location history enabled, and enough recorded movement. " +
                    "Check Map → Settings → Location history if you expected trips here.";
                return;
            }

            var choices = trips.Select((trip, index) =>
            {
                var start = DateTime.SpecifyKind(trip.StartedAtUtc, DateTimeKind.Utc).ToLocalTime();
                var distance = trip.DistanceMeters >= 1000
                    ? $"{trip.DistanceMeters / 1000:0.0} km"
                    : $"{trip.DistanceMeters:0} m";
                return $"{start:g} · {distance} · {trip.DurationMinutes:0} min · #{index + 1}";
            }).ToArray();

            _historyStatus.Text = $"{member.DisplayName}: {trips.Count} trip(s) in the last 30 days.";
            var selected = await DisplayActionSheet("Choose a trip to view", "Cancel", null, choices);
            var selectedIndex = Array.IndexOf(choices, selected);
            if (selectedIndex < 0) return;

            var chosen = trips[selectedIndex];
            var tripStart = new DateTimeOffset(DateTime.SpecifyKind(chosen.StartedAtUtc, DateTimeKind.Utc));
            var tripEnd = new DateTimeOffset(DateTime.SpecifyKind(chosen.EndedAtUtc, DateTimeKind.Utc));
            var routeFrom = tripStart.AddMinutes(-2);
            var routeTo = tripEnd.AddMinutes(2);
            var oldestAllowed = DateTimeOffset.UtcNow.AddDays(-30);
            if (routeFrom < oldestAllowed) routeFrom = oldestAllowed;
            if (routeTo - routeFrom > TimeSpan.FromDays(7))
                routeFrom = routeTo.AddDays(-7);

            var route = await _api.GetLocationHistoryAsync(member.Id, routeFrom, routeTo);
            var places = await _api.GetSavedPlacesAsync();
            _visibleHistory = route;
            _historyTargetMemberId = member.Id;
            _historyViewActive = true;
            _map.Source = new HtmlWebViewSource
            {
                Html = BuildMapHtml(_currentLocations, places, _visibleHistory, member.Id)
            };

            _historyStatus.Text =
                $"{member.DisplayName} · {tripStart.ToLocalTime():g} · " +
                $"{chosen.DistanceMeters / 1000:0.0} km · {chosen.DurationMinutes:0} min · " +
                $"{route.Count} route points";
        }
        catch (Exception ex)
        {
            _historyStatus.Text = $"Trips unavailable: {UserErrorMessage.From(ex)}";
        }
        finally
        {
            _showTrips.IsEnabled = _historyMember.SelectedItem is FamilyMemberDto;
        }
    }

    private async Task RefreshAsync()
    {
        if (_loading) return;
        _loading = true;
        _refresh.IsEnabled = false;
        try
        {
            var locations = await _api.GetFamilyLocationsAsync();
            _currentLocations = locations;
            var places = await _api.GetSavedPlacesAsync();
            var valid = locations
                .Where(x => x.Latitude is >= -90 and <= 90
                    && x.Longitude is >= -180 and <= 180
                    && x.UpdatedAtUtc.HasValue)
                .ToList();

            if (_deviceLocation.IsEnabled && (_ownLocation is null ||
                DateTimeOffset.UtcNow - _ownLocationReadAtUtc > TimeSpan.FromMinutes(2)))
            {
                try
                {
                    _ownLocation = await _deviceLocation.GetCurrentLocationAsync();
                    _ownLocationReadAtUtc = DateTimeOffset.UtcNow;
                }
                catch { /* keep last known */ }
            }

            if (_ownLocation is not null && _family is not null)
            {
                var ownMember = _family.Members.FirstOrDefault(x => x.Id == _family.CurrentMemberId);
                if (ownMember is not null)
                {
                    valid.RemoveAll(x => x.MemberId == ownMember.Id);
                    valid.Add(new FamilyLocationDto(
                        ownMember.Id,
                        ownMember.DisplayName,
                        _ownLocation.Latitude,
                        _ownLocation.Longitude,
                        _ownLocation.Accuracy,
                        _ownLocationReadAtUtc.UtcDateTime));
                }
            }

            _map.Source = new HtmlWebViewSource
            {
                Html = BuildMapHtml(valid, places, _historyViewActive ? _visibleHistory : null, _requestedMemberId ?? (_historyMember.SelectedItem as FamilyMemberDto)?.Id)
            };

            var ownVisible = _ownLocation is not null;
            if (valid.Count == 0)
                _status.Text = ownVisible ? "Only you on the map \u2014 share to include household pins." : "No shared locations yet.";
            else if (ownVisible)
                _status.Text = $"You \u00B7 {Math.Max(0, valid.Count - 1)} shared \u00B7 updated {DateTime.Now:t}";
            else
                _status.Text = $"{valid.Count} shared \u00B7 latest {valid.Max(x => x.UpdatedAtUtc!.Value).ToLocalTime():t}";
        }
        catch (Exception ex)
        {
            _status.Text = $"Map update failed: {UserErrorMessage.From(ex)}";
        }
        finally
        {
            _loading = false;
            _refresh.IsEnabled = true;
        }
    }

    private static string BuildMapHtml(IReadOnlyList<FamilyLocationDto> locations, IReadOnlyList<SavedPlaceDto> places, IReadOnlyList<LocationHistoryPointDto>? history = null, Guid? selectedMemberId = null)
    {
        var data = locations.Select(x => new MapPin(
            x.MemberId,
            x.DisplayName,
            x.Latitude!.Value,
            x.Longitude!.Value,
            x.AccuracyMeters,
            x.UpdatedAtUtc!.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)));
        var json = JsonSerializer.Serialize(data, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var placeJson = JsonSerializer.Serialize(places, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var historyJson = JsonSerializer.Serialize(history ?? [], new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return $$"""
            <!doctype html>
            <html lang="en">
            <head>
              <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=1, user-scalable=no">
              <link rel="stylesheet" href="https://unpkg.com/leaflet@1.9.4/dist/leaflet.css"
                integrity="sha256-p4NxAoJBhIIN+hmNHrzRCf9tD/miZyoHS5obTRR9BMY=" crossorigin="">
              <style>
                html, body, #map { height: 100%; width: 100%; margin: 0; padding: 0; background: #0A0E14; }
                body { font-family: -apple-system, system-ui, sans-serif; }
                .empty { display:flex; align-items:center; justify-content:center; height:100%; color:#94A3B8; font-size:15px; padding:24px; text-align:center; }
                .leaflet-popup-content { line-height: 1.45; margin: 10px 12px; }
                .leaflet-control-attribution { font-size: 10px; background: rgba(15,23,42,0.8) !important; color: #94A3B8 !important; }
                .leaflet-popup-content-wrapper, .leaflet-popup-tip { background: #121A2B; color: #F1F5F9; box-shadow: 0 4px 16px rgba(0,0,0,0.45); }
                .leaflet-container a.leaflet-popup-close-button { color: #94A3B8; }
                .place-label {
                  background: rgba(15, 23, 42, 0.92);
                  border: 1px solid #22D3EE;
                  color: #E2E8F0;
                  font-size: 11px;
                  font-weight: 600;
                  padding: 3px 8px;
                  border-radius: 999px;
                  white-space: nowrap;
                  box-shadow: 0 2px 8px rgba(0,0,0,0.45);
                  transform: translate(-50%, -120%);
                }
                .place-dot {
                  width: 12px; height: 12px; border-radius: 50%;
                  background: #22D3EE; border: 2px solid #0A0E14;
                  box-shadow: 0 0 0 2px rgba(34,211,238,0.35);
                }
              </style>
            </head>
            <body>
              <div id="map"></div>
              <script src="https://unpkg.com/leaflet@1.9.4/dist/leaflet.js"
                integrity="sha256-20nQCchB9co0qIjJZRGuk2/Z9VM+kNiyxNV1lvTlZBo=" crossorigin=""></script>
              <script>
                const locations = {{json}};
                const places = {{placeJson}};
                const history = {{historyJson}};
                const selectedMemberId = {{JsonSerializer.Serialize(selectedMemberId?.ToString())}};
                const map = L.map('map', { zoomControl: false, attributionControl: true }).setView([39.5, -98.35], 4);
                L.control.zoom({ position: 'bottomright' }).addTo(map);
                L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
                  maxZoom: 19,
                  attribution: '&copy; OpenStreetMap'
                }).addTo(map);
                if (locations.length === 0 && places.length === 0 && history.length === 0) {
                  document.getElementById('map').innerHTML = '<div class="empty">Waiting for location\u2026</div>';
                } else {
                  const bounds = [];
                  if (history.length > 1) {
                    const routePoints = history.map(point => [point.latitude, point.longitude]);
                    routePoints.forEach(point => bounds.push(point));
                    L.polyline(routePoints, { color: '#22D3EE', weight: 4, opacity: 0.9 }).addTo(map);
                  }
                  for (const place of places) {
                    const point = [place.latitude, place.longitude];
                    bounds.push(point);
                    const placeName = place.name || 'Saved place';
                    const radius = Math.round(place.radiusMeters || 0);
                    const alerts = [];
                    if (place.alertOnArrival) alerts.push('Arrive');
                    if (place.alertOnDeparture) alerts.push('Leave');
                    const popup = document.createElement('div');
                    const nameEl = document.createElement('strong');
                    nameEl.textContent = placeName;
                    const detail = document.createElement('div');
                    detail.textContent = 'Place \u00B7 ' + radius + ' m geofence' + (alerts.length ? ' \u00B7 ' + alerts.join('/') : '');
                    popup.append(nameEl, detail);
                    L.circle(point, { radius: place.radiusMeters, color: '#22D3EE', weight: 2, fillOpacity: 0.12 }).addTo(map);
                    const icon = L.divIcon({
                      className: '',
                      html: '<div class="place-dot"></div><div class="place-label">' +
                            placeName.replace(/</g,'<') + '</div>',
                      iconSize: [0, 0],
                      iconAnchor: [0, 0]
                    });
                    L.marker(point, { icon }).addTo(map).bindPopup(popup);
                  }
                  for (const item of locations) {
                    const point = [item.latitude, item.longitude];
                    bounds.push(point);
                    const popup = document.createElement('div');
                    const name = document.createElement('strong');
                    name.textContent = item.displayName || 'Member';
                    const updated = document.createElement('div');
                    const ageMinutes = (Date.now() - new Date(item.updatedAtUtc).getTime()) / 60000;
                    const freshness = ageMinutes < 2 ? 'Live' : ageMinutes < 15 ? 'Recent' : ageMinutes < 60 ? 'Stale' : 'Old';
                    updated.textContent = freshness + ' \u00B7 ' + new Date(item.updatedAtUtc).toLocaleString();
                    popup.append(name, updated);
                    const marker = L.marker(point).addTo(map).bindPopup(popup);
                    if (selectedMemberId && item.memberId === selectedMemberId) marker.openPopup();
                  }
                  if (bounds.length) map.fitBounds(bounds, { padding: [40, 40], maxZoom: 16 });
                }
                setTimeout(() => map.invalidateSize(), 120);
              </script>
            </body>
            </html>
            """;
    }

    private sealed record MapPin(Guid MemberId, string DisplayName, double Latitude, double Longitude, double? AccuracyMeters, string UpdatedAtUtc);
}
