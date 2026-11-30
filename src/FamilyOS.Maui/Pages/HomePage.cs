using System.Text.Json;
using FamilyOS.Maui.Services;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Storage;

namespace FamilyOS.Maui.Pages;

/// <summary>
/// Home command center: crest header (logo + Edit), presence, STATUS, module grid.
/// Edit mode lets the user drag modules into a preferred order (saved on device).
/// </summary>
public sealed class HomePage : ContentPage
{
    private const string ModuleOrderPrefsKey = "home.moduleOrder.v1";

    private readonly PulseApiClient _pulseApi;
    private readonly FamilyApiClient _familyApi;
    private readonly KeycloakAuthService _auth;
    private readonly PulseRefreshSignal _pulseRefresh;

    private readonly Label _greeting = new()
    {
        FontSize = 26,
        FontAttributes = FontAttributes.Bold,
        LineBreakMode = LineBreakMode.WordWrap
    };
    private readonly Label _roleHint = new() { FontSize = 13, LineBreakMode = LineBreakMode.WordWrap };
    private readonly VerticalStackLayout _nextUpHost = new() { Spacing = 8 };
    private readonly Grid _statsGrid = new()
    {
        ColumnDefinitions =
        {
            new ColumnDefinition(GridLength.Star),
            new ColumnDefinition(GridLength.Star),
            new ColumnDefinition(GridLength.Star),
            new ColumnDefinition(GridLength.Star)
        },
        ColumnSpacing = 8
    };
    private readonly Grid _moduleGrid = new()
    {
        ColumnDefinitions = { new ColumnDefinition(GridLength.Star) },
        RowSpacing = 10
    };
    private readonly HorizontalStackLayout _members = new() { Spacing = 12 };
    private readonly Button _editToggle = new()
    {
        Text = "All features",
        FontSize = 14,
        Padding = new Thickness(14, 6),
        HeightRequest = 36,
        VerticalOptions = LayoutOptions.Center,
        HorizontalOptions = LayoutOptions.End,
        BackgroundColor = Colors.Transparent,

    };
    private readonly Label _editHint = new()
    {
        Text = "Drag modules to reorder. Your layout is saved on this device.",
        FontSize = 12,
        IsVisible = false,
        LineBreakMode = LineBreakMode.WordWrap
    };

    private bool _editMode;
    private bool _loading;
    private bool _headerApplied;
    private FamilyDto? _family;
    private List<ModuleDef> _modules = [];
    private string? _dragKey;
    private string? _expandedGroupKey;

    private static readonly ModuleDef[] DefaultModules =
    [
        new("tasks", "Tasks", "Assigned work", nameof(TasksPage), "☑"),
        new("requests", "Requests", "Approvals", nameof(RequestsPage), "▤"),
        new("budget", "Budget", "Accounts & bills", nameof(BudgetPage), "$"),
        new("calendar", "Calendar", "Coming up", nameof(CalendarPage), "▦"),
        new("family", "Family", "Household", "//family", "♧"),
        new("meals", "Meals", "Plan & shop", nameof(MealsPage), "◉"),
        new("map", "Map", "Locations", "//map", "⌖"),
        new("recipes", "Recipes", "Family recipes", nameof(RecipesPage), "♨"),
        new("ingredients", "Ingredients", "Pantry & ingredients", nameof(IngredientsPage), "✿"),
        new("shopping", "Shopping", "Shopping lists", nameof(ShoppingPage), "🛒"),
        new("chat", "Chat", "Family conversations", nameof(ChatPage), "☏"),
        new("notifications", "Notifications", "Updates & alerts", nameof(NotificationsPage), "◉"),
        new("outcomes", "Outcomes", "Goals & progress", nameof(OutcomesPage), "✧"),
        new("location", "Location", "Location sharing", nameof(LocationPage), "⌖"),
        new("checkins", "Check-ins", "Family check-ins", nameof(CheckInsPage), "✓"),
        new("sos", "Emergency SOS", "Urgent help", nameof(EmergencySosPage), "⚕"),
        new("places", "Saved Places", "Important places", nameof(SavedPlacesPage), "⚑"),
        new("settings", "Settings", "FamilyOS preferences", nameof(SettingsPage), "⚙")
    ];

