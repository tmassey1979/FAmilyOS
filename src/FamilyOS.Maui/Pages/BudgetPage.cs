using FamilyOS.Maui.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyOS.Maui.Pages;

/// <summary>
/// Finance hub: dashboard + money plan + shortcuts.
/// Detail lists live on Accounts / Envelopes / Bills sub-pages.
/// </summary>
public sealed partial class BudgetPage : ContentPage
{
    private readonly FinanceApiClient _api;
    private readonly FamilyApiClient _familyApi;
    private readonly IServiceProvider _services;
    private readonly VerticalStackLayout _dashboard = new() { Spacing = 12 };
    private readonly VerticalStackLayout _comingUp = new() { Spacing = 8 };
    private readonly Label _status = new() { FontSize = 13 };
    private readonly Button _refresh = new() { Text = "Refresh" };
    private readonly Button _newAccount = new() { Text = "New account" };
    private readonly Button _newEnvelope = new() { Text = "New envelope" };
    private readonly Button _newBill = new() { Text = "New bill" };
    private readonly Button _newAllowance = new() { Text = "New allowance" };
    private readonly Button _applyDue = new() { Text = "Apply due" };
    private bool _loading;
    private List<PhysicalAccountDto> _accountCache = [];
    private List<BudgetEnvelopeDto> _envelopeCache = [];
    private List<BillDto> _billCache = [];
    private List<AllowanceDto> _allowanceCache = [];
    private FamilyDto? _family;

