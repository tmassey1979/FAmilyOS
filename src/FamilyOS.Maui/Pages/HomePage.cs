using FamilyOS.Maui.Controls;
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
    private readonly Label _welcomeFamilyName = new() { Text = "Your family, all in one place.", FontSize = 14, LineBreakMode = LineBreakMode.WordWrap };
    private readonly Label _welcomePeople = new() { Text = "Your family space is ready", FontSize = 11, FontAttributes = FontAttributes.Bold };
    private readonly VerticalStackLayout _nextUpHost = new() { Spacing = 8 };
    private readonly Grid _statsGrid = new()
    {
        ColumnDefinitions =
        {
            new ColumnDefinition(GridLength.Star),
            new ColumnDefinition(GridLength.Star)
        },
        RowDefinitions =
        {
            new RowDefinition(GridLength.Auto),
            new RowDefinition(GridLength.Auto)
        },
        ColumnSpacing = 10,
        RowSpacing = 10
    };
    private readonly Grid _moduleGrid = new()
    {
        ColumnDefinitions = { new ColumnDefinition(GridLength.Star) },
        RowSpacing = 10
    };
    private readonly HorizontalStackLayout _members = new() { Spacing = 12 };
    private readonly VerticalStackLayout _birthdaySpotlightHost = new() { Spacing = 0 };
    private readonly VerticalStackLayout _youthSpotlightHost = new() { Spacing = 0 };
    private bool _hasRoutedYouthMember;
    private readonly Button _editToggle = new()
    {
        Text = "All features",
        FontSize = 14,
        Padding = new Thickness(16, 8),
        HeightRequest = 48,
        MinimumHeightRequest = 48,
        VerticalOptions = LayoutOptions.Center,
        HorizontalOptions = LayoutOptions.End,
        BackgroundColor = Colors.Transparent,

    };

    private bool _loading;
    private readonly Label _statusBanner = new() { FontSize = 13, LineBreakMode = LineBreakMode.WordWrap, IsVisible = false };
    private RefreshView? _refresh;
    private DateTimeOffset? _lastPulseAt;
    private bool _headerApplied;
    private FamilyDto? _family;
    private List<FeatureDef> _modules = [];
    private string? _expandedGroupKey;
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
                HeightRequest = 60,
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto)
                },
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Center
            };
            header.SetDynamicResource(Grid.BackgroundColorProperty, "HeroSurface");
            header.Add(logo, 0, 0);
            header.Add(_editToggle, 1, 0);

            Shell.SetTitleView(this, header);
            _headerApplied = true;
            _editToggle.Text = "All features";
        }
        catch
        {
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
            Padding = new Thickness(18, 10, 18, 30),
            Spacing = 16,
            Children =
            {
                scan,
                BuildWelcomePanel(),
                _statusBanner,
                _birthdaySpotlightHost,
                _youthSpotlightHost,
                SectionLabel("YOUR PEOPLE"),
                membersScroll,
                BuildStatusPanel(),
                SectionLabel("TODAY AT A GLANCE"),
                _statsGrid,
                SectionLabel("EXPLORE YOUR FAMILY SPACE"),
                _moduleGrid
            }
        };

        _statusBanner.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        _refresh = new FoRefreshView(() => LoadAsync())
        {
            Content = new ScrollView { Content = pageBody },
        };
        return _refresh;
    }

    private View BuildWelcomePanel()
    {
        var date = new Label
        {
            Text = HomeDashboardPresentation.FormatDate(DateTime.Now),
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            CharacterSpacing = 0.6
        };
        date.SetDynamicResource(Label.TextColorProperty, "HeroAccent");

        var title = new Label
        {
            Text = "A little more together.",
            FontSize = 27,
            FontAttributes = FontAttributes.Bold,
            LineBreakMode = LineBreakMode.WordWrap
        };
        title.SetDynamicResource(Label.TextColorProperty, "HeroText");

        _welcomeFamilyName.SetDynamicResource(Label.TextColorProperty, "HeroText");
        _welcomePeople.SetDynamicResource(Label.TextColorProperty, "HeroAccent");
        BindWelcomeSummary(_family);

        var copy = new VerticalStackLayout
        {
            Spacing = 8,
            Children = { date, title, _welcomeFamilyName, _welcomePeople }
        };

        var sparkle = new Label
        {
            Text = "✦",
            FontSize = 44,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center
        };
        sparkle.SetDynamicResource(Label.TextColorProperty, "HeroAccent");

        var content = new Grid
        {
            Padding = new Thickness(20, 22),
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 12
        };
        content.Add(copy, 0, 0);
        content.Add(sparkle, 1, 0);

        var card = new Border
        {
            StrokeThickness = 0,
            Padding = 0,
            Shadow = new Shadow
            {
                Brush = Color.FromArgb("#183F49"),
                Offset = new Point(0, 8),
                Radius = 20,
                Opacity = 0.24f
            },
            Content = content
        };
        card.SetDynamicResource(Border.BackgroundColorProperty, "HeroSurface");
        card.StrokeShape = new RoundRectangle { CornerRadius = 26 };
        return card;
    }

    private View BuildStatusPanel()
    {
        var eyebrow = new Label
        {
            Text = "YOUR DAY",
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            CharacterSpacing = 1.5
        };
        eyebrow.SetDynamicResource(Label.TextColorProperty, "AccentSecondary");

        var body = new VerticalStackLayout
        {
            Spacing = 9,
            Children = { eyebrow, _greeting, _roleHint, _nextUpHost }
        };

        var rail = new BoxView { WidthRequest = 5 };
        rail.SetDynamicResource(BoxView.ColorProperty, "AccentSecondary");

        var inner = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 14
        };
        inner.Add(rail, 0, 0);
        inner.Add(body, 1, 0);

        var border = new Border
        {
            Padding = new Thickness(18, 18),
            StrokeThickness = 1,
            Shadow = CreateCardShadow(),
            Content = inner
        };
        border.SetDynamicResource(Border.BackgroundColorProperty, "BgElevated");
        border.SetDynamicResource(Border.StrokeProperty, "BorderSubtle");
        border.StrokeShape = new RoundRectangle { CornerRadius = 22 };
        return border;
    }

    private static Label SectionLabel(string text)
    {
        var label = new Label
        {
            Text = text,
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            CharacterSpacing = 1.5,
            Margin = new Thickness(2, 7, 0, 0)
        };
        label.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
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

            // Resolve the authenticated household role before loading the optional
            // Pulse dashboard. Youth members must still reach My Space when Pulse
            // is unavailable or temporarily returning an error.
            var familyFailed = false;
            try { _family = await _familyApi.GetMyFamilyAsync(); }
            catch { _family = null; familyFailed = true; }

            BindMembers(_family, familyFailed);
            BindYouthSpotlight(_family);

            if (!_hasRoutedYouthMember && _family is not null)
            {
                var currentMember = _family.Members.FirstOrDefault(member => member.Id == _family.CurrentMemberId);
                var isYouthMember = YouthRolePolicy.IsYouthRole(currentMember?.Role);
                if (isYouthMember)
                {
                    _hasRoutedYouthMember = true;
                    await Shell.Current.GoToAsync("//youth");
                    return;
                }
            }

            var pulse = await _pulseApi.GetPulseAsync();
            _greeting.Text = LocalGreeting(pulse.Greeting);
            _roleHint.Text = pulse.RoleHint ?? "Your household at a glance.";
            BindBirthdayGreeting(pulse.BirthdayGreeting, pulse.Role);
            BindNextUp(pulse);
            BindStats(pulse);
            BindModules();
            _lastPulseAt = DateTimeOffset.UtcNow;
            ApplyStatus(PulseDashboardStatus.ForSuccess(pulse));
        }
        catch (Exception ex)
        {
            var status = PulseDashboardStatus.ForFailure(
                PulseDashboardStatus.IsOfflineFailure(ex), UserErrorMessage.From(ex), _lastPulseAt, DateTimeOffset.UtcNow);
            if (!status.KeepPreviousData)
            {
                // Never leave an earlier account's or a half-loaded dashboard on screen.
                _greeting.Text = "Could not load pulse";
                _roleHint.Text = "Pull down to try again.";
                _nextUpHost.Children.Clear();
                _statsGrid.Children.Clear();
            }
            ApplyStatus(status);
        }
        finally
        {
            _loading = false;
            if (_refresh is not null)
                _refresh.IsRefreshing = false;
        }
    }

    private void ApplyStatus(PulseStatusView status)
    {
        _statusBanner.Text = status.Banner ?? string.Empty;
        _statusBanner.IsVisible = !string.IsNullOrWhiteSpace(status.Banner);
    }

    private void ShowSignedOut()
    {
        _lastPulseAt = null;
        _statusBanner.IsVisible = false;
        _greeting.Text = "Sign in to open Family OS";
        _roleHint.Text = "Your household command center.";
        _nextUpHost.Children.Clear();
        _statsGrid.Children.Clear();
        _moduleGrid.Children.Clear();
        _members.Children.Clear();
        _birthdaySpotlightHost.Children.Clear();
        _youthSpotlightHost.Children.Clear();
        _hasRoutedYouthMember = false;
        _family = null;
        BindWelcomeSummary(null);
    }

    private void BindWelcomeSummary(FamilyDto? family)
    {
        _welcomeFamilyName.Text = HomeDashboardPresentation.FormatFamilyWelcome(family?.Name);
        var activeMemberCount = family?.Members.Count(member => member.IsActive) ?? 0;
        _welcomePeople.Text = HomeDashboardPresentation.FormatPeopleSummary(activeMemberCount);
    }

    private void BindBirthdayGreeting(string? greeting, string role)
    {
        _birthdaySpotlightHost.Children.Clear();
        if (string.IsNullOrWhiteSpace(greeting))
            return;

        var isChild = string.Equals(role, "Child", StringComparison.OrdinalIgnoreCase);
        var title = isChild ? "It's your birthday!" : "A day to celebrate";
        var icon = new Label
        {
            Text = "🎂",
            FontSize = 32,
            VerticalTextAlignment = TextAlignment.Center
        };
        var titleLabel = new Label
        {
            Text = title,
            FontSize = 18,
            FontAttributes = FontAttributes.Bold
        };
        titleLabel.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var message = new Label
        {
            Text = greeting,
            FontSize = 14,
            LineBreakMode = LineBreakMode.WordWrap
        };
        message.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        var copy = new VerticalStackLayout { Spacing = 4, Children = { titleLabel, message } };
        var content = new HorizontalStackLayout
        {
            Spacing = 14,
            VerticalOptions = LayoutOptions.Center,
            Children = { icon, copy }
        };
        var card = new Border
        {
            Padding = new Thickness(16),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 18 },
            Content = content
        };
        card.SetDynamicResource(Border.BackgroundColorProperty, "HeroSurface");
        card.SetDynamicResource(Border.StrokeProperty, "AccentSecondary");
        _birthdaySpotlightHost.Children.Add(card);
    }

    private void BindYouthSpotlight(FamilyDto? family)
    {
        _youthSpotlightHost.Children.Clear();
        if (family is null)
            return;

        var current = family.Members.FirstOrDefault(member => member.Id == family.CurrentMemberId);
        var role = current?.Role ?? "Adult";
        var isYouth = role.Equals("Child", StringComparison.OrdinalIgnoreCase)
            || role.Equals("Teen", StringComparison.OrdinalIgnoreCase);
        var youthCount = family.Members.Count(member => member.IsActive
            && (member.Role.Equals("Child", StringComparison.OrdinalIgnoreCase)
                || member.Role.Equals("Teen", StringComparison.OrdinalIgnoreCase)));
        var title = isYouth ? "Your own FamilyOS space" : "Child & Teen spaces";
        var subtitle = isYouth
            ? "Chores, money, requests, meals and goals—all in one place."
            : youthCount == 0
                ? "Create a Child or Teen invite to give younger family members their own experience."
                : $"{youthCount} young family member{(youthCount == 1 ? "" : "s")} with age-appropriate spaces for growing independence.";

        var heading = new Label { Text = title, FontSize = 19, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap };
        heading.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var description = new Label { Text = subtitle, FontSize = 14, LineBreakMode = LineBreakMode.WordWrap };
        description.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        var cta = new Button
        {
            Text = isYouth ? "Open My Space" : "Explore My Space",
            FontSize = 15,
            HeightRequest = 52,
            MinimumHeightRequest = 52,
            HorizontalOptions = LayoutOptions.Start,
            Padding = new Thickness(16, 0)
        };
        cta.SetDynamicResource(Button.BackgroundColorProperty, "AccentPrimary");
        cta.SetDynamicResource(Button.TextColorProperty, "TextOnAccent");
        cta.CornerRadius = 19;
        cta.Clicked += async (_, _) =>
        {
            try { await Shell.Current.GoToAsync("//youth"); }
            catch { }
        };

        var content = new VerticalStackLayout
        {
            Spacing = 8,
            Children = { heading, description, cta }
        };
        var card = new Border
        {
            Content = content
        };
        card.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        _youthSpotlightHost.Children.Add(card);
    }

    private void BindMembers(FamilyDto? family, bool loadFailed = false)
    {
        BindWelcomeSummary(family);
        _members.Children.Clear();
        if (family is null || family.Members.All(m => !m.IsActive))
        {
            var empty = new Label { Text = PulseDashboardStatus.MembersMessage(loadFailed), FontSize = 12, VerticalTextAlignment = TextAlignment.Center };
            empty.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
            _members.Children.Add(empty);
            return;
        }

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
        if (pulse.NextAction is null)
        {
            var quiet = new Label
            {
                Text = "You're all caught up. New family activity will show here.",
                FontSize = 13,
                LineBreakMode = LineBreakMode.WordWrap
            };
            quiet.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
            _nextUpHost.Children.Add(quiet);
            return;
        }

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

        var nextUpLabel = new Label
        {
            Text = "NEXT UP",
            FontSize = 10,
            FontAttributes = FontAttributes.Bold,
            CharacterSpacing = 1.2
        };
        nextUpLabel.SetDynamicResource(Label.TextColorProperty, "AccentSecondary");
        _nextUpHost.Children.Add(nextUpLabel);
        _nextUpHost.Children.Add(title);
        _nextUpHost.Children.Add(sub);
        _nextUpHost.Children.Add(cta);
    }

    private void BindStats(PulseDto pulse)
    {
        _statsGrid.Children.Clear();
        var h = pulse.Household;
        AddStat(0, 0, "Awaiting approval", h.RequestsAwaitingApproval.ToString(), "AccentWarning");
        AddStat(1, 0, "Due today", h.TasksDueToday.ToString(), "AccentPrimary");
        AddStat(0, 1, "Need acceptance", h.TasksNeedingAcceptance.ToString(), "AccentSecondary");
        AddStat(1, 1, "Coming up", pulse.ComingUp.Count.ToString(), "AccentGlow");
    }

    private void AddStat(int col, int row, string label, string value, string accentResource)
    {
        var v = new Label
        {
            Text = value,
            FontSize = 27,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Start
        };
        v.SetDynamicResource(Label.TextColorProperty, accentResource);

        var l = new Label
        {
            Text = label,
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Start
        };
        l.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var content = new VerticalStackLayout
        {
            Spacing = 5,
            Children = { v, l }
        };
        var rail = new BoxView { WidthRequest = 5, VerticalOptions = LayoutOptions.Fill };
        rail.SetDynamicResource(BoxView.ColorProperty, accentResource);

        var layout = new Grid
        {
            Padding = new Thickness(14, 14),
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star)
            },
            ColumnSpacing = 12,
            Children = { rail, content }
        };
        Grid.SetColumn(rail, 0);
        Grid.SetColumn(content, 1);

        var box = new Border
        {
            Padding = 0,
            StrokeThickness = 1,
            Shadow = CreateCardShadow(),
            Content = layout
        };
        box.SetDynamicResource(Border.BackgroundColorProperty, "BgElevated");
        box.SetDynamicResource(Border.StrokeProperty, "BorderSubtle");
        box.StrokeShape = new RoundRectangle { CornerRadius = 18 };
        _statsGrid.Add(box, col, row);
    }

    private void BindModules()
    {
        _moduleGrid.Children.Clear();
        _moduleGrid.RowDefinitions.Clear();

        var groups = FeatureCatalog.Groups;

        for (var i = 0; i < groups.Count; i++)
        {
            var row = i;
            if (row >= _moduleGrid.RowDefinitions.Count)
                _moduleGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            _moduleGrid.Add(BuildCategoryCard(groups[i]), 0, row);
        }
    }

    private View BuildCategoryCard(FeatureGroup group)
    {
        var features = _modules.Where(m => group.FeatureKeys.Contains(m.Key, StringComparer.OrdinalIgnoreCase)).ToList();
        var expanded = string.Equals(_expandedGroupKey, group.Key, StringComparison.OrdinalIgnoreCase);

        var glyph = new Label
        {
            Text = group.Glyph,
            FontSize = 18,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center
        };
        var (badgeBackground, badgeForeground) = group.Key switch
        {
            "daily" => ("AccentPrimarySoft", "AccentPrimary"),
            "family" => ("AccentSecondarySoft", "AccentSecondary"),
            "home" => ("AccentSunshineSoft", "AccentWarning"),
            "places" => ("AccentSkySoft", "AccentGlow"),
            "safety" => ("AccentDangerSoft", "AccentDanger"),
            _ => ("BgSurfaceAlt", "AccentPrimary")
        };
        glyph.SetDynamicResource(Label.TextColorProperty, badgeForeground);

        var badge = new Border
        {
            WidthRequest = 44,
            HeightRequest = 44,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            Content = glyph,
            VerticalOptions = LayoutOptions.Center
        };
        badge.SetDynamicResource(Border.BackgroundColorProperty, badgeBackground);

        var title = new Label { Text = group.Title, FontSize = 16, FontAttributes = FontAttributes.Bold };
        title.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var subtitle = new Label
        {
            Text = group.Subtitle,
            FontSize = 12,
            LineBreakMode = LineBreakMode.WordWrap
        };
        subtitle.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var chevron = new Label
        {
            Text = expanded ? "⌃" : "›",
            FontSize = 20,
            FontAttributes = FontAttributes.Bold,
            VerticalTextAlignment = TextAlignment.Center,
            HorizontalTextAlignment = TextAlignment.Center,
            WidthRequest = 28
        };
        chevron.SetDynamicResource(Label.TextColorProperty, "AccentPrimary");

        var header = new Grid
        {
            Padding = new Thickness(14, 12),
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 14
        };
        header.Add(badge, 0, 0);
        header.Add(new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children = { title, subtitle }
        }, 1, 0);
        header.Add(chevron, 2, 0);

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
            var divider = new BoxView { HeightRequest = 1, Opacity = 0.55, Margin = new Thickness(14, 0) };
            divider.SetDynamicResource(BoxView.ColorProperty, "BorderSubtle");
            body.Children.Add(divider);

            foreach (var feature in features)
            {
                body.Children.Add(BuildFeatureActionRow(feature));
            }
        }

        var card = new Border { StrokeThickness = expanded ? 1.5 : 1, Shadow = CreateCardShadow(), Content = body };
        card.SetDynamicResource(Border.BackgroundColorProperty, "BgSurface");
        card.SetDynamicResource(Border.StrokeProperty, expanded ? "AccentPrimary" : "BorderSubtle");
        card.StrokeShape = new RoundRectangle { CornerRadius = 22 };
        return card;
    }

    private View BuildFeatureActionRow(FeatureDef feature)
    {
        var icon = new Label
        {
            Text = feature.Glyph,
            FontSize = 16,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center
        };
        icon.SetDynamicResource(Label.TextColorProperty, "AccentPrimary");

        var iconBadge = new Border
        {
            WidthRequest = 36,
            HeightRequest = 36,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 11 },
            Content = icon,
            VerticalOptions = LayoutOptions.Center
        };
        iconBadge.SetDynamicResource(Border.BackgroundColorProperty, "BgSurfaceAlt");

        var name = new Label
        {
            Text = feature.Title,
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            VerticalTextAlignment = TextAlignment.Center
        };
        name.SetDynamicResource(Label.TextColorProperty, "TextPrimary");

        var cue = new Label
        {
            Text = feature.Subtitle,
            FontSize = 12,
            LineBreakMode = LineBreakMode.TailTruncation
        };
        cue.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var go = new Label
        {
            Text = "›",
            FontSize = 20,
            FontAttributes = FontAttributes.Bold,
            VerticalTextAlignment = TextAlignment.Center
        };
        go.SetDynamicResource(Label.TextColorProperty, "AccentPrimary");

        var row = new Grid
        {
            Padding = new Thickness(14, 10),
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 12,
            MinimumHeightRequest = 52
        };
        row.Add(iconBadge, 0, 0);
        row.Add(new VerticalStackLayout
        {
            Spacing = 1,
            VerticalOptions = LayoutOptions.Center,
            Children = { name, cue }
        }, 1, 0);
        row.Add(go, 2, 0);

        var route = feature.Route;
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            try { await Shell.Current.GoToAsync(route); }
            catch { }
        };
        row.GestureRecognizers.Add(tap);
        return row;
    }

    private async Task OpenFeaturePickerAsync()
    {
        var options = _modules.Select(m => m.Title).ToArray();
        var selected = await DisplayActionSheet("All features", "Cancel", null, options);
        if (selected is null or "Cancel") return;
        var match = _modules.FirstOrDefault(m => m.Title == selected);
        if (match is null) return;
        try { await Shell.Current.GoToAsync(match.Route); }
        catch { }
    }

    private List<FeatureDef> LoadModuleOrder()
    {
        try
        {
            var raw = Preferences.Default.Get(ModuleOrderPrefsKey, string.Empty);
            if (!string.IsNullOrWhiteSpace(raw))
                return FeatureCatalog.Ordered(JsonSerializer.Deserialize<List<string>>(raw));
        }
        catch { }
        return FeatureCatalog.Ordered(null);
    }

    private async Task OpenNextActionAsync(PulseNextActionDto action)
    {
        try
        {
            // Shell has no //tasks, //requests or //calendar tabs; these are pushed routes.
            var route = FeatureCatalog.NextActionRoute(action.Kind);
            await Shell.Current.GoToAsync(route);
        }
        catch { /* ignore */ }
    }

    private static Shadow CreateCardShadow() => new()
    {
        Brush = new SolidColorBrush(Color.FromArgb("#293746")),
        Offset = new Point(0, 5),
        Radius = 14,
        Opacity = 0.12f
    };

    private static string LocalGreeting(string? serverGreeting)
    {
        if (!string.IsNullOrWhiteSpace(serverGreeting))
            return serverGreeting!;
        var hour = DateTime.Now.Hour;
        return hour switch
        {
            < 12 => "Good morning",
            < 17 => "Good afternoon",
            _ => "Good evening"
        };
    }

    private static string FirstName(string displayName)
    {
        var part = displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return string.IsNullOrWhiteSpace(part) ? displayName : part;
    }

}
