using Microsoft.Maui.Layouts;
using System.Net;
using FamilyOS.Maui.Services;
using FamilyOS.Maui.Controls;
using FamilyOS.Maui.Services.Offline;

namespace FamilyOS.Maui.Pages;

/// <summary>Household management: members, roles, invites, and family settings.</summary>
public sealed partial class FamilyPage : ContentPage
{
    private readonly FamilyApiClient _family;
    private readonly IAuthSessionService _auth;
    private readonly OfflineStore _offlineStore;
    private readonly VerticalStackLayout _members;
    private readonly VerticalStackLayout _invites;
    private readonly Button _createInvite;
    private readonly Button _switchTestAccount;
    private readonly Button _editSettings;
    private readonly Label _name;
    private readonly Label _details;
    private readonly Label _status;
    private readonly Button _refresh;
    private bool _loading;
    private Guid _currentMemberId;
    private bool _isOwner;
    private bool _isAdultOrOwner;
    private FamilyDto? _familyDto;

    public FamilyPage(FamilyApiClient family, MeApiClient me, IAuthSessionService auth, OfflineStore offlineStore)
    {
        _family = family;
        _auth = auth;
        _offlineStore = offlineStore;
        WireProfile(me);
        Title = "Family";

        _name = new Label { Text = "Your family", FontSize = 26, FontAttributes = FontAttributes.Bold };
        _name.SetDynamicResource(VisualElement.StyleProperty, "TextDisplay");
        _details = new Label { FontSize = 13 };
        _details.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _status = new Label { Text = "Loading household…", FontSize = 13 };
        _status.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        _refresh = new Button { Text = "Refresh" };
        _refresh.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _refresh.Clicked += async (_, _) => await LoadAsync();
        _editSettings = new Button { Text = "Edit household", FontSize = 13, IsVisible = false };
        _editSettings.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        _editSettings.Clicked += async (_, _) => await EditHouseholdAsync();

        var header = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            Children = { _name, _refresh }
        };
        Grid.SetColumn(_refresh, 1);

        _members = new VerticalStackLayout { Spacing = 10 };
        _invites = new VerticalStackLayout { Spacing = 8 };
        _createInvite = new Button { Text = "Create invite" };
        _createInvite.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        _createInvite.Clicked += async (_, _) => await CreateInviteAsync();
        _switchTestAccount = new Button { Text = "Switch test account", FontSize = 13 };
        _switchTestAccount.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _switchTestAccount.Clicked += async (_, _) => await SwitchTestAccountAsync();