    public HomePage(
        PulseApiClient pulseApi,
        FamilyApiClient familyApi,
        KeycloakAuthService auth,
        PulseRefreshSignal pulseRefresh)
    {
        _pulseApi = pulseApi;
        _familyApi = familyApi;
        _auth = auth;
        _pulseRefresh = pulseRefresh;
        _pulseRefresh.RefreshRequested += OnPulseRefreshRequested;

        Title = "Home";
        _greeting.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        _roleHint.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        _editHint.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        _editToggle.SetDynamicResource(Button.TextColorProperty, "AccentPrimary");
        _editToggle.Clicked += async (_, _) => await OpenFeaturePickerAsync();

        _modules = LoadModuleOrder();
        Content = BuildShell();
    }

    /// <summary>Logo left + Edit right in the Shell nav bar. Safe to call repeatedly.</summary>
    public void ApplyShellHeader()
    {
        try
        {
            // Re-adding the same Button instance throws (already has a parent).
            if (_headerApplied && Shell.GetTitleView(this) is not null && _editToggle.Parent is not null)
            {
                _editToggle.Text = "All features";
                return;
            }

            if (_editToggle.Parent is Layout existingParent)
            {
                existingParent.Children.Remove(_editToggle);
            }
            else if (_editToggle.Parent is Grid g)
            {
                g.Children.Remove(_editToggle);
            }

            var logo = new Image
            {
                Source = ImageSource.FromFile("familyos_wordmark.png"),
                Aspect = Aspect.AspectFit,
                WidthRequest = 180,
                HeightRequest = 40,
                HorizontalOptions = LayoutOptions.Start,
                VerticalOptions = LayoutOptions.Center
            };

            var header = new Grid
            {
                Padding = new Thickness(8, 0, 8, 0),
                HeightRequest = 52,
                
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto)
                },
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Center
            };
            header.SetDynamicResource(Grid.BackgroundColorProperty, "BgSurface");
            header.Add(logo, 0, 0);
            header.Add(_editToggle, 1, 0);

