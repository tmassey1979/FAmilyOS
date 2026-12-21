using System.Text.Json;
using FamilyOS.Maui.Services;
using FamilyOS.Maui.Controls;
using Microsoft.Maui.Layouts;

namespace FamilyOS.Maui.Pages;

/// <summary>
/// Read and act on the signed-in member's requests and the server-authorized
/// approval queue. All permissions and state transitions remain API-owned.
/// </summary>
public sealed class RequestsPage : ContentPage
{
    private readonly RequestsApiClient _api;
    private readonly FamilyApiClient _familyApi;
    private readonly VerticalStackLayout _items = new() { Spacing = 12 };
    private readonly Label _status = new() { FontSize = 13 };
    private readonly Button _mineButton = new() { Text = "My requests" };
    private readonly Button _incomingButton = new() { Text = "Sent to me" };
    private readonly Button _queueButton = new() { Text = "Family review", IsVisible = false };
    private readonly Button _historyButton = new() { Text = "History" };
    private readonly Button _refreshButton = new() { Text = "Refresh" };
    private readonly Button _createButton = new() { Text = "New request" };
    private bool _showQueue;
    private bool _showIncoming;
    private bool _showHistory;
    private bool _loading;
    private Guid? _currentMemberId;
    private readonly Dictionary<Guid, string> _memberNames = new();
    private string? _currentRole;
    private bool _isToddlerMember;
    private string? _lastErrorDetails;
    private readonly Button _copyErrorButton = new() { Text = "Copy error details", IsVisible = false, FontSize = 12 };

