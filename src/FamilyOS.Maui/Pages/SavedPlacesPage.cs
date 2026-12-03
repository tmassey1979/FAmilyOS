using System.Globalization;
using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

/// <summary>Manage household geofences used for arrival and departure notifications.</summary>
public sealed class SavedPlacesPage : ContentPage
{
    private readonly FamilyApiClient _api;
    private readonly DeviceLocationService _location;
    private readonly VerticalStackLayout _places;
    private readonly Label _status;
    private readonly Button _add;
    private readonly Button _copyErrorButton = new() { Text = "Copy error details", IsVisible = false, FontSize = 12 };
    private string? _lastErrorDetails;
    private bool _busy;
    private readonly Entry _nameInput = new() { Placeholder = "Home, School, Work", MaxLength = 120 };
    private readonly Slider _radiusSlider = new() { Minimum = 50, Maximum = 5000, Value = 150 };
    private readonly Label _radiusValue = new() { Text = "150 m", FontSize = 13 };
    private readonly Switch _arrivalSwitch = new() { IsToggled = true };
    private readonly Switch _departureSwitch = new() { IsToggled = true };
    private readonly Switch _useCurrentLocation = new();
    private readonly Label _editorHeading = new() { Text = "New place", FontSize = 17, FontAttributes = FontAttributes.Bold };
    private readonly Border _editorCard;
    private readonly Button _savePlace = new() { Text = "Save place" };
    private readonly Button _cancelEditor = new() { Text = "Cancel" };
    private Guid? _editingPlaceId;
    private SavedPlaceDto? _editingPlace;

