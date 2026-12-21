using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

/// <summary>Physical accounts detail — income, balance, archive.</summary>
public sealed class FinanceAccountsPage : ContentPage
{
    private readonly FinanceApiClient _api;
    private readonly VerticalStackLayout _list = new() { Spacing = 10 };
    private readonly Label _status = new() { FontSize = 13 };
    private bool _loading;
    private List<PhysicalAccountDto> _accounts = [];

    public FinanceAccountsPage(FinanceApiClient api)
    {
        _api = api;
        Title = "Accounts";
        _status.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var add = new Button { Text = "New account" };
        add.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        add.Clicked += async (_, _) => await CreateAsync();

        var title = new Label { Text = "Accounts", FontSize = 24, FontAttributes = FontAttributes.Bold };
        title.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var sub = new Label { Text = "Checking, savings, cash, and credit", FontSize = 13 };
        sub.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        Content = new RefreshView
        {
            Command = new Command(async () => await LoadAsync()),
            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Padding = new Thickness(18, 12),
                    Spacing = 12,
                    Children = { title, sub, _status, _list, add }
                }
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
        if (_loading) return;
        _loading = true;
        _status.Text = "Loading…";
        _list.Children.Clear();
        try
        {
            _accounts = await _api.ListAccountsAsync();
            _status.Text = "";
            if (_accounts.Count == 0)
            {
                _list.Children.Add(Muted("No accounts yet."));
                return;
            }
            foreach (var a in _accounts.OrderBy(x => x.Name))
                _list.Children.Add(Card(a));
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not load accounts."; }
        finally { _loading = false; }
    }

    private View Card(PhysicalAccountDto a)
    {
        var name = new Label { Text = a.Name, FontSize = 16, FontAttributes = FontAttributes.Bold };
        name.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var bits = new List<string> { a.AccountType, a.Status };
        if (!string.IsNullOrWhiteSpace(a.Institution)) bits.Add(a.Institution);
        if (!string.IsNullOrWhiteSpace(a.LastFour)) bits.Add("••••" + a.LastFour);
        if (a.IsIncomeAccount) bits.Add("Income");
        var meta = new Label { Text = string.Join(" · ", bits), FontSize = 12 };
        meta.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        var balance = new Label
        {
            Text = $"${a.BalanceUsd:0.00}",
            FontSize = 18,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.End
        };
        balance.SetDynamicResource(Label.TextColorProperty, "AccentGlow");

        var grid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 12
        };
        grid.Add(new VerticalStackLayout { Spacing = 2, Children = { name, meta } }, 0, 0);
        grid.Add(balance, 1, 0);

        var row = new FlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap
        };
        row.Children.Add(Chip("Income", async () => await IncomeAsync(a)));
        row.Children.Add(Chip("Set balance", async () => await SetBalanceAsync(a)));
        if (a.BalanceMinor == 0)
            row.Children.Add(Chip("Archive", async () => await ArchiveAsync(a)));

        var border = new Border { Padding = 14, Content = new VerticalStackLayout { Spacing = 10, Children = { grid, row } } };
        border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return border;
    }

    private async Task CreateAsync()
    {
        var name = await DisplayPromptAsync("New account", "Name", "Next", "Cancel", "Checking", maxLength: 80);
        if (string.IsNullOrWhiteSpace(name)) return;
        var type = await DisplayActionSheet("Type", "Cancel", null, "Checking", "Savings", "Cash", "Credit", "Other");
        if (string.IsNullOrEmpty(type) || type == "Cancel") return;
        try
        {
            await _api.CreateAccountAsync(name.Trim(), type, 0, isIncomeAccount: type is "Checking" or "Savings");
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not create account."; }
    }

    private async Task IncomeAsync(PhysicalAccountDto a)
    {
        var amt = await DisplayPromptAsync("Record income", "Amount (USD)", "Save", "Cancel", keyboard: Keyboard.Numeric);
        if (!decimal.TryParse(amt, out var usd) || usd <= 0) return;
        try
        {
            await _api.RecordIncomeAsync(a.Id, (long)Math.Round(usd * 100m));
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not record income."; }
    }

    private async Task SetBalanceAsync(PhysicalAccountDto a)
    {
        var amt = await DisplayPromptAsync("Set balance", "New balance (USD)", "Save", "Cancel", a.BalanceUsd.ToString("0.00"), keyboard: Keyboard.Numeric);
        if (!decimal.TryParse(amt, out var usd)) return;
        try
        {
            await _api.SetAccountBalanceAsync(a.Id, (long)Math.Round(usd * 100m));
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not set balance."; }
    }

    private async Task ArchiveAsync(PhysicalAccountDto a)
    {
        if (!await DisplayAlert("Archive", $"Archive {a.Name}?", "Archive", "Cancel")) return;
        try
        {
            await _api.ArchiveAccountAsync(a.Id);
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not archive."; }
    }

    private Button Chip(string text, Func<Task> action)
    {
        var b = new Button { Text = text, FontSize = 13, HeightRequest = 36, Padding = new Thickness(12, 0), Margin = new Thickness(0, 0, 8, 4) };
        b.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        b.Clicked += async (_, _) => await action();
        return b;
    }

    private static Label Muted(string text)
    {
        var l = new Label { Text = text, FontSize = 13 };
        l.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        return l;
    }
}