    public RequestsPage(RequestsApiClient api, FamilyApiClient familyApi)
    {
        _api = api;
        _familyApi = familyApi;
        Title = "Requests";
        _status.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _copyErrorButton.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _copyErrorButton.Clicked += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_lastErrorDetails)) return;
            var copied = await ErrorClipboard.TryCopyTextAsync(_lastErrorDetails);
            _status.Text = copied ? "Full error details copied to clipboard." : "Android still could not access the clipboard.";
        };
        _refreshButton.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _createButton.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        UpdateScopeButtons();
        _mineButton.Clicked += async (_, _) => { _showQueue = false; _showIncoming = false; _showHistory = false; UpdateScopeButtons(); await LoadAsync(); };
        _incomingButton.Clicked += async (_, _) => { _showQueue = false; _showIncoming = true; _showHistory = false; UpdateScopeButtons(); await LoadAsync(); };
        _queueButton.Clicked += async (_, _) => { _showQueue = true; _showIncoming = false; _showHistory = false; UpdateScopeButtons(); await LoadAsync(); };
        _historyButton.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _historyButton.Clicked += async (_, _) => { _showQueue = false; _showIncoming = false; _showHistory = true; UpdateScopeButtons(); await LoadAsync(); };
        _refreshButton.Clicked += async (_, _) => await LoadAsync();
        _createButton.Clicked += async (_, _) => await CreateRequestAsync();

        var tabs = new FlexLayout { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, AlignItems = FlexAlignItems.Center, Children = { _mineButton, _incomingButton, _queueButton } };
        var content = new VerticalStackLayout
        {
            HorizontalOptions = LayoutOptions.Fill,
            Padding = new Thickness(16, 12, 16, 24),
            Spacing = 14,
            Children =
            {
                Ui.PageHeader("Requests", "A clear view of what your family needs", _refreshButton),
                tabs, _historyButton, _createButton, _status, _copyErrorButton, _items
            }
        };
        Content = new RefreshView
        {
            Content = new ScrollView { Content = content, Orientation = ScrollOrientation.Vertical, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill },
            Command = new Command(async () => await LoadAsync())
        };
    }

    private void UpdateScopeButtons()
    {
        _mineButton.SetDynamicResource(VisualElement.StyleProperty,
            !_showQueue && !_showIncoming && !_showHistory ? "FoPrimaryButtonStyle" : "FoSecondaryButtonStyle");
        _incomingButton.SetDynamicResource(VisualElement.StyleProperty,
            _showIncoming ? "FoPrimaryButtonStyle" : "FoSecondaryButtonStyle");
        _queueButton.SetDynamicResource(VisualElement.StyleProperty,
            _showQueue ? "FoPrimaryButtonStyle" : "FoSecondaryButtonStyle");
        _historyButton.SetDynamicResource(VisualElement.StyleProperty,
            _showHistory ? "FoPrimaryButtonStyle" : "FoSecondaryButtonStyle");
        _createButton.IsVisible = !_showHistory && IsKnownMemberRole && !_isToddlerMember;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_items.Children.Count == 0 && !_loading)
            await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        _refreshButton.IsEnabled = false;
        _createButton.IsEnabled = false;
        _mineButton.IsEnabled = false;
        _incomingButton.IsEnabled = false;
        _queueButton.IsEnabled = false;
        _status.Text = "Loading requests…";
        _copyErrorButton.IsVisible = false;
        try
        {
            try
            {
                var family = await _familyApi.GetMyFamilyAsync();
                _currentMemberId = family.CurrentMemberId;
                _memberNames.Clear();
                foreach (var member in family.Members)
                    _memberNames[member.Id] = member.DisplayName;
                var currentMember = family.Members.FirstOrDefault(m => m.Id == family.CurrentMemberId);
                _currentRole = currentMember?.Role;
                _isToddlerMember = string.Equals(currentMember?.ExperienceBand, "Toddler", StringComparison.OrdinalIgnoreCase);
                var canReviewFamilyRequests =
                    string.Equals(_currentRole, "Owner", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(_currentRole, "Adult", StringComparison.OrdinalIgnoreCase);
                _queueButton.IsVisible = canReviewFamilyRequests;
                if (!canReviewFamilyRequests) _showQueue = false;
            }
            catch { _currentRole = null; _currentMemberId = null; _memberNames.Clear(); _queueButton.IsVisible = false; _showQueue = false; }

            var isChildMember = string.Equals(_currentRole, "Child", StringComparison.OrdinalIgnoreCase);
            var isTeenMember = string.Equals(_currentRole, "Teen", StringComparison.OrdinalIgnoreCase);
            _createButton.Text = _isToddlerMember ? "Ask my grown-up" : isChildMember ? "Ask my family" : "New request";
            _mineButton.Text = isChildMember ? "My asks" : isTeenMember ? "Outgoing" : "My requests";
            _incomingButton.Text = isChildMember ? "Asks for me" : isTeenMember ? "Incoming" : "Incoming to me";
            // Toddler requests are picture presets sent to grown-ups; they have no inbox.
            _incomingButton.IsVisible = !_isToddlerMember;
            if (_isToddlerMember) _showIncoming = false;
            _historyButton.Text = isChildMember ? "Past asks" : "History";
            Title = isChildMember ? "My requests" : isTeenMember ? "Requests" : "Family requests";

            if (_showHistory) { _showQueue = false; _showIncoming = false; }
            UpdateScopeButtons();

            var rows = _showQueue
                ? await _api.GetApprovalQueueAsync()
                : _showHistory
                    ? await _api.GetHistoryListAsync()
                    : _showIncoming
                        ? await _api.GetIncomingAsync()
                        : await _api.GetMineAsync();
            // Protect the list from repeated API rows (including duplicate IDs
            // returned across joined workflow records) without hiding distinct requests.
            rows = rows
                .Where(request => _showHistory
                    ? IsHistoryStatus(request.Status)
                    : !IsHistoryStatus(request.Status)
                        && (!_showQueue || request.RequesterMemberId != _currentMemberId))
                .GroupBy(x => x.Id)
                .Select(group => group.OrderByDescending(x => x.CreatedAtUtc).First())
                .ToList();
            _items.Children.Clear();
            if (_isToddlerMember && !_showHistory && !_showQueue && !_showIncoming)
                AddToddlerPresetChoices();
            if (rows.Count == 0)
            {
                AddCard(_showHistory ? (isChildMember ? "No past asks yet" : "No request history yet")
                    : _showIncoming ? (isChildMember ? "Nobody has asked you anything yet" : "Nothing sent to you")
                    : _showQueue ? "No requests awaiting family review"
                    : isChildMember || isTeenMember ? "No requests yet" : "No active requests",
                    _showHistory ? "Finished, denied and withdrawn requests will be kept here."
                    : _showIncoming ? (isChildMember ? "When someone in your family asks you for something, it will show up here."
                        : "Requests family members send to you will appear here.")
                    : _showQueue ? "Requests submitted by family members will appear here for review."
                    : isChildMember ? "When you ask your family for something, it will show up here."
                    : isTeenMember ? "Requests you make and their updates will show up here."
                    : "Requests you create will appear here.");
                _status.Text = "You're all caught up.";
            }
            else
            {
                _status.Text = _showHistory
                    ? $"{rows.Count} request{(rows.Count == 1 ? "" : "s")} in history"
                    : $"{rows.Count} active request{(rows.Count == 1 ? "" : "s")}";
                foreach (var request in rows.OrderByDescending(x => x.CreatedAtUtc))
                    await AddRequestAsync(request);
            }
            UpdateTabs();
        }
        catch (OperationCanceledException)
        {
            _status.Text = "The request timed out. Pull to refresh and try again.";
        }
        catch (FamilyApiException ex)
        {
            _items.Children.Clear();
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _copyErrorButton.IsVisible = true;
            _status.Text = copied
                ? $"{UserErrorMessage.From(ex)} (full error details copied to clipboard; tap Copy error details to copy again)"
                : $"{UserErrorMessage.From(ex)} (clipboard copy failed; tap Copy error details to retry)";
        }
        catch (HttpRequestException ex)
        {
            _lastErrorDetails = ex.ToString();
            _copyErrorButton.IsVisible = true;
            var copied = await ErrorClipboard.TryCopyTextAsync(_lastErrorDetails);
            _status.Text = copied
                ? "FamilyOS could not be reached. Connection error details copied to clipboard."
                : "FamilyOS could not be reached. Tap Copy error details to retry.";
        }
        catch (Exception ex)
        {
            _lastErrorDetails = ex.ToString();
            _copyErrorButton.IsVisible = true;
            var copied = await ErrorClipboard.TryCopyTextAsync(_lastErrorDetails);
            _status.Text = copied
                ? "Something went wrong while loading requests. Error details copied to clipboard."
                : "Something went wrong while loading requests. Tap Copy error details to retry.";
        }
        finally
        {
            _loading = false;
            _refreshButton.IsEnabled = true;
            _createButton.IsEnabled = true;
            _mineButton.IsEnabled = true;
            _incomingButton.IsEnabled = true;
            _queueButton.IsEnabled = true;
        }
    }

    private void AddToddlerPresetChoices()
    {
        var heading = new Label
        {
            Text = "WHAT DO YOU NEED?",
            FontSize = 14,
            FontAttributes = FontAttributes.Bold
        };
        heading.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        _items.Children.Add(heading);

        var choices = new (string Code, string Title, string Picture, string Label)[]
        {
            ("help", "I need help", "🙋", "Help me"),
            ("drink", "Can I have a drink?", "🥤", "A drink"),
            ("snack", "Can I have a snack?", "🍎", "A snack"),
            ("comfort", "I need a cuddle", "🧸", "A cuddle"),
            ("bathroom", "I need the potty", "🚽", "Potty")
        };

        var grid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowSpacing = 10,
            ColumnSpacing = 10
        };
        for (var index = 0; index < choices.Length; index++)
        {
            var choice = choices[index];
            var button = new Button
            {
                Text = $"{choice.Picture}\n{choice.Label}",
                FontSize = 18,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 88,
                CornerRadius = 18,
                Padding = new Thickness(8)
            };
            button.SetDynamicResource(Button.BackgroundColorProperty, "BgSurface");
            button.SetDynamicResource(Button.TextColorProperty, "TextPrimary");
            SemanticProperties.SetDescription(button, $"Ask your grown-up: {choice.Title}");
            button.Clicked += async (_, _) => await SubmitToddlerPresetAsync(choice.Code, choice.Title);
            grid.Add(button, index % 2, index / 2);
        }
        _items.Children.Add(grid);
    }

    private async Task SubmitToddlerPresetAsync(string presetCode, string title)
    {
        if (_loading || !_isToddlerMember)
            return;

        _status.Text = "Sending your picture choice…";
        _createButton.IsEnabled = false;
        try
        {
            var request = await _api.CreateAsync(
                "General",
                title,
                new Dictionary<string, object?> { ["presetCode"] = presetCode });
            await _api.RunActionAsync(request.Id, "submit");
            _status.Text = "Your grown-up has been asked!";
            await LoadAsync();
        }
        catch (FamilyApiException ex)
        {
            _status.Text = UserErrorMessage.From(ex);
        }
        catch (Exception ex)
        {
            _status.Text = $"Could not send that yet: {UserErrorMessage.From(ex)}";
        }
        finally
        {
            _createButton.IsEnabled = true;
        }
    }

    private async Task CreateRequestAsync()
    {
        if (_loading || !IsKnownMemberRole || _isToddlerMember) return;
        _createButton.IsEnabled = false;
        try
        {
            var types = await _api.GetTypesAsync();
            if (types.Count == 0)
            {
                _status.Text = "No request types are currently available.";
                return;
            }

            // Include the stable code in each label so even legacy duplicate
            // display names cannot make the user's selection ambiguous.
            var labels = types.Select(x => $"{x.Name} ({x.Code})").ToArray();
            var selected = await DisplayActionSheetAsync("Choose a request type", "Cancel", null, labels);
            var selectedIndex = Array.IndexOf(labels, selected);
            if (selectedIndex < 0) return;
            var type = types[selectedIndex];

            await ShowCreateRequestFormAsync(type);
        }
        catch (FamilyApiException ex)
        {
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _status.Text = copied
                ? $"{UserErrorMessage.From(ex)} (full error details copied to clipboard)"
                : $"{UserErrorMessage.From(ex)} (clipboard copy failed; please retry)";
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Loading request types timed out. Try again.";
        }
        catch (Exception ex)
        {
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _status.Text = copied
                ? "The request form could not be opened. Error details copied to clipboard."
                : "The request form could not be opened. Tap Copy error details to retry.";
        }
        finally
        {
            _createButton.IsEnabled = true;
        }
    }

    private async Task ShowCreateRequestFormAsync(RequestTypeOptionDto type, FamilyRequestDto? draft = null)
    {
        var title = new Entry { Placeholder = "Give your request a short title", MaxLength = 120, Text = draft?.Title ?? string.Empty };
        FamilyDto? family = null;
        List<SavedPlaceDto> savedPlaces = new();
        try { family = await _familyApi.GetMyFamilyAsync(); } catch { /* Person selection remains available when family data is temporarily unavailable. */ }
        try { savedPlaces = await _familyApi.GetSavedPlacesAsync(); } catch { /* Free-form location entry remains available. */ }
        var fields = new List<(string Key, string Label, bool Required, int Kind, View Control, TimePicker? Time)>();
        var form = new VerticalStackLayout { Padding = 20, Spacing = 14 };
        form.Children.Add(new Label
        {
            Text = type.Name,
            FontSize = 24,
            FontAttributes = FontAttributes.Bold
        });
        if (!string.IsNullOrWhiteSpace(type.Description))
            form.Children.Add(new Label { Text = type.Description, FontSize = 13 });
        form.Children.Add(new Label { Text = "Request title", FontAttributes = FontAttributes.Bold });
        form.Children.Add(title);

        // Who the request is addressed to is separate from who reviews it.
        var recipientOptions = family is null
            ? new List<(Guid Id, string Name)>()
            : RequestIdentityLabelPolicy.RecipientOptions(
                family.Members.Select(m => (m.Id, m.DisplayName, m.IsActive)), family.CurrentMemberId).ToList();
        var recipientPicker = new Picker { Title = "Send to (optional)" };
        recipientPicker.Items.Add("Anyone in my family");
        foreach (var option in recipientOptions)
            recipientPicker.Items.Add(option.Name);
        recipientPicker.SelectedIndex = 0;
        SemanticProperties.SetDescription(recipientPicker, "Choose who this request is sent to");
        if (draft is null && recipientOptions.Count > 0)
        {
            form.Children.Add(new Label { Text = "Send to", FontAttributes = FontAttributes.Bold });
            form.Children.Add(recipientPicker);
        }
        else if (draft?.RecipientName is { } draftRecipient)
        {
            form.Children.Add(new Label { Text = $"Sent to {draftRecipient}", FontSize = 13 });
        }

        foreach (var question in type.Questions.OrderBy(q => ReadInt(q, "sortOrder")))
        {
            var key = ReadString(question, "key");
            var label = ReadString(question, "label");
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(label)) continue;

            var required = ReadBool(question, "required");
            var kind = ReadQuestionType(question, "type");
            var placeholder = ReadString(question, "placeholder");
            View control;
            TimePicker? time = null;

            switch (kind)
            {
                case 2:
                case 8:
                    control = new Switch { IsToggled = false, HorizontalOptions = LayoutOptions.Start };
                    break;
                case 3:
                    var options = ReadStringArray(question, "options");
                    var picker = new Picker { Title = placeholder.Length > 0 ? placeholder : "Choose an option" };
                    foreach (var option in options) picker.Items.Add(option);
                    control = picker;
                    break;
                case 4:
                    var dateTimeGrid = new Grid
                    {
                        ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
                        ColumnSpacing = 10
                    };
                    var dateTimeDate = new DatePicker { Date = DateTime.Today, Format = "ddd, MMM d, yyyy" };
                    time = new TimePicker { Time = DateTime.Now.TimeOfDay, Format = "h:mm tt" };
                    dateTimeGrid.Children.Add(dateTimeDate);
                    dateTimeGrid.Children.Add(time);
                    Grid.SetColumn(time, 1);
                    control = dateTimeGrid;
                    break;
                case 10:
                    control = new DatePicker { Date = DateTime.Today, Format = "ddd, MMM d, yyyy" };
                    break;
                case 6:
                    var availableMembers = family?.Members.Where(m => m.IsActive).OrderBy(m => m.DisplayName).ToList()
                        ?? new List<FamilyMemberDto>();
                    if (availableMembers.Count == 0)
                    {
                        control = new Entry { Placeholder = placeholder.Length > 0 ? placeholder : "Enter the family member's name", MaxLength = 120 };
                    }
                    else
                    {
                        var personPicker = new Picker { Title = placeholder.Length > 0 ? placeholder : "Choose a family member" };
                        foreach (var member in availableMembers) personPicker.Items.Add(member.DisplayName);
                        control = personPicker;
                    }
                    break;
                case 7:
                    var locationPicker = new Picker { Title = "Choose a saved place (optional)" };
                    foreach (var place in savedPlaces.OrderBy(p => p.Name))
                        locationPicker.Items.Add(place.Name);
                    var locationEntry = new Entry
                    {
                        Placeholder = placeholder.Length > 0 ? placeholder : "Or enter a place or address",
                        MaxLength = 300
                    };
                    control = new VerticalStackLayout
                    {
                        Spacing = 6,
                        Children = { locationPicker, locationEntry }
                    };
                    break;
                case 5:
                    control = new Editor
                    {
                        Placeholder = placeholder.Length > 0 ? placeholder : label,
                        AutoSize = EditorAutoSizeOption.TextChanges,
                        MinimumHeightRequest = 88,
                        MaxLength = 2000
                    };
                    break;
                default:
                    control = new Entry
                    {
                        Placeholder = placeholder.Length > 0 ? placeholder : label,
                        Keyboard = kind is 1 or 9 ? Keyboard.Numeric : Keyboard.Default,
                        MaxLength = 500
                    };
                    break;
            }

            var caption = new Label
            {
                Text = required ? $"{label} *" : label,
                FontAttributes = FontAttributes.Bold,
                FontSize = 14
            };
            if (draft?.Answers is not null && draft.Answers.TryGetValue(key, out var existingAnswer))
            {
                var existingText = existingAnswer.ValueKind == JsonValueKind.Null ? string.Empty : existingAnswer.ToString();
                switch (kind)
                {
                    case 2:
                    case 8:
                        ((Switch)control).IsToggled = existingAnswer.ValueKind == JsonValueKind.True
                            || bool.TryParse(existingText, out var boolValue) && boolValue;
                        break;
                    case 3:
                    case 6:
                        if (control is Picker existingPicker)
                        {
                            var existingIndex = existingPicker.Items.IndexOf(existingText);
                            if (existingIndex >= 0) existingPicker.SelectedIndex = existingIndex;
                        }
                        else if (control is Entry personEntry) personEntry.Text = existingText;
                        break;
                    case 5:
                        ((Editor)control).Text = existingText;
                        break;
                    case 4:
                        if (DateTime.TryParse(existingText, out var existingDateTime))
                        {
                            var dateGrid = (Grid)control;
                            ((DatePicker)dateGrid.Children[0]).Date = existingDateTime.ToLocalTime().Date;
                            time!.Time = existingDateTime.ToLocalTime().TimeOfDay;
                        }
                        break;
                    case 7:
                        var locationLayout = (VerticalStackLayout)control;
                        var savedPlacePicker = (Picker)locationLayout.Children[0];
                        var savedPlaceIndex = savedPlacePicker.Items.IndexOf(existingText);
                        if (savedPlaceIndex >= 0) savedPlacePicker.SelectedIndex = savedPlaceIndex;
                        else ((Entry)locationLayout.Children[1]).Text = existingText;
                        break;
                    case 10:
                        if (DateTime.TryParse(existingText, out var existingDate))
                            ((DatePicker)control).Date = existingDate.Date;
                        break;
                    default:
                        if (control is Entry existingEntry) existingEntry.Text = existingText;
                        break;
                }
            }
            form.Children.Add(caption);
            form.Children.Add(control);
            fields.Add((key, label, required, kind, control, time));
        }

        var status = new Label { FontSize = 12 };
        status.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        form.Children.Add(status);

        var completion = new TaskCompletionSource<bool>();
        var page = new ContentPage { Title = draft is null ? "New request" : "Edit draft" };
        var cancel = new Button { Text = "Cancel" };
        cancel.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        cancel.Clicked += async (_, _) =>
        {
            completion.TrySetResult(false);
            await Navigation.PopModalAsync();
        };

        var submit = new Button { Text = draft is null ? "Create request" : "Save draft" };
        submit.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        submit.Clicked += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(title.Text))
            {
                status.Text = "A short request title is required.";
                return;
            }

            var answers = new Dictionary<string, object?>();
            decimal? amount = null;
            DateTime? neededBy = null;

            foreach (var field in fields)
            {
                object? value = null;
                switch (field.Kind)
                {
                    case 2:
                    case 8:
                        value = ((Switch)field.Control).IsToggled;
                        break;
                    case 3:
                        value = ((Picker)field.Control).SelectedItem?.ToString();
                        break;
                    case 6:
                        value = field.Control is Picker personSelect
                            ? personSelect.SelectedItem?.ToString()
                            : ((Entry)field.Control).Text?.Trim();
                        break;
                    case 4:
                        var dateTimeGrid = (Grid)field.Control;
                        var pickedDate = (DatePicker)dateTimeGrid.Children[0];
                        var pickedTime = field.Time!;
                        var dateTime = pickedDate.Date.GetValueOrDefault(DateTime.Today) + pickedTime.Time.GetValueOrDefault(TimeSpan.Zero);
                        value = dateTime.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture);
                        if (field.Key.Equals("when", StringComparison.OrdinalIgnoreCase)
                            || field.Key.Equals("leave", StringComparison.OrdinalIgnoreCase))
                            neededBy = dateTime.ToUniversalTime();
                        break;
                    case 10:
                        var date = ((DatePicker)field.Control).Date.GetValueOrDefault(DateTime.Today);
                        value = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                        if (field.Key.Equals("due", StringComparison.OrdinalIgnoreCase))
                            neededBy = date.ToUniversalTime();
                        break;
                    case 5:
                        value = ((Editor)field.Control).Text?.Trim();
                        break;
                    case 7:
                        var locationLayout = (VerticalStackLayout)field.Control;
                        var savedPlace = ((Picker)locationLayout.Children[0]).SelectedItem?.ToString();
                        var typedLocation = ((Entry)locationLayout.Children[1]).Text?.Trim();
                        value = !string.IsNullOrWhiteSpace(typedLocation) ? typedLocation : savedPlace;
                        break;
                    case 1:
                    case 9:
                        var numericText = ((Entry)field.Control).Text?.Trim();
                        if (!string.IsNullOrWhiteSpace(numericText))
                        {
                            if (!decimal.TryParse(numericText, System.Globalization.NumberStyles.Number,
                                System.Globalization.CultureInfo.CurrentCulture, out var number))
                            {
                                status.Text = $"{field.Label} must be a valid number.";
                                return;
                            }
                            value = number;
                            if (field.Kind == 9 || field.Key.Equals("amount", StringComparison.OrdinalIgnoreCase))
                                amount = number;
                        }
                        break;
                    default:
                        value = ((Entry)field.Control).Text?.Trim();
                        break;
                }

                var isEmpty = value is null || value is string textValue && string.IsNullOrWhiteSpace(textValue);
                if (isEmpty && field.Required)
                {
                    status.Text = $"{field.Label} is required.";
                    return;
                }
                if (!isEmpty) answers[field.Key] = value;
            }

            if (answers.TryGetValue("where", out var where) && !answers.ContainsKey("location"))
                answers["location"] = where;
            if (answers.TryGetValue("leave", out var leave) && !answers.ContainsKey("when"))
                answers["when"] = leave;
            if (answers.TryGetValue("item", out var item) && !answers.ContainsKey("items"))
                answers["items"] = item;

            submit.IsEnabled = false;
            status.Text = "Creating request…";
            try
            {
                if (draft is null)
                {
                    Guid? recipientMemberId = recipientPicker.SelectedIndex > 0
                        ? recipientOptions[recipientPicker.SelectedIndex - 1].Id
                        : null;
                    await _api.CreateAsync(type.Code, title.Text.Trim(), answers, amount, neededBy, recipientMemberId);
                }
                else
                    await _api.UpdateDraftAsync(draft.Id, title.Text.Trim(), answers, amount, neededBy);
                completion.TrySetResult(true);
                await Navigation.PopModalAsync();
            }
            catch (FamilyApiException ex)
            {
                var copied = await CopyApiErrorToClipboardAsync(ex);
                status.Text = copied
                    ? $"{UserErrorMessage.From(ex)} (error details copied to clipboard)"
                    : $"{UserErrorMessage.From(ex)} (clipboard copy failed)";
                submit.IsEnabled = true;
            }
            catch (Exception ex)
            {
                var copied = await CopyApiErrorToClipboardAsync(ex);
                status.Text = copied
                    ? "The request could not be created. Error details copied to clipboard."
                    : "The request could not be created. Clipboard copy failed.";
                submit.IsEnabled = true;
            }
        };

        form.Children.Add(new FlexLayout { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, AlignItems = FlexAlignItems.Center, Children = { cancel, submit } });
        page.Content = new ScrollView { Content = form };
        await Navigation.PushModalAsync(new NavigationPage(page));
        var created = await completion.Task;
        if (created)
        {
            _showQueue = false;
            _showIncoming = false;
            await LoadAsync();
        }
    }

    private static string ReadString(JsonElement element, string property)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value)
            && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    private static int ReadInt(JsonElement element, string property)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(property, out var value))
            return 0;

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            return number;

        // Be tolerant of numeric strings in older/custom API payloads.
        if (value.ValueKind == JsonValueKind.String &&
            int.TryParse(value.GetString(), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out number))
            return number;

        return 0;
    }

    private static int ReadQuestionType(JsonElement element, string property)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(property, out var value))
            return 0;

        // The API serializes QuestionType as its enum name (e.g. "MoneyAmount"),
        // while older clients may still receive the underlying numeric value.
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var numeric))
            return numeric;

        if (value.ValueKind != JsonValueKind.String)
            return 0;

        var typeName = new string((value.GetString() ?? string.Empty)
            .Where(char.IsLetterOrDigit).ToArray())
            .ToLowerInvariant();

        return typeName switch
        {
            "text" => 0,
            "number" => 1,
            "boolean" => 2,
            "choice" => 3,
            "datetime" => 4,
            "multiline" => 5,
            "personselection" => 6,
            "location" => 7,
            "yesno" => 8,
            "moneyamount" => 9,
            "date" => 10,
            _ => 0
        };
    }

    private static bool ReadBool(JsonElement element, string property)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value)
            && value.ValueKind == JsonValueKind.True;

    private static string[] ReadStringArray(JsonElement element, string property)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value)
            && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String)
                .Select(x => x.GetString() ?? string.Empty).Where(x => x.Length > 0).ToArray()
            : Array.Empty<string>();

    private async Task AskQuestionAsync(Guid requestId)
    {
        var question = await DisplayPromptAsync("Ask for more information", "What would you like the requester to clarify?",
            "Send question", "Cancel", maxLength: 1000);
        if (string.IsNullOrWhiteSpace(question)) return;
        try
        {
            await _api.AskQuestionAsync(requestId, question.Trim());
            await LoadAsync();
        }
        catch (FamilyApiException ex) { var copied = await CopyApiErrorToClipboardAsync(ex);
            _status.Text = copied
                ? $"{UserErrorMessage.From(ex)} (full error details copied to clipboard)"
                : $"{UserErrorMessage.From(ex)} (clipboard copy failed; please retry)"; }
        catch (Exception ex)
        {
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _status.Text = copied ? "Could not send that question. Error details copied to clipboard."
                : "Could not send that question. Tap Copy error details to retry.";
        }
    }

    private async Task ShowHistoryAsync(Guid requestId, string requestTitle)
    {
        try
        {
            var history = await _api.GetHistoryAsync(requestId);
            var content = new VerticalStackLayout { Padding = 20, Spacing = 12 };
            var heading = new Label { Text = "Request history", FontSize = 23, FontAttributes = FontAttributes.Bold };
            heading.SetDynamicResource(VisualElement.StyleProperty, "TextDisplay");
            content.Children.Add(heading);
            content.Children.Add(new Label { Text = requestTitle, FontSize = 15, FontAttributes = FontAttributes.Bold });
            if (history.Count == 0)
                content.Children.Add(new Label { Text = "No history has been recorded yet." });
            foreach (var entry in history.OrderByDescending(x => x.TimestampUtc))
            {
                var detail = new Label { Text = entry.Detail, FontSize = 14 };
                detail.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
                var meta = new Label { Text = $"{entry.Status}  ·  {entry.ActorName}  ·  {entry.TimestampUtc.ToLocalTime():MMM d, yyyy h:mm tt}", FontSize = 12 };
                meta.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
                var row = new VerticalStackLayout { Spacing = 4, Children = { detail, meta } };
                var card = new Border { Padding = 12, Content = row };
                card.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
                content.Children.Add(card);
            }
            var close = new Button { Text = "Close" };
            close.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
            close.Clicked += async (_, _) => await Navigation.PopModalAsync();
            content.Children.Add(close);
            await Navigation.PushModalAsync(new NavigationPage(new ContentPage
            {
                Title = "History", Content = new ScrollView { Content = content }
            }));
        }
        catch (FamilyApiException ex) { var copied = await CopyApiErrorToClipboardAsync(ex);
            _status.Text = copied
                ? $"{UserErrorMessage.From(ex)} (full error details copied to clipboard)"
                : $"{UserErrorMessage.From(ex)} (clipboard copy failed; please retry)"; }
        catch (Exception ex)
        {
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _status.Text = copied ? "Could not load request history. Error details copied to clipboard."
                : "Could not load request history. Tap Copy error details to retry.";
        }
    }

    private async Task AnswerQuestionAsync(Guid requestId, Guid questionId, string prompt)
    {
        var answer = await DisplayPromptAsync("Request information", prompt, "Send answer", "Cancel",
            maxLength: 1000);
        if (string.IsNullOrWhiteSpace(answer)) return;
        try
        {
            await _api.AnswerQuestionAsync(requestId, questionId, answer.Trim());
            await LoadAsync();
        }
        catch (FamilyApiException ex) { var copied = await CopyApiErrorToClipboardAsync(ex);
            _status.Text = copied
                ? $"{UserErrorMessage.From(ex)} (full error details copied to clipboard)"
                : $"{UserErrorMessage.From(ex)} (clipboard copy failed; please retry)"; }
        catch (Exception ex)
        {
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _status.Text = copied ? "Could not send that answer. Error details copied to clipboard."
                : "Could not send that answer. Tap Copy error details to retry.";
        }
    }

    private string FormatRequestStatusForMember(string status)
    {
        var isChildMember = string.Equals(_currentRole, "Child", StringComparison.OrdinalIgnoreCase);
        return status switch
        {
            "Draft" => isChildMember ? "Not sent yet" : "Draft",
            "Submitted" or "PendingApproval" or "UnderReview" => isChildMember ? "Waiting for your family" : "Waiting for review",
            "WaitingForInformation" => isChildMember ? "Your family has a question" : "Needs your answer",
            "ConditionallyApproved" => isChildMember ? "Approved with a few steps" : "Approved with conditions",
            "Approved" => "Approved",
            "Denied" => isChildMember ? "Not approved" : "Declined",
            "Completed" => "Done",
            "Cancelled" => "Cancelled",
            _ => status
        };
    }

    private bool IsKnownMemberRole =>
        string.Equals(_currentRole, "Owner", StringComparison.OrdinalIgnoreCase)
        || string.Equals(_currentRole, "Adult", StringComparison.OrdinalIgnoreCase)
        || string.Equals(_currentRole, "Teen", StringComparison.OrdinalIgnoreCase)
        || string.Equals(_currentRole, "Child", StringComparison.OrdinalIgnoreCase);

    private static bool IsHistoryStatus(string? status) =>
        status is "Completed" or "Cancelled" or "Denied";

    private void UpdateTabs()
    {
        _mineButton.Opacity = !_showQueue && !_showIncoming && !_showHistory ? 1 : 0.65;
        _incomingButton.Opacity = _showIncoming ? 1 : 0.65;
        _queueButton.Opacity = _showQueue ? 1 : 0.65;
        _historyButton.Opacity = _showHistory ? 1 : 0.65;
    }

    private async Task AddRequestAsync(FamilyRequestDto request)
    {
        var stack = new VerticalStackLayout { Spacing = 7 };
        var title = new Label { Text = request.Title, FontSize = 17, FontAttributes = FontAttributes.Bold };
        title.SetDynamicResource(VisualElement.StyleProperty, "TextBodyStrong");
        stack.Children.Add(title);

        var isChildMember = string.Equals(_currentRole, "Child", StringComparison.OrdinalIgnoreCase);
        var recipientName = request.RecipientName
            ?? (request.RecipientMemberId is Guid rid && _memberNames.TryGetValue(rid, out var knownRecipient) ? knownRecipient : null);
        var reviewerName = request.CurrentApproverName
            ?? (request.CurrentApproverMemberId is Guid aid && _memberNames.TryGetValue(aid, out var knownReviewer) ? knownReviewer : null);
        var metaParts = new List<string> { request.Type, FormatRequestStatusForMember(request.Status) };
        metaParts.AddRange(RequestIdentityLabelPolicy.Describe(
            request.RequesterMemberId, request.RequesterName,
            request.RecipientMemberId, recipientName,
            request.CurrentApproverMemberId, reviewerName,
            _currentMemberId, isChildMember));
        if (request.Amount is not null) metaParts.Add(request.Amount.Value.ToString("C"));
        var meta = new Label { Text = string.Join(" · ", metaParts), FontSize = 13 };
        meta.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        stack.Children.Add(meta);

        if (!string.IsNullOrWhiteSpace(request.Summary))
        {
            var summary = new Label { Text = request.Summary, FontSize = 14, LineBreakMode = LineBreakMode.WordWrap };
            summary.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
            stack.Children.Add(summary);
        }
        if (!string.IsNullOrWhiteSpace(request.DenialReason))
        {
            var denial = new Label { Text = $"Reason: {request.DenialReason}", FontSize = 13 };
            denial.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
            stack.Children.Add(denial);
        }

        if (request.Answers is { Count: > 0 })
        {
            var answersHeading = new Label { Text = isChildMember ? "What I asked for" : "Request details", FontAttributes = FontAttributes.Bold, FontSize = 14 };
            answersHeading.SetDynamicResource(VisualElement.StyleProperty, "TextBodyStrong");
            stack.Children.Add(answersHeading);
            foreach (var answer in request.Answers.Where(pair => pair.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)))
            {
                var answerText = answer.Value.ValueKind == JsonValueKind.True ? "Yes"
                    : answer.Value.ValueKind == JsonValueKind.False ? "No" : answer.Value.ToString();
                if (string.IsNullOrWhiteSpace(answerText)) continue;
                var detailLine = new Label { Text = $"{SplitAnswerKey(answer.Key)}: {answerText}", FontSize = 13, LineBreakMode = LineBreakMode.WordWrap };
                detailLine.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
                stack.Children.Add(detailLine);
            }
        }

        if (!_showQueue && request.Status is "Draft" or "WaitingForInformation")
        {
            var editDraft = new Button { Text = "Edit draft", FontSize = 13, HorizontalOptions = LayoutOptions.Start };
            editDraft.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
            editDraft.Clicked += async (_, _) =>
            {
                try
                {
                    var type = (await _api.GetTypesAsync()).FirstOrDefault(x => string.Equals(x.Code, request.Type, StringComparison.OrdinalIgnoreCase));
                    if (type is null) { _status.Text = "The original request type is no longer available."; return; }
                    await ShowCreateRequestFormAsync(type, request);
                }
                catch (Exception ex)
                {
                    var copied = await CopyApiErrorToClipboardAsync(ex);
                    _status.Text = copied ? "Could not open the draft editor. Error details copied to clipboard."
                        : "Could not open the draft editor. Clipboard copy failed.";
                }
            };
            stack.Children.Add(editDraft);
        }

        foreach (var question in request.PendingQuestions ?? Enumerable.Empty<PendingRequestQuestionDto>())
        {
            var prompt = new Label { Text = $"Question: {question.QuestionText}", FontSize = 14 };
            prompt.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
            stack.Children.Add(prompt);
            if (question.IsAnswered)
            {
                var answer = new Label { Text = $"Answer: {question.Answer}", FontSize = 13 };
                answer.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
                stack.Children.Add(answer);
            }
            else if (!_showQueue)
            {
                var answerButton = new Button { Text = "Answer question", FontSize = 13, HorizontalOptions = LayoutOptions.Start };
                answerButton.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
                answerButton.Clicked += async (_, _) => await AnswerQuestionAsync(request.Id, question.Id, question.QuestionText);
                stack.Children.Add(answerButton);
            }
        }

        if (_showQueue && request.Status is "Submitted" or "PendingApproval" or "UnderReview" or "WaitingForInformation")
        {
            var askButton = new Button { Text = "Ask a question", FontSize = 13, HorizontalOptions = LayoutOptions.Start };
            askButton.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
            askButton.Clicked += async (_, _) => await AskQuestionAsync(request.Id);
            stack.Children.Add(askButton);
        }

        if (request.Status == "ConditionallyApproved")
        {
            try
            {
                var conditions = await _api.GetConditionsAsync(request.Id);
                foreach (var condition in conditions)
                {
                    var conditionLabel = new Label
                    {
                        Text = $"{condition.Name} · {condition.Status}" + (string.IsNullOrWhiteSpace(condition.Description) ? "" : $"\n{condition.Description}"),
                        FontSize = 13
                    };
                    conditionLabel.SetDynamicResource(VisualElement.StyleProperty, "TextBody");
                    stack.Children.Add(conditionLabel);
                    if (condition.Status == "Pending" && !_showQueue)
                    {
                        var satisfy = new Button { Text = "Mark condition complete", FontSize = 13, HorizontalOptions = LayoutOptions.Start };
                        satisfy.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
                        satisfy.Clicked += async (_, _) =>
                        {
                            try { await _api.SatisfyConditionAsync(condition.Id); await LoadAsync(); }
                            catch (FamilyApiException ex) { var copied = await CopyApiErrorToClipboardAsync(ex);
            _status.Text = copied
                ? $"{UserErrorMessage.From(ex)} (full error details copied to clipboard)"
                : $"{UserErrorMessage.From(ex)} (clipboard copy failed; please retry)"; }
                            catch (Exception ex)
                            {
                                var copied = await CopyApiErrorToClipboardAsync(ex);
                                _status.Text = copied ? "Could not update that condition. Error details copied to clipboard."
                                    : "Could not update that condition. Tap Copy error details to retry.";
                            }
                        };
                        stack.Children.Add(satisfy);
                    }
                }
            }
            catch (Exception) { /* Keep the request visible if condition details are temporarily unavailable. */ }
        }

        if (_showQueue && request.Status is "Submitted" or "PendingApproval" or "UnderReview" or "WaitingForInformation")
        {
            try
            {
                var policy = await _api.GetPolicyAsync(request.Id);
                var policyLabel = new Label
                {
                    Text = $"Approval guidance: {policy.Explanation}",
                    FontSize = 12,
                    LineBreakMode = LineBreakMode.WordWrap
                };
                policyLabel.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
                stack.Children.Add(policyLabel);
                if ((!policy.IsAllowed || policy.RequiresOwner) && string.Equals(_currentRole, "Owner", StringComparison.OrdinalIgnoreCase))
                {
                    var overrideActions = new FlexLayout { Wrap = FlexWrap.Wrap, Direction = FlexDirection.Row };
                    var overrideApprove = new Button { Text = "Owner override · approve", FontSize = 12 };
                    overrideApprove.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
                    overrideApprove.Clicked += async (_, _) => await ExecuteAsync(request.Id, "override-approve");
                    var overrideDeny = new Button { Text = "Owner override · deny", FontSize = 12 };
                    overrideDeny.SetDynamicResource(VisualElement.StyleProperty, "FoDangerButtonStyle");
                    overrideDeny.Clicked += async (_, _) => await ExecuteAsync(request.Id, "override-deny");
                    overrideActions.Children.Add(overrideApprove);
                    overrideActions.Children.Add(overrideDeny);
                    stack.Children.Add(overrideActions);
                }
            }
            catch (Exception) { /* The request remains actionable if policy evaluation is unavailable. */ }
        }

        var actions = new FlexLayout { Wrap = FlexWrap.Wrap, Direction = FlexDirection.Row };
        foreach (var action in ActionsFor(request.Status, _showQueue))
        {
            var button = new Button { Text = action.Label, FontSize = 13, Margin = new Thickness(0, 0, 8, 0) };
            var buttonStyle = action.Name is "deny" or "cancel"
                ? "FoDangerButtonStyle"
                : action.Primary ? "FoPrimaryButtonStyle" : "FoSecondaryButtonStyle";
            button.SetDynamicResource(VisualElement.StyleProperty, buttonStyle);
            button.Clicked += async (_, _) => await ExecuteAsync(request.Id, action.Name);
            actions.Children.Add(button);
        }
        if (actions.Children.Count > 0) stack.Children.Add(actions);

        var historyButton = new Button { Text = "View history", FontSize = 13, HorizontalOptions = LayoutOptions.Start };
        historyButton.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        historyButton.Clicked += async (_, _) => await ShowHistoryAsync(request.Id, request.Title);
        stack.Children.Add(historyButton);

        if (request.ExecutionPlanId.HasValue)
        {
            var reviewPlan = new Button { Text = "Review execution plan", FontSize = 13 };
            reviewPlan.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
            reviewPlan.Clicked += async (_, _) => await ShowExecutionPlanAsync(request, false);
            stack.Children.Add(reviewPlan);
        }
        else if (request.Status is "Approved" or "Executable")
        {
            var generatePlan = new Button { Text = "Prepare execution plan", FontSize = 13 };
            generatePlan.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
            generatePlan.Clicked += async (_, _) => await ShowExecutionPlanAsync(request, true);
            stack.Children.Add(generatePlan);
        }

        var border = new Border { Padding = 14, Content = stack };
        border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        _items.Children.Add(border);
    }

    private static string SplitAnswerKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return "Detail";
        return char.ToUpperInvariant(key[0]) + string.Concat(key.Skip(1).Select(ch => char.IsUpper(ch) ? " " + ch : ch.ToString()));
    }

    private static IReadOnlyList<(string Name, string Label, bool Primary)> ActionsFor(string status, bool queue)
    {
        if (queue && status is "Submitted" or "PendingApproval" or "UnderReview" or "WaitingForInformation")
            return new[] { ("approve", "Approve", true), ("conditional-approve", "Approve with condition", false), ("deny", "Deny", false) };
        if (queue && status == "ConditionallyApproved")
            return new[] { ("add-condition", "Add condition", false), ("deny", "Reject request", false) };
        if (!queue && status is "Draft" or "WaitingForInformation")
            return new[] { ("submit", "Submit / resubmit", true), ("cancel", "Withdraw", false) };
        if (!queue && status is "Submitted" or "PendingApproval" or "UnderReview" or "WaitingForInformation")
            return new[] { ("cancel", "Withdraw", false) };
        return Array.Empty<(string, string, bool)>();
    }

    private async Task ExecuteAsync(Guid id, string action)
    {
        _status.Text = "Saving request update…";
        try
        {
            FamilyRequestDto? updatedRequest = null;
            if (action is "conditional-approve" or "add-condition")
            {
                var name = await DisplayPromptAsync("Add an approval condition", "What must happen before this request is fully approved?",
                    "Continue", "Cancel", maxLength: 120);
                if (string.IsNullOrWhiteSpace(name)) return;
                var description = await DisplayPromptAsync("Condition details", "Add details (optional)",
                    "Save condition", "Cancel", maxLength: 500);
                if (description is null) return;
                var existingConditions = action == "add-condition"
                    ? await _api.GetConditionsAsync(id)
                    : new List<RequestConditionDto>();
                var logicGroup = existingConditions.Count > 0
                    ? existingConditions[0].LogicGroup
                    : await DisplayActionSheet("How should multiple conditions work?", "Cancel", null,
                        "All conditions must be met", "Any one condition is enough");
                if (logicGroup == "Cancel" || logicGroup is null) return;
                logicGroup = logicGroup.StartsWith("Any", StringComparison.Ordinal) ? "Any" : "All";
                if (action == "conditional-approve")
                    updatedRequest = await _api.RunActionAsync(id, action);
                await _api.CreateConditionAsync(id, name.Trim(), description.Trim(), logicGroup);
            }
            else if (action is "override-approve" or "override-deny")
            {
                var approve = action == "override-approve";
                var reason = await DisplayPromptAsync("Owner policy override",
                    approve ? "Optional reason for approving this request." : "Why is this request being denied?",
                    "Continue", "Cancel", maxLength: 500);
                if (reason is null) return;
                updatedRequest = await _api.OverridePolicyAsync(id, approve,
                    string.IsNullOrWhiteSpace(reason) ? null : reason.Trim());
            }
            else if (action == "deny")
            {
                var reason = await DisplayPromptAsync("Reject request", "Why is this request not approved?",
                    "Reject", "Cancel", maxLength: 500);
                if (reason is null) return;
                await _api.RunActionAsync(id, action, string.IsNullOrWhiteSpace(reason) ? "Not approved" : reason.Trim());
            }
            else
                updatedRequest = await _api.RunActionAsync(id, action);

            // The mutation response is the first source of truth. Do not
            // silently refresh and mask a server-side no-op transition.
            var expectedStatus = action switch
            {
                "submit" => "Submitted",
                "approve" => "Approved",
                "conditional-approve" => "ConditionallyApproved",
                "deny" => "Denied",
                "cancel" => "Cancelled",
                "override-approve" => "Approved",
                "override-deny" => "Denied",
                _ => null
            };
            if (expectedStatus is not null &&
                (updatedRequest is null ||
                 !string.Equals(updatedRequest.Status, expectedStatus, StringComparison.Ordinal)))
            {
                var actualStatus = updatedRequest?.Status ?? "no response";
                throw new InvalidOperationException(
                    $"The server returned request status '{actualStatus}' after '{action}'; expected '{expectedStatus}'.");
            }

            if (updatedRequest is not null)
                _status.Text = $"Request updated · {updatedRequest.Status}.";
            await LoadAsync();
        }
        catch (FamilyApiException ex)
        {
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _status.Text = copied
                ? $"{UserErrorMessage.From(ex)} (full error details copied to clipboard)"
                : $"{UserErrorMessage.From(ex)} (clipboard copy failed; please retry)";
        }
        catch (Exception ex)
        {
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _status.Text = copied
                ? "The request could not be updated. Error details copied to clipboard."
                : "The request could not be updated. Tap Copy error details to retry.";
        }
    }

    private async Task ShowExecutionPlanAsync(FamilyRequestDto request, bool generate)
    {
        _status.Text = generate ? "Preparing execution plan…" : "Loading execution plan…";
        try
        {
            var plan = generate
                ? await _api.GenerateExecutionPlanAsync(request.Id)
                : request.ExecutionPlanId.HasValue
                    ? await _api.GetExecutionPlanAsync(request.ExecutionPlanId.Value)
                    : throw new InvalidOperationException("This request has no execution plan.");

            var content = new VerticalStackLayout { Padding = 20, Spacing = 14 };
            var heading = new Label { Text = "Review execution plan", FontSize = 23, FontAttributes = FontAttributes.Bold };
            heading.SetDynamicResource(VisualElement.StyleProperty, "TextDisplay");
            content.Children.Add(heading);
            content.Children.Add(new Label { Text = $"Request: {request.Title}", FontSize = 14 });
            var planStatus = new Label { Text = $"Status: {plan.Status}", FontSize = 13 };
            planStatus.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
            content.Children.Add(planStatus);

            var switches = new Dictionary<Guid, Switch>();
            foreach (var item in plan.Items)
            {
                var toggle = new Switch { IsToggled = item.IsSelected, HorizontalOptions = LayoutOptions.End };
                var title = new Label { Text = item.Title, FontAttributes = FontAttributes.Bold, FontSize = 15 };
                var type = new Label { Text = item.Type, FontSize = 12 };
                type.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
                var row = new VerticalStackLayout { Spacing = 3 };
                var itemHeader = new Grid
                {
                    ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                    Children = { title, toggle }
                };
                Grid.SetColumn(toggle, 1);
                row.Children.Add(itemHeader);
                row.Children.Add(type);
                if (item.ResultingEntityId.HasValue)
                {
                    var result = new Label { Text = $"Created · {item.ResultingEntityId.Value}", FontSize = 11 };
                    result.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
                    row.Children.Add(result);
                }
                var border = new Border { Padding = 12, Content = row };
                border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
                content.Children.Add(border);
                switches[item.Id] = toggle;
                if (plan.Status == "Committed") toggle.IsEnabled = false;
            }

            var message = new Label { FontSize = 13 };
            message.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
            content.Children.Add(message);
            var cancel = new Button { Text = plan.Status == "Committed" ? "Close" : "Not now" };
            cancel.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
            cancel.Clicked += async (_, _) => await Navigation.PopModalAsync();
            var buttons = new HorizontalStackLayout { Spacing = 10, Children = { cancel } };

            if (plan.Status != "Committed")
            {
                var commit = new Button { Text = "Create selected items" };
                commit.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
                commit.Clicked += async (_, _) =>
                {
                    var deselected = switches.Where(pair => !pair.Value.IsToggled).Select(pair => pair.Key).ToList();
                    if (switches.All(pair => !pair.Value.IsToggled))
                    {
                        message.Text = "Select at least one item to continue.";
                        return;
                    }
                    commit.IsEnabled = false;
                    message.Text = "Creating selected tasks…";
                    try
                    {
                        var committed = await _api.CommitExecutionPlanAsync(plan.Id, deselected);
                        planStatus.Text = $"Status: {committed.Status}";
                        foreach (var pair in switches) pair.Value.IsEnabled = false;
                        message.Text = $"{committed.Items.Count(i => i.ResultingEntityId.HasValue)} task(s) created. Your plan is saved.";
                        commit.IsVisible = false;
                        cancel.Text = "Done";
                    }
                    catch (FamilyApiException ex)
                    {
                        var copied = await CopyApiErrorToClipboardAsync(ex);
                        message.Text = copied ? $"{UserErrorMessage.From(ex)} (details copied to clipboard)" : $"{UserErrorMessage.From(ex)} (clipboard copy failed)";
                        commit.IsEnabled = true;
                    }
                    catch (Exception ex)
                    {
                        var copied = await CopyApiErrorToClipboardAsync(ex);
                        message.Text = copied ? "Could not create the selected items. Error details copied to clipboard."
                            : "Could not create the selected items. Clipboard copy failed.";
                        commit.IsEnabled = true;
                    }
                };
                buttons.Children.Add(commit);
            }
            else
            {
                message.Text = $"{plan.Items.Count(i => i.ResultingEntityId.HasValue)} task(s) were created from this plan.";
            }

            content.Children.Add(buttons);
            var page = new ContentPage { Title = "Execution plan", Content = new ScrollView { Content = content } };
            await Navigation.PushModalAsync(new NavigationPage(page));
            _status.Text = "Execution plan ready.";
        }
        catch (FamilyApiException ex)
        {
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _status.Text = copied
                ? $"{UserErrorMessage.From(ex)} (full error details copied to clipboard)"
                : $"{UserErrorMessage.From(ex)} (clipboard copy failed; please retry)";
        }
        catch (Exception ex)
        {
            var copied = await CopyApiErrorToClipboardAsync(ex);
            _status.Text = copied
                ? (ex is InvalidOperationException ? $"{UserErrorMessage.From(ex)} (details copied to clipboard)" : "Could not open the execution plan. Error details copied to clipboard.")
                : "Could not open the execution plan. Tap Copy error details to retry.";
        }
    }

    private void AddCard(string title, string detail)
    {
        var stack = new VerticalStackLayout { Spacing = 5, Children = { Ui.Heading(title), Ui.Body(detail) } };
        _items.Children.Add(Ui.ListCard(stack, "muted"));
    }
    private async Task<bool> CopyApiErrorToClipboardAsync(Exception exception)
    {
        _lastErrorDetails = exception.ToString();
        _copyErrorButton.IsVisible = true;
        return await ErrorClipboard.TryCopyTextAsync(_lastErrorDetails);
    }


}