        var accentRule = new BoxView { HeightRequest = 1.5, Opacity = 0.55 };
        accentRule.SetDynamicResource(BoxView.ColorProperty, "AccentPrimary");
        var accountPanel = new Border
        {
            Padding = new Thickness(14),
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    Ui.Heading("Testing & account"),
                    Ui.Caption("Sign out to test another FamilyOS user or invitation role."),
                    _switchTestAccount
                }
            }
        };
        accountPanel.SetDynamicResource(Border.BackgroundColorProperty, "BgSurfaceAlt");
        accountPanel.SetDynamicResource(Border.StrokeProperty, "AccentSecondary");
        _switchTestAccount.Text = "Sign out & switch account";
        _switchTestAccount.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
        _switchTestAccount.HorizontalOptions = LayoutOptions.Fill;

        Content = Ui.PageScroll(
            header,
            accentRule,
            _details,
            _status,
            _editSettings,
            accountPanel,
            Ui.Section("HOUSEHOLD MEMBERS"),
            _members,
            Ui.Section("INVITATIONS"),
            _invites,
            _createInvite);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        _status.Text = "Loading household…";
        try
        {
            var family = await _family.GetMyFamilyAsync();
            _familyDto = family;
            _currentMemberId = family.CurrentMemberId;
            var me = family.Members.FirstOrDefault(m => m.Id == family.CurrentMemberId);
            _isOwner = string.Equals(me?.Role, "Owner", StringComparison.OrdinalIgnoreCase);
            _isAdultOrOwner = _isOwner || string.Equals(me?.Role, "Adult", StringComparison.OrdinalIgnoreCase);
            _name.Text = family.Name;
            _details.Text = $"{family.Members.Count(m => m.IsActive)} members · {family.TimeZone ?? "no timezone"} · {family.Currency ?? "USD"}";
            _editSettings.IsVisible = _isOwner;
            _createInvite.IsVisible = _isAdultOrOwner;
            _members.Children.Clear();
            foreach (var member in family.Members.OrderByDescending(m => m.Id == family.CurrentMemberId).ThenBy(m => m.DisplayName))
                AddMember(member);
            await LoadInvitesAsync();
            _status.Text = "Up to date";
        }
        catch (Exception ex)
        {
            _status.Text = UserErrorMessage.From(ex);
        }
        finally
        {
            _loading = false;
        }
    }

    private void AddMember(FamilyMemberDto member)
    {
        var isYou = member.Id == _currentMemberId;
        var initials = string.Concat(member.DisplayName
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part[0]))
            .ToUpperInvariant();
        if (initials.Length > 2) initials = initials[..2];

        var avatar = BuildMemberAvatar(member, isYou, initials);
        var displayName = new Label
        {
            Text = member.DisplayName,
            FontSize = 18,
            FontAttributes = FontAttributes.Bold,
            LineBreakMode = LineBreakMode.WordWrap,
            VerticalTextAlignment = TextAlignment.Center
        };
        displayName.SetDynamicResource(Label.TextColorProperty, "TextPrimary");

        var identity = new HorizontalStackLayout
        {
            Spacing = 8,
            VerticalOptions = LayoutOptions.Center,
            Children = { displayName }
        };
        if (isYou)
        {
            var you = Ui.Pill("YOU", "info");
            you.Margin = new Thickness(0, 2, 0, 2);
            identity.Children.Add(you);
        }

        var roleTone = member.Role.ToLowerInvariant() switch
        {
            "owner" => "violet",
            "adult" => "info",
            "teen" => "warning",
            "child" => "success",
            _ => "muted"
        };
        var metadata = new HorizontalStackLayout
        {
            Spacing = 6,
            VerticalOptions = LayoutOptions.Center
        };
        var rolePill = Ui.Pill(member.Role, roleTone);
        rolePill.Margin = new Thickness(0);
        metadata.Children.Add(rolePill);
        var statePill = Ui.Pill(member.IsActive ? "ACTIVE" : "INACTIVE", member.IsActive ? "success" : "muted");
        statePill.Margin = new Thickness(0);
        metadata.Children.Add(statePill);

        var info = new VerticalStackLayout
        {
            Spacing = 8,
            VerticalOptions = LayoutOptions.Center,
            Children = { identity, metadata }
        };

        var top = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star)
            },
            ColumnSpacing = 14,
            Children = { avatar, info }
        };
        Grid.SetColumn(info, 1);

        var content = new VerticalStackLayout { Spacing = 12, Children = { top } };
        var actions = new VerticalStackLayout { Spacing = 6 };

        if (isYou)
        {
            actions.Children.Add(BuildSelfProfileActions(member));
        }
        else if (_isAdultOrOwner && member.IsActive)
        {
            var isYouth = string.Equals(member.Role, "Child", StringComparison.OrdinalIgnoreCase)
                || string.Equals(member.Role, "Teen", StringComparison.OrdinalIgnoreCase);
            if (_isOwner || isYouth)
            {
                var birthDateButton = Ui.Action("Edit birth date");
                birthDateButton.Clicked += async (_, _) => await EditMemberDateOfBirthAsync(member);
                actions.Children.Add(birthDateButton);
            }
            if (string.Equals(member.Role, "Child", StringComparison.OrdinalIgnoreCase)
                && string.Equals(member.ExperienceBand, "Toddler", StringComparison.OrdinalIgnoreCase))
            {
                var pottyChartButton = Ui.Action("View potty chart");
                pottyChartButton.Clicked += async (_, _) => await ShowPottyChartAsync(member);
                actions.Children.Add(pottyChartButton);
            }
            if (_isOwner)
            {
                var roleButton = Ui.Action("Change role");
                roleButton.Clicked += async (_, _) => await ChangeMemberRoleAsync(member);
                var removeButton = Ui.Action("Remove member");
                removeButton.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
                removeButton.Clicked += async (_, _) => await DeactivateMemberAsync(member);
                actions.Children.Add(roleButton);
                actions.Children.Add(removeButton);
            }
        }

        if (actions.Children.Count > 0)
        {
            var separator = new BoxView { HeightRequest = 1, Opacity = 0.7 };
            separator.SetDynamicResource(BoxView.ColorProperty, "BorderSubtle");
            content.Children.Add(separator);
            content.Children.Add(actions);
        }

        var card = new Border
        {
            Padding = new Thickness(14),
            StrokeThickness = isYou ? 1.8 : 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 },
            Content = content
        };
        card.SetDynamicResource(Border.BackgroundColorProperty, "BgSurface");
        card.SetDynamicResource(Border.StrokeProperty, isYou ? "AccentPrimary" : "BorderSubtle");
        _members.Children.Add(card);
    }

    private async Task ShowPottyChartAsync(FamilyMemberDto member)
    {
        try
        {
            var chart = await _family.GetPottyChartAsync(member.Id);
            var daily = chart.Days
                .Where(day => day.Tries > 0 || day.UsedPotty > 0)
                .Select(day => $"{day.Date:ddd}: {day.Tries} tries · {day.UsedPotty} potty wins")
                .ToList();
            var message = $"Every try counts.\n\nTries this week: {chart.TriesThisWeek}\nPotty wins: {chart.UsedPottyThisWeek}";
            if (daily.Count > 0)
                message += "\n\n" + string.Join("\n", daily);
            await DisplayAlert($"{member.DisplayName} · Potty chart", message, "Close");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Potty chart unavailable", UserErrorMessage.From(ex), "Close");
        }
    }

    private async Task EditHouseholdAsync()
    {
        if (_familyDto is null || !_isOwner) return;
        var name = await DisplayPromptAsync("Household name", "Name", initialValue: _familyDto.Name);
        if (name is null) return;
        var timeZone = await DisplayPromptAsync("Time zone", "IANA time zone", initialValue: _familyDto.TimeZone ?? "");
        if (timeZone is null) return;
        var currency = await DisplayPromptAsync("Currency", "ISO currency code", initialValue: _familyDto.Currency ?? "");
        if (currency is null) return;
        try
        {
            await _family.UpdateHouseholdAsync(
                string.IsNullOrWhiteSpace(name) ? _familyDto.Name : name.Trim(),
                string.IsNullOrWhiteSpace(timeZone) ? _familyDto.TimeZone : timeZone.Trim(),
                string.IsNullOrWhiteSpace(currency) ? _familyDto.Currency : currency.Trim().ToUpperInvariant());
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Update failed", UserErrorMessage.From(ex), "OK");
        }
    }

    private async Task ChangeMemberRoleAsync(FamilyMemberDto member)
    {
        var roles = new[] { "Owner", "Adult", "Teen", "Child" };
        var selected = await DisplayActionSheet("Change role", "Cancel", null, roles);
        if (selected is null or "Cancel") return;
        try
        {
            await _family.UpdateMemberRoleAsync(member.Id, selected);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Role change failed", UserErrorMessage.From(ex), "OK");
        }
    }

    private async Task DeactivateMemberAsync(FamilyMemberDto member)
    {
        if (!await DisplayAlert("Remove member", $"Remove {member.DisplayName} from the household?", "Remove", "Cancel"))
            return;
        try
        {
            await _family.RemoveMemberAsync(member.Id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Remove failed", UserErrorMessage.From(ex), "OK");
        }
    }

    private async Task LoadInvitesAsync()
    {
        _invites.Children.Clear();
        if (!_isAdultOrOwner) return;
        try
        {
            var invites = await _family.GetInvitesAsync();
            foreach (var invite in invites.Where(i => i.IsOpen))
            {
                var row = new VerticalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        Ui.Heading($"{invite.Role} · {invite.Code}"),
                        Ui.Caption($"Expires {invite.ExpiresAtUtc:u}")
                    }
                };
                var share = Ui.Action("Share", primary: true);
                share.Clicked += async (_, _) =>
                {
                    var household = _familyDto?.Name ?? "our family";
                    await Share.Default.RequestAsync(new ShareTextRequest
                    {
                        Title = "FamilyOS invite",
                        Text = $"Join {household} on FamilyOS with code {invite.Code}"
                    });
                };
                var revoke = Ui.Action("Revoke");
                revoke.Clicked += async (_, _) => await RevokeInviteAsync(invite);
                row.Children.Add(new HorizontalStackLayout { Spacing = 8, Children = { share, revoke } });
                _invites.Children.Add(Ui.ListCard(row, "violet"));
            }
            if (_invites.Children.Count == 0)
                _invites.Children.Add(Ui.Empty("No open invites", "Create an invite when someone needs to join your household."));
        }
        catch (Exception ex)
        {
            _invites.Children.Add(new Label { Text = UserErrorMessage.From(ex), FontSize = 12, TextColor = Colors.OrangeRed });
        }
    }

    private async Task SwitchTestAccountAsync()
    {
        var confirmed = await DisplayAlert(
            "Switch test account",
            "This will sign out of FamilyOS and Keycloak so you can sign in as another test user. Your household data and invitations will not be changed.",
            "Sign out",
            "Cancel");
        if (!confirmed) return;

        _switchTestAccount.IsEnabled = false;
        _status.Text = "Signing out…";
        try
        {
            await _auth.SignOutAsync();
            _offlineStore.ClearScope();
            await Shell.Current.GoToAsync(nameof(OnboardingPage));
        }
        catch (Exception ex)
        {
            _status.Text = $"Could not complete sign-out: {UserErrorMessage.From(ex)}";
            _switchTestAccount.IsEnabled = true;
        }
    }

    private async Task CreateInviteAsync()
    {
        var roles = new[] { "Adult", "Teen", "Child" };
        var role = await DisplayActionSheet("Invite role", "Cancel", null, roles);
        if (role is null or "Cancel") return;
        var email = await DisplayPromptAsync("Send invitation email", "Recipient email address", keyboard: Keyboard.Email);
        if (email is null) return;
        try
        {
            if (string.IsNullOrWhiteSpace(email)) return;
            var invite = await _family.CreateInviteAsync(role, email.Trim());
            var household = _familyDto?.Name ?? "our family";
            var delivery = invite.EmailSent
                ? $"An invitation email was sent to {email.Trim()} with a link that opens FamilyOS."
                : "The invite was created, but the email could not be sent. You can still share the invite code manually.";
            await DisplayAlert("Invite created", $"{delivery}\n\nInvite code: {invite.Code}\nHousehold: {household}", "OK");
            await LoadInvitesAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Invite failed", UserErrorMessage.From(ex), "OK");
        }
    }

    private async Task RevokeInviteAsync(FamilyInviteDto invite)
    {
        if (!await DisplayAlert("Revoke invite", $"Revoke code {invite.Code}?", "Revoke", "Cancel"))
            return;
        try { await _family.RevokeInviteAsync(invite.Id); await LoadInvitesAsync(); }
        catch (Exception ex) { await DisplayAlert("Revoke failed", UserErrorMessage.From(ex), "OK"); }
    }
}