    public BudgetPage(FinanceApiClient api, FamilyApiClient familyApi, IServiceProvider services)
    {
        _api = api;
        _familyApi = familyApi;
        _services = services;
        Title = "Finance";

        _status.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        _refresh.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _newAccount.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _newEnvelope.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        _newBill.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _newAllowance.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _applyDue.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");

        _refresh.Clicked += async (_, _) => await LoadAsync();
        _newAccount.Clicked += async (_, _) => await CreateAccountAsync();
        _newEnvelope.Clicked += async (_, _) => await CreateEnvelopeAsync();
        _newBill.Clicked += async (_, _) => await CreateBillAsync();
        _newAllowance.Clicked += async (_, _) => await CreateAllowanceAsync();
        _applyDue.Clicked += async (_, _) => await ApplyDueAsync();

        var heading = new Label { Text = "Finance", FontSize = 26, FontAttributes = FontAttributes.Bold };
        heading.SetDynamicResource(Label.TextColorProperty, "TextPrimary");

        var header = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            }
        };
        header.Add(heading, 0, 0);
        header.Add(_refresh, 1, 0);

        var subtitle = new Label
        {
            Text = "Household money · live — open Accounts, Envelopes, or Bills for full controls.",
            FontSize = 13,
            LineBreakMode = LineBreakMode.WordWrap
        };
        subtitle.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var actions = new FlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            JustifyContent = Microsoft.Maui.Layouts.FlexJustify.Start
        };
        foreach (var b in new[] { _newAccount, _newEnvelope, _newBill, _newAllowance, _applyDue })
        {
            b.Margin = new Thickness(0, 0, 8, 8);
            actions.Children.Add(b);
        }

        var manage = new VerticalStackLayout { Spacing = 8 };
        manage.Children.Add(Section("Manage"));
        manage.Children.Add(NavRow("Accounts", "Bank, cash, credit · income & balances", typeof(FinanceAccountsPage)));
        manage.Children.Add(NavRow("Envelopes", "Fund, spend, transfer · allowances", typeof(FinanceEnvelopesPage)));
        manage.Children.Add(NavRow("Bills", "Recurring · pay · pause", typeof(FinanceBillsPage)));

        var root = new VerticalStackLayout
        {
            Padding = new Thickness(18, 12),
            Spacing = 14,
            Children =
            {
                header,
                subtitle,
                _dashboard,
                manage,
                Section("Quick actions"),
                actions,
                _status,
                Section("Coming up"),
                _comingUp
            }
        };

        Content = new RefreshView
        {
            Content = new ScrollView { Content = root },
            Command = new Command(async () => await LoadAsync())
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_loading)
            await LoadAsync();
    }

    private View NavRow(string title, string subtitle, Type pageType)
    {
        var t = new Label { Text = title, FontSize = 16, FontAttributes = FontAttributes.Bold };
        t.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var s = new Label { Text = subtitle, FontSize = 12, LineBreakMode = LineBreakMode.WordWrap };
        s.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        var body = new VerticalStackLayout { Spacing = 2, Children = { t, s } };
        var border = new Border { Padding = 14, Content = body };
        border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await OpenAsync(pageType);
        border.GestureRecognizers.Add(tap);
        return border;
    }

    private async Task OpenAsync(Type pageType)
    {
        if (_services.GetService(pageType) is not Page page)
            return;
        if (Shell.Current?.Navigation is { } nav)
            await nav.PushAsync(page);
        else
            await Navigation.PushAsync(page);
    }

    private static Label Section(string text)
    {
        var label = new Label
        {
            Text = text,
            FontSize = 18,
            FontAttributes = FontAttributes.Bold,
            Margin = new Thickness(0, 8, 0, 0)
        };
        label.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        return label;
    }

    private async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        _refresh.IsEnabled = false;
        _status.Text = "Loading finance…";
        try
        {
            try { _family = await _familyApi.GetMyFamilyAsync(); } catch { /* optional */ }

            var accountsTask = _api.ListAccountsAsync();
            var envelopesTask = _api.ListEnvelopesAsync();
            var billsTask = _api.ListBillsAsync();
            var allowancesTask = _api.ListAllowancesAsync();
            await Task.WhenAll(accountsTask, envelopesTask, billsTask, allowancesTask);

            _accountCache = accountsTask.Result;
            _envelopeCache = envelopesTask.Result;
            _billCache = billsTask.Result;
            _allowanceCache = allowancesTask.Result;

            RebuildDashboard();
            RebuildComingUp();
            _status.Text = "Up to date.";
        }
        catch (OperationCanceledException) { _status.Text = "Timed out. Pull to refresh."; }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch (HttpRequestException) { _status.Text = "Could not reach FamilyOS. Check your connection."; }
        catch { _status.Text = "Something went wrong while loading finance."; }
        finally
        {
            _loading = false;
            _refresh.IsEnabled = true;
        }
    }

    private void RebuildComingUp()
    {
        _comingUp.Children.Clear();
        var upcoming = _billCache
            .Where(b => string.Equals(b.Status, "Active", StringComparison.OrdinalIgnoreCase)
                        && b.NextDueUtc is not null
                        && b.NextDueUtc <= DateTime.UtcNow.AddDays(14))
            .OrderBy(b => b.NextDueUtc)
            .Take(5)
            .ToList();

        if (upcoming.Count == 0)
        {
            _comingUp.Children.Add(Muted("No bills due in the next two weeks."));
            return;
        }

        foreach (var b in upcoming)
        {
            var bill = b;
            var name = new Label { Text = b.Name, FontSize = 15, FontAttributes = FontAttributes.Bold };
            name.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
            var meta = new Label
            {
                Text = $"Due {b.NextDueUtc:MMM d} · ${b.AmountUsd:0.00} · {b.Cadence}",
                FontSize = 12
            };
            meta.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
            var pay = ActionChip("Pay", async () => await PayBillAsync(bill));
            var body = new VerticalStackLayout { Spacing = 6, Children = { name, meta, pay } };
            var border = new Border { Padding = 12, Content = body };
            border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
            _comingUp.Children.Add(border);
        }
    }

    private Button ActionChip(string text, Func<Task> action)
    {
        var b = new Button
        {
            Text = text,
            FontSize = 13,
            HeightRequest = 36,
            Padding = new Thickness(12, 0),
            Margin = new Thickness(0, 0, 8, 4)
        };
        b.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        b.Clicked += async (_, _) => await action();
        return b;
    }

    private static Label Muted(string text)
    {
        var label = new Label { Text = text, FontSize = 13, LineBreakMode = LineBreakMode.WordWrap };
        label.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        return label;
    }
}