            Shell.SetTitleView(this, header);
            _headerApplied = true;
            _editToggle.Text = "All features";
        }
        catch
        {
            // Never let chrome failure take down the page.
            _headerApplied = false;
        }
    }

    private View BuildShell()
    {
        var scan = new BoxView { HeightRequest = 2, Opacity = 0.9, Margin = new Thickness(0, 2, 0, 0) };
        scan.SetDynamicResource(BoxView.ColorProperty, "AccentPrimary");

        var membersScroll = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
            HeightRequest = 76,
            Content = _members
        };

        var pageBody = new VerticalStackLayout
        {
            Padding = new Thickness(16, 8, 16, 28),
            Spacing = 14,
            Children =
            {
                scan,
                membersScroll,
                BuildStatusPanel(),
                _statsGrid,
                SectionLabel("EXPLORE FAMILYOS"),
                _editHint,
                _moduleGrid
            }
        };

        return new RefreshView
        {
            Content = new ScrollView { Content = pageBody },
            Command = new Command(async () => await LoadAsync())
        };
    }

    private View BuildStatusPanel()
    {
        var eyebrow = new Label
        {
            Text = "STATUS",
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            CharacterSpacing = 1.6
        };
        eyebrow.SetDynamicResource(Label.TextColorProperty, "AccentGlow");

        var body = new VerticalStackLayout
        {
            Spacing = 8,
            Children = { eyebrow, _greeting, _roleHint, _nextUpHost }
        };

        var rail = new BoxView { WidthRequest = 4 };
        rail.SetDynamicResource(BoxView.ColorProperty, "AccentPrimary");

        var inner = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 12
        };
        inner.Add(rail, 0, 0);
        inner.Add(body, 1, 0);

        var border = new Border
        {
            Padding = new Thickness(14, 14),
            StrokeThickness = 1,
            Content = inner
        };
        border.SetDynamicResource(Border.BackgroundColorProperty, "BgSurface");
        border.SetDynamicResource(Border.StrokeProperty, "BorderSubtle");
        border.StrokeShape = new RoundRectangle { CornerRadius = 16 };
        return border;
    }

    private static Label SectionLabel(string text)
    {
        var label = new Label
        {
            Text = text,
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            CharacterSpacing = 1.4,
            Margin = new Thickness(2, 4, 0, 0)
        };
        label.SetDynamicResource(Label.TextColorProperty, "AccentGlow");
        return label;
    }

    private void OnPulseRefreshRequested(object? sender, EventArgs e) =>
        MainThread.BeginInvokeOnMainThread(async () => await LoadAsync());

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        ApplyShellHeader();
        if (!_loading)
            await LoadAsync();
    }

    private void ToggleEditMode()
    {
        _editMode = !_editMode;
        _editToggle.Text = _editMode ? "Done" : "Edit";
        _editHint.IsVisible = _editMode;
        if (!_editMode)
            SaveModuleOrder();
        BindModules();
    }

    private async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            if (string.IsNullOrWhiteSpace(await _auth.GetAccessTokenAsync()))
            {
                ShowSignedOut();
                return;
            }

            var pulse = await _pulseApi.GetPulseAsync();
            try { _family = await _familyApi.GetMyFamilyAsync(); }
            catch { _family = null; }

            BindMembers(_family);
            _greeting.Text = LocalGreeting(pulse.Greeting);
            _roleHint.Text = pulse.RoleHint ?? "Your household at a glance.";
            BindNextUp(pulse);
            BindStats(pulse);
            BindModules();
        }
        catch (Exception ex)
        {
            _greeting.Text = "Could not load pulse";
            _roleHint.Text = ex.Message;
        }
        finally
        {
            _loading = false;
        }
    }

    private void ShowSignedOut()
    {
        _greeting.Text = "Sign in to open Family OS";
        _roleHint.Text = "Your household command center.";
        _nextUpHost.Children.Clear();
        _statsGrid.Children.Clear();
        _moduleGrid.Children.Clear();
        _members.Children.Clear();
    }

    private void BindMembers(FamilyDto? family)
    {
        _members.Children.Clear();
        if (family is null) return;
        foreach (var member in family.Members.Where(m => m.IsActive).OrderBy(m => m.DisplayName))
            _members.Children.Add(BuildMemberChip(member, family.CurrentMemberId == member.Id));
    }

    private View BuildMemberChip(FamilyMemberDto member, bool isSelf)
    {
        var initials = string.Join("", member.DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p[0]).Take(2)).ToUpperInvariant();
        if (string.IsNullOrEmpty(initials)) initials = "?";

        var avatar = new Border
        {
            WidthRequest = 40,
            HeightRequest = 40,
            StrokeThickness = isSelf ? 2 : 1,
            Content = new Label
            {
                Text = initials,
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            }
        };
        avatar.SetDynamicResource(Border.BackgroundColorProperty, "BgElevated");
        avatar.SetDynamicResource(Border.StrokeProperty, isSelf ? "AccentPrimary" : "BorderSubtle");
        avatar.StrokeShape = new RoundRectangle { CornerRadius = 20 };

        var name = new Label
        {
            Text = isSelf ? "You" : FirstName(member.DisplayName),
            FontSize = 11,
            HorizontalTextAlignment = TextAlignment.Center,
            LineBreakMode = LineBreakMode.TailTruncation,
            WidthRequest = 56
        };
        name.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        return new VerticalStackLayout
        {
            Spacing = 4,
            HorizontalOptions = LayoutOptions.Center,
            Children = { avatar, name }
        };
    }

    private void BindNextUp(PulseDto pulse)
    {
        _nextUpHost.Children.Clear();
        if (pulse.NextAction is null) return;

        var title = new Label
        {
            Text = pulse.NextAction.Title,
            FontSize = 16,
            FontAttributes = FontAttributes.Bold
        };
        title.SetDynamicResource(Label.TextColorProperty, "TextPrimary");

        var sub = new Label
        {
            Text = pulse.NextAction.Subtitle ?? pulse.NextAction.DueLabel ?? pulse.NextAction.Kind,
            FontSize = 12
        };
        sub.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var cta = new Button
        {
            Text = pulse.NextAction.PrimaryAction,
            FontSize = 13,
            HeightRequest = 36,
            Padding = new Thickness(14, 0),
            HorizontalOptions = LayoutOptions.Start
        };
        cta.SetDynamicResource(Button.BackgroundColorProperty, "AccentPrimary");
        cta.SetDynamicResource(Button.TextColorProperty, "TextOnAccent");
        cta.CornerRadius = 18;
        var action = pulse.NextAction;
        cta.Clicked += async (_, _) => await OpenNextActionAsync(action);

        _nextUpHost.Children.Add(new Label
        {
            Text = "NEXT UP",
            FontSize = 10,
            FontAttributes = FontAttributes.Bold,
            CharacterSpacing = 1.2,
            TextColor = Color.FromArgb("#22D3EE")
        });
        _nextUpHost.Children.Add(title);
        _nextUpHost.Children.Add(sub);
        _nextUpHost.Children.Add(cta);
    }

    private void BindStats(PulseDto pulse)
    {
        _statsGrid.Children.Clear();
        var h = pulse.Household;
        AddStat(0, "Approvals", h.RequestsAwaitingApproval.ToString());
        AddStat(1, "Due today", h.TasksDueToday.ToString());
        AddStat(2, "Accept", h.TasksNeedingAcceptance.ToString());
        AddStat(3, "Up next", pulse.ComingUp.Count.ToString());
    }

    private void AddStat(int col, string label, string value)
    {
        var v = new Label { Text = value, FontSize = 18, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center };
        v.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var l = new Label { Text = label, FontSize = 10, HorizontalTextAlignment = TextAlignment.Center };
        l.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        var box = new Border
        {
            Padding = new Thickness(6, 10),
            StrokeThickness = 1,
            Content = new VerticalStackLayout { Spacing = 2, Children = { v, l } }
        };
        box.SetDynamicResource(Border.BackgroundColorProperty, "BgSurface");
        box.SetDynamicResource(Border.StrokeProperty, "BorderSubtle");
        box.StrokeShape = new RoundRectangle { CornerRadius = 12 };
        _statsGrid.Add(box, col, 0);
    }

    private void BindModules()
    {
        _moduleGrid.Children.Clear();
        _moduleGrid.RowDefinitions.Clear();

        // Keep the home screen focused on five understandable destinations.
        // Individual features remain available inside each category and through All features.
        var groups = new[]
        {
            new ModuleGroup("daily", "Daily life", "Tasks, requests & calendar", "☑",
                new[] { "tasks", "requests", "calendar" }),
            new ModuleGroup("family", "Family", "People, conversations & check-ins", "♧",
                new[] { "family", "chat", "checkins", "outcomes" }),
            new ModuleGroup("home", "Home & meals", "Meals, recipes & shopping", "⌂",
                new[] { "meals", "recipes", "ingredients", "shopping" }),
            new ModuleGroup("places", "Places", "Map, location & saved places", "⌖",
                new[] { "map", "location", "places" }),
            new ModuleGroup("safety", "Alerts & safety", "Notifications & emergency help", "♡",
                new[] { "notifications", "sos" })
        };

        for (var i = 0; i < groups.Length; i++)
        {
            var row = i;
            if (row >= _moduleGrid.RowDefinitions.Count)
                _moduleGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            _moduleGrid.Add(BuildCategoryCard(groups[i]), 0, row);
        }
    }

    private View BuildCategoryCard(ModuleGroup group)
    {
        var features = _modules.Where(m => group.ModuleKeys.Contains(m.Key, StringComparer.OrdinalIgnoreCase)).ToList();
        var expanded = string.Equals(_expandedGroupKey, group.Key, StringComparison.OrdinalIgnoreCase);

        var icon = new Label
        {
            Text = group.Glyph, FontSize = 25, WidthRequest = 44, HeightRequest = 44,
            VerticalTextAlignment = TextAlignment.Center, HorizontalTextAlignment = TextAlignment.Center
        };
        icon.SetDynamicResource(Label.TextColorProperty, "AccentPrimary");

        var title = new Label { Text = group.Title, FontSize = 15, FontAttributes = FontAttributes.Bold };
        title.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var subtitle = new Label { Text = group.Subtitle, FontSize = 11, LineBreakMode = LineBreakMode.WordWrap };
        subtitle.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        var count = new Label
        {
            Text = expanded ? "⌃" : features.Count.ToString() + "  ›",
            FontSize = 13, VerticalTextAlignment = TextAlignment.Center
        };
        count.SetDynamicResource(Label.TextColorProperty, "AccentGlow");

        var header = new Grid
        {
            Padding = new Thickness(14, 10),
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 12
        };
        header.Add(icon, 0, 0);
        header.Add(new VerticalStackLayout
        {
            Spacing = 3, VerticalOptions = LayoutOptions.Center, Children = { title, subtitle }
        }, 1, 0);
        header.Add(count, 2, 0);

        var body = new VerticalStackLayout { Spacing = 0 };
        body.Children.Add(header);
        var headerTap = new TapGestureRecognizer();
        headerTap.Tapped += (_, _) =>
        {
            _expandedGroupKey = expanded ? null : group.Key;
            BindModules();
        };
        header.GestureRecognizers.Add(headerTap);

        if (expanded)
        {
            var divider = new BoxView { HeightRequest = 1, Opacity = 0.65 };
            divider.SetDynamicResource(BoxView.ColorProperty, "BorderSubtle");
            body.Children.Add(divider);
            foreach (var feature in features)
            {
                var action = new Button
                {
                    Text = "›   " + feature.Title, FontSize = 13, HeightRequest = 44,
                    Padding = new Thickness(18, 0), HorizontalOptions = LayoutOptions.Fill,
                    HorizontalTextAlignment = TextAlignment.Start, BackgroundColor = Colors.Transparent, CornerRadius = 0
                };
                action.SetDynamicResource(Button.TextColorProperty, "TextPrimary");
                action.Clicked += async (_, _) =>
                {
                    try { await Shell.Current.GoToAsync(feature.Route); }
                    catch { /* Route registration is handled by the shell. */ }
                };
                body.Children.Add(action);
            }
        }

        var card = new Border { StrokeThickness = 1, Content = body };
        card.SetDynamicResource(Border.BackgroundColorProperty, "BgSurface");
        card.SetDynamicResource(Border.StrokeProperty, expanded ? "AccentPrimary" : "BorderSubtle");
        card.StrokeShape = new RoundRectangle { CornerRadius = 18 };
        return card;
    }

    private async Task OpenFeaturePickerAsync()
    {
        var options = _modules.Select(m => m.Title).ToArray();
        var selected = await DisplayActionSheet("All features", "Cancel", null, options);
        var module = _modules.FirstOrDefault(m => string.Equals(m.Title, selected, StringComparison.Ordinal));
        if (module is not null)
        {
            try { await Shell.Current.GoToAsync(module.Route); }
            catch { /* Route registration is handled by the shell. */ }
        }
    }

    private View BuildModuleCard(ModuleDef mod, int index)
    {
        var t = new Label { Text = mod.Title, FontSize = 15, FontAttributes = FontAttributes.Bold };
        t.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var s = new Label { Text = mod.Subtitle, FontSize = 11 };
        s.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var icon = new Label
        {
            Text = mod.Glyph,
            FontSize = 25,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
            WidthRequest = 42,
            HeightRequest = 42
        };
        icon.SetDynamicResource(Label.TextColorProperty, "AccentGlow");

        var titleRow = new HorizontalStackLayout
        {
            Spacing = 10,
            Children =
            {
                icon,
                new VerticalStackLayout
                {
                    Spacing = 4,
                    Children = { t, s },
                    VerticalOptions = LayoutOptions.Center
                }
            }
        };

        var body = new VerticalStackLayout { Spacing = 6, Padding = new Thickness(14) };
        body.Children.Add(titleRow);

        if (_editMode)
        {
            var handle = new Label
            {
                Text = "⠿  Drag to move",
                FontSize = 11,
                HorizontalTextAlignment = TextAlignment.Center
            };
            handle.SetDynamicResource(Label.TextColorProperty, "AccentGlow");

            var up = new Button
            {
                Text = "↑",
                FontSize = 14,
                WidthRequest = 40,
                HeightRequest = 32,
                Padding = 0,
                IsEnabled = index > 0,
                BackgroundColor = Colors.Transparent,
                TextColor = Color.FromArgb("#45F3FF")
            };
            up.Clicked += (_, _) => MoveModule(index, index - 1);

            var down = new Button
            {
                Text = "↓",
                FontSize = 14,
                WidthRequest = 40,
                HeightRequest = 32,
                Padding = 0,
                IsEnabled = index < _modules.Count - 1,
                BackgroundColor = Colors.Transparent,
                TextColor = Color.FromArgb("#45F3FF")
            };
            down.Clicked += (_, _) => MoveModule(index, index + 1);

            var controls = new HorizontalStackLayout
            {
                Spacing = 6,
                HorizontalOptions = LayoutOptions.Center,
                Children = { up, down }
            };
            body.Children.Add(handle);
            body.Children.Add(controls);
        }

        var border = new Border
        {
            StrokeThickness = _editMode ? 2 : 1,
            Content = body
        };
        border.SetDynamicResource(Border.BackgroundColorProperty, "BgSurface");
        border.SetDynamicResource(Border.StrokeProperty, _editMode ? "AccentPrimary" : "BorderSubtle");
        border.StrokeShape = new RoundRectangle { CornerRadius = 14 };

        if (_editMode)
        {
            var drag = new DragGestureRecognizer { CanDrag = true };
            drag.DragStarting += (_, e) =>
            {
                _dragKey = mod.Key;
                e.Data.Text = mod.Key;
                e.Data.Properties["moduleKey"] = mod.Key;
            };
            border.GestureRecognizers.Add(drag);

            var drop = new DropGestureRecognizer { AllowDrop = true };
            drop.DragOver += (_, e) => e.AcceptedOperation = DataPackageOperation.Move;
            drop.Drop += (_, e) =>
            {
                e.Handled = true;
                var fromKey = _dragKey;
                if (string.IsNullOrEmpty(fromKey) && e.Data.Properties.TryGetValue("moduleKey", out var prop))
                    fromKey = prop?.ToString();
                if (string.IsNullOrEmpty(fromKey) || fromKey == mod.Key)
                    return;

                var from = _modules.FindIndex(m => m.Key == fromKey);
                var to = _modules.FindIndex(m => m.Key == mod.Key);
                if (from < 0 || to < 0) return;
                MoveModule(from, to);
            };
            border.GestureRecognizers.Add(drop);
        }
        else
        {
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) =>
            {
                try { await Shell.Current.GoToAsync(mod.Route); }
                catch { /* ignore */ }
            };
            border.GestureRecognizers.Add(tap);
        }

        return border;
    }

    private void MoveModule(int from, int to)
    {
        if (from < 0 || to < 0 || from >= _modules.Count || to >= _modules.Count || from == to)
            return;
        var item = _modules[from];
        _modules.RemoveAt(from);
        _modules.Insert(to, item);
        SaveModuleOrder();
        BindModules();
    }

    private List<ModuleDef> LoadModuleOrder()
    {
        var byKey = DefaultModules.ToDictionary(m => m.Key, StringComparer.OrdinalIgnoreCase);
        try
        {
            var json = Preferences.Default.Get(ModuleOrderPrefsKey, string.Empty);
            if (!string.IsNullOrWhiteSpace(json))
            {
                var keys = JsonSerializer.Deserialize<List<string>>(json);
                if (keys is { Count: > 0 })
                {
                    var ordered = new List<ModuleDef>();
                    foreach (var key in keys)
                    {
                        if (byKey.Remove(key, out var mod))
                            ordered.Add(mod);
                    }
                    ordered.AddRange(byKey.Values);
                    return ordered;
                }
            }
        }
        catch { /* fall through */ }

        return DefaultModules.ToList();
    }

    private void SaveModuleOrder()
    {
        try
        {
            var keys = _modules.Select(m => m.Key).ToList();
            Preferences.Default.Set(ModuleOrderPrefsKey, JsonSerializer.Serialize(keys));
        }
        catch { /* non-fatal */ }
    }

    private async Task OpenNextActionAsync(PulseNextActionDto action)
    {
        try
        {
            var route = action.Kind.ToLowerInvariant() switch
            {
                "task" => "//tasks",
                "request" => "//requests",
                _ => "//home"
            };
            await Shell.Current.GoToAsync(route);
        }
        catch { /* ignore */ }
    }

    private static string FirstName(string displayName)
    {
        var part = displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return string.IsNullOrWhiteSpace(part) ? displayName : part;
    }

    private static string LocalGreeting(string? pulseGreeting)
    {
        var name = "there";
        if (!string.IsNullOrWhiteSpace(pulseGreeting))
        {
            var parts = pulseGreeting.Split(',', 2, StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[1]))
                name = parts[1];
            else
            {
                var tokens = pulseGreeting.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length > 0)
                    name = tokens[^1].TrimEnd('.');
            }
        }

        var hour = DateTime.Now.Hour;
        var part = hour switch
        {
            < 12 => "Good morning",
            < 17 => "Good afternoon",
            _ => "Good evening"
        };
        return $"{part}, {name}";
    }

    private sealed record ModuleDef(string Key, string Title, string Subtitle, string Route, string Glyph);\n    private sealed record ModuleGroup(string Key, string Title, string Subtitle, string Glyph, string[] ModuleKeys);
}