    public SavedPlacesPage(FamilyApiClient api, DeviceLocationService location)
    {
        _api = api;
        _location = location;
        Title = "Saved places";

        var heading = new Label { Text = "Family places", FontSize = 25, FontAttributes = FontAttributes.Bold };
        heading.SetDynamicResource(VisualElement.StyleProperty, "TextDisplay");
        var explanation = new Label
        {
            Text = "Save places such as Home, School, or Work. When a household member shares location and has explicitly granted you access, FamilyOS can notify you when they arrive or leave.",
            FontSize = 13,
            LineBreakMode = LineBreakMode.WordWrap
        };
        explanation.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
        _status = new Label { Text = "Loading saved places…", FontSize = 13 };
        _status.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _copyErrorButton.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _copyErrorButton.Clicked += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_lastErrorDetails)) return;
            var copied = await ErrorClipboard.TryCopyTextAsync(_lastErrorDetails);
            _status.Text = copied ? "Full error details copied to clipboard." : "Android still could not access the clipboard.";
        };
        _add = new Button { Text = "Add place" };
        _add.Clicked += (_, _) => ShowNewPlaceEditor();
        _savePlace.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        _cancelEditor.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _savePlace.Clicked += async (_, _) => await SavePlaceAsync();
        _cancelEditor.Clicked += (_, _) => HideEditor();
        _radiusSlider.ValueChanged += (_, e) =>
        {
            var snapped = Math.Clamp(Math.Round(e.NewValue / 50) * 50, 50, 5000);
            if (Math.Abs(snapped - _radiusSlider.Value) > 0.5)
                _radiusSlider.Value = snapped;
            _radiusValue.Text = $"{snapped:0} m";
        };
        var arrivalRow = SwitchRow("Notify on arrival", _arrivalSwitch);
        var departureRow = SwitchRow("Notify on departure", _departureSwitch);
        var currentLocationRow = SwitchRow("Move this place to my current location", _useCurrentLocation);
        var editorActions = new HorizontalStackLayout { Spacing = 8, Children = { _savePlace, _cancelEditor } };
        _editorCard = new Border
        {
            Padding = 16,
            IsVisible = false,
            Content = new VerticalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    _editorHeading,
                    _nameInput,
                    new Label { Text = "Geofence radius", FontSize = 13 },
                    _radiusSlider,
                    _radiusValue,
                    arrivalRow,
                    departureRow,
                    currentLocationRow,
                    editorActions
                }
            }
        };
        _editorCard.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        _useCurrentLocation.IsVisible = false;
        currentLocationRow.IsVisible = false;
        _places = new VerticalStackLayout { Spacing = 10 };

        var card = new Border
        {
            Padding = 16,
            Content = new VerticalStackLayout
            {
                Spacing = 12,
                Children = { heading, explanation, _status, _copyErrorButton, _add, _editorCard, _places }
            }
        };
        card.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(16, 14),
                Spacing = 12,
                Children = { card }
            }
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_busy) return;
        _busy = true;
        _add.IsEnabled = false;
        _status.Text = "Loading household places…";
        _copyErrorButton.IsVisible = false;
        try
        {
            var places = await _api.GetSavedPlacesAsync();
            _places.Children.Clear();
            if (places.Count == 0)
                _status.Text = "No saved places yet. Add one at your current location.";
            else
                _status.Text = $"{places.Count} saved place(s). Geofence alerts use a radius around each saved location.";

            foreach (var place in places)
            {
                var details = new Label
                {
                    Text = $"{place.Name}\nRadius: {place.RadiusMeters:0} m · Arrival: {(place.AlertOnArrival ? "On" : "Off")} · Departure: {(place.AlertOnDeparture ? "On" : "Off")}",
                    FontSize = 13,
                    LineBreakMode = LineBreakMode.WordWrap
                };
                details.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
                var coordinates = new Label
                {
                    Text = $"{place.Latitude:F5}, {place.Longitude:F5}",
                    FontSize = 11
                };
                coordinates.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
                var row = new HorizontalStackLayout { Spacing = 10, VerticalOptions = LayoutOptions.Center };
                var labels = new VerticalStackLayout { Spacing = 4, HorizontalOptions = LayoutOptions.FillAndExpand, Children = { details, coordinates } };
                row.Children.Add(labels);
                if (place.CanEdit)
                {
                    var actions = new VerticalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center };
                    var edit = new Button { Text = "Edit", FontSize = 12, Padding = new Thickness(10, 6) };
                    edit.Clicked += (_, _) => ShowEditPlaceEditor(place);
                    var delete = new Button { Text = "Delete", FontSize = 12, Padding = new Thickness(10, 6) };
                    delete.Clicked += async (_, _) => await DeletePlaceAsync(place);
                    actions.Children.Add(edit);
                    actions.Children.Add(delete);
                    row.Children.Add(actions);
                }
                var item = new Border
                {
                    Padding = 12,
                    Content = row
                };
                item.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
                _places.Children.Add(item);
            }
        }
        catch (Exception ex)
        {
            await ShowErrorAsync($"Could not load saved places: {ex.Message}", ex);
        }
        finally
        {
            _busy = false;
            _add.IsEnabled = true;
        }
    }

    private static HorizontalStackLayout SwitchRow(string label, Switch control)
    {
        return new HorizontalStackLayout
        {
            Spacing = 12,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = label, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.FillAndExpand },
                control
            }
        };
    }

    private void ShowNewPlaceEditor()
    {
        if (!_location.IsEnabled)
        {
            _ = DisplayAlertAsync("Location is off",
                "Enable device location on the Location page before adding a place at your current location.",
                "OK");
            return;
        }

        _editingPlaceId = null;
        _editingPlace = null;
        _editorHeading.Text = "Add a family place";
        _nameInput.Text = string.Empty;
        _radiusSlider.Value = 150;
        _arrivalSwitch.IsToggled = true;
        _departureSwitch.IsToggled = true;
        _useCurrentLocation.IsToggled = true;
        _useCurrentLocation.IsVisible = false;
        _editorCard.Content.As<Layout>()?.Children.LastOrDefault()?.GetType();
        _editorCard.IsVisible = true;
        _savePlace.Text = "Save place";
        _editorStatusReset();
    }

    private void _editorStatusReset()
    {
        _status.Text = "Set the radius and notification preferences, then save.";
    }

    private void HideEditor()
    {
        _editorCard.IsVisible = false;
        _editingPlaceId = null;
        _editingPlace = null;
    }

    private void ShowEditPlaceEditor(SavedPlaceDto place)
    {
        _editingPlace = place;
        _editingPlaceId = place.Id;
        _editorHeading.Text = $"Edit {place.Name}";
        _nameInput.Text = place.Name;
        _radiusSlider.Value = Math.Clamp(place.RadiusMeters, 50, 5000);
        _arrivalSwitch.IsToggled = place.AlertOnArrival;
        _departureSwitch.IsToggled = place.AlertOnDeparture;
        _useCurrentLocation.IsToggled = false;
        _useCurrentLocation.IsVisible = true;
        _editorCard.IsVisible = true;
        _savePlace.Text = "Save changes";
        _status.Text = "Adjust the settings and save your changes.";
    }

    private async Task SavePlaceAsync()
    {
        if (_busy) return;
        var name = _nameInput.Text?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            _status.Text = "Enter a name for this place.";
            return;
        }

        var radius = Math.Clamp(Math.Round(_radiusSlider.Value / 50) * 50, 50, 5000);
        var latitude = _editingPlace?.Latitude ?? 0;
        var longitude = _editingPlace?.Longitude ?? 0;
        var needsCurrentLocation = _editingPlace is null || _useCurrentLocation.IsToggled;
        if (needsCurrentLocation)
        {
            if (!_location.IsEnabled)
            {
                _status.Text = "Enable device location before saving this place at your current position.";
                return;
            }
        }

        _busy = true;
        _savePlace.IsEnabled = false;
        _add.IsEnabled = false;
        _status.Text = needsCurrentLocation ? "Getting your current location…" : "Saving place settings…";
        var saved = false;
        try
        {
            if (needsCurrentLocation)
            {
                var fix = await _location.GetCurrentLocationAsync();
                if (fix is null)
                {
                    _status.Text = "Android could not determine your current location.";
                    return;
                }
                latitude = fix.Latitude;
                longitude = fix.Longitude;
            }

            if (_editingPlaceId is Guid placeId)
            {
                await _api.UpdateSavedPlaceAsync(placeId, name, latitude, longitude,
                    radius, _arrivalSwitch.IsToggled, _departureSwitch.IsToggled);
                _status.Text = $"Updated {name}.";
            }
            else
            {
                await _api.CreateSavedPlaceAsync(name, latitude, longitude,
                    radius, _arrivalSwitch.IsToggled, _departureSwitch.IsToggled);
                _status.Text = $"Saved {name}.";
            }

            saved = true;
            HideEditor();
        }
        catch (Exception ex)
        {
            await ShowErrorAsync($"Could not save {name}: {ex.Message}", ex);
        }
        finally
        {
            _busy = false;
            _savePlace.IsEnabled = true;
            _add.IsEnabled = true;
        }

        if (saved) await LoadAsync();
    }

    private async Task EditPlaceAsync(SavedPlaceDto place)
    {
        if (_busy || !place.CanEdit) return;
        ShowEditPlaceEditor(place);
    }

    private async Task ShowErrorAsync(string message, Exception exception)
    {
        _lastErrorDetails = exception.ToString();
        _copyErrorButton.IsVisible = true;
        var copied = await ErrorClipboard.TryCopyTextAsync(_lastErrorDetails);
        _status.Text = copied
            ? $"{message} (details copied to clipboard; tap Copy error details to copy again)"
            : $"{message} (clipboard copy failed; tap Copy error details to retry)";
    }

    private async Task DeletePlaceAsync(SavedPlaceDto place)
    {
        if (!await DisplayAlertAsync("Delete saved place?",
            $"Delete {place.Name} and stop its arrival/departure alerts?",
            "Delete", "Cancel")) return;
        try
        {
            await _api.DeleteSavedPlaceAsync(place.Id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await ShowErrorAsync($"Could not delete {place.Name}: {ex.Message}", ex);
        }
    }
}
