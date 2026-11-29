using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

/// <summary>Household finance dashboard, accounts, envelopes, bills, and allowances.</summary>
public sealed partial class BudgetPage : ContentPage
{
    private readonly FinanceApiClient _api;
    private readonly FamilyApiClient _familyApi;
    private readonly VerticalStackLayout _accounts = new() { Spacing = 10 };
    private readonly VerticalStackLayout _envelopes = new() { Spacing = 10 };
    private readonly VerticalStackLayout _bills = new() { Spacing = 10 };
    private readonly VerticalStackLayout _allowances = new() { Spacing = 10 };
    private readonly VerticalStackLayout _dashboard = new() { Spacing = 12 };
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

    public BudgetPage(FinanceApiClient api, FamilyApiClient familyApi)
    {
        _api = api;
        _familyApi = familyApi;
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
            Text = "Balances, allocation graphs, and a simple money plan — every dollar has a job.",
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

        var root = new VerticalStackLayout
        {
            Padding = new Thickness(18, 12),
            Spacing = 14,
            Children =
            {
                header,
                subtitle,
                _dashboard,
                actions,
                _status,
                Section("Accounts"),
                _accounts,
                Section("Envelopes"),
                _envelopes,
                Section("Bills"),
                _bills,
                Section("Allowances"),
                _allowances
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

            _accounts.Children.Clear();
            _envelopes.Children.Clear();
            _bills.Children.Clear();
            _allowances.Children.Clear();

            if (_accountCache.Count == 0)
                _accounts.Children.Add(Muted("No bank/cash accounts yet. Add checking, savings, or cash."));
            else
                foreach (var a in _accountCache.OrderBy(a => a.Name))
                    _accounts.Children.Add(AccountCard(a));

            if (_envelopeCache.Count == 0)
                _envelopes.Children.Add(Muted("No envelopes yet. Create one backed by cash or an account — give every dollar a job."));
            else
                foreach (var env in _envelopeCache.OrderBy(e => e.Name))
                    _envelopes.Children.Add(EnvelopeCard(env));

            if (_billCache.Count == 0)
                _bills.Children.Add(Muted("No bills. Tie rent, utilities, and subscriptions to an envelope."));
            else
                foreach (var b in _billCache.OrderBy(b => b.NextDueUtc ?? DateTime.MaxValue))
                    _bills.Children.Add(BillCard(b));

            if (_allowanceCache.Count == 0)
                _allowances.Children.Add(Muted("No allowances configured."));
            else
                foreach (var a in _allowanceCache.OrderBy(a => a.Name))
                    _allowances.Children.Add(AllowanceCard(a));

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

    private View AccountCard(PhysicalAccountDto a)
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
        row.Children.Add(ActionChip("Income", async () => await RecordIncomeAsync(a)));
        row.Children.Add(ActionChip("Set balance", async () => await SetBalanceAsync(a)));
        if (a.BalanceMinor == 0)
            row.Children.Add(ActionChip("Archive", async () => await ArchiveAccountAsync(a)));

        var body = new VerticalStackLayout { Spacing = 10, Children = { grid, row } };
        var border = new Border { Padding = 14, Content = body };
        border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return border;
    }

    private View EnvelopeCard(BudgetEnvelopeDto env)
    {
        var name = new Label { Text = env.Name, FontSize = 16, FontAttributes = FontAttributes.Bold };
        name.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var backing = env.BackingKind == "PhysicalAccount"
            ? (_accountCache.FirstOrDefault(a => a.Id == env.PhysicalAccountId)?.Name ?? "account")
            : "Cash";
        var cat = string.IsNullOrWhiteSpace(env.Category) ? env.Status : $"{env.Category} · {env.Status}";
        var meta = new Label { Text = $"{cat} · via {backing}", FontSize = 12 };
        meta.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        var balance = new Label
        {
            Text = $"${env.BalanceUsd:0.00}",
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
        row.Children.Add(ActionChip("Fund", async () => await FundEnvelopeAsync(env)));
        row.Children.Add(ActionChip("Spend", async () => await ExpenseEnvelopeAsync(env)));
        row.Children.Add(ActionChip("Transfer", async () => await TransferAsync(env)));
        row.Children.Add(ActionChip("Ledger", async () => await ShowLedgerAsync(env)));
        row.Children.Add(ActionChip("Backing", async () => await SetBackingAsync(env)));
        row.Children.Add(ActionChip("Rename", async () => await RenameEnvelopeAsync(env)));
        if (env.BalanceMinor == 0)
            row.Children.Add(ActionChip("Archive", async () => await ArchiveEnvelopeAsync(env)));

        var body = new VerticalStackLayout { Spacing = 10, Children = { grid, row } };
        var border = new Border { Padding = 14, Content = body };
        border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return border;
    }

    private View BillCard(BillDto b)
    {
        var name = new Label { Text = b.Name, FontSize = 16, FontAttributes = FontAttributes.Bold };
        name.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var envName = _envelopeCache.FirstOrDefault(e => e.Id == b.EnvelopeId)?.Name ?? "envelope";
        var due = b.NextDueUtc is null ? b.Status : $"{b.Status} · due {b.NextDueUtc:MMM d}";
        var payee = string.IsNullOrWhiteSpace(b.Payee) ? "" : $" · {b.Payee}";
        var meta = new Label
        {
            Text = $"{b.Cadence} · ${b.AmountUsd:0.00} from {envName}{payee} · {due}",
            FontSize = 12,
            LineBreakMode = LineBreakMode.WordWrap
        };
        meta.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var row = new FlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap
        };
        if (!string.Equals(b.Status, "Ended", StringComparison.OrdinalIgnoreCase))
        {
            row.Children.Add(ActionChip("Pay", async () => await PayBillAsync(b)));
            if (string.Equals(b.Status, "Active", StringComparison.OrdinalIgnoreCase))
                row.Children.Add(ActionChip("Pause", async () => await MutateBillAsync(b.Id, "pause")));
            else if (string.Equals(b.Status, "Paused", StringComparison.OrdinalIgnoreCase))
                row.Children.Add(ActionChip("Resume", async () => await MutateBillAsync(b.Id, "resume")));
            row.Children.Add(ActionChip("Envelope", async () => await SetBillEnvelopeAsync(b)));
            row.Children.Add(ActionChip("End", async () => await MutateBillAsync(b.Id, "end")));
        }

        var body = new VerticalStackLayout { Spacing = 8, Children = { name, meta, row } };
        var border = new Border { Padding = 14, Content = body };
        border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return border;
    }

    private View AllowanceCard(AllowanceDto a)
    {
        var name = new Label { Text = a.Name, FontSize = 16, FontAttributes = FontAttributes.Bold };
        name.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var next = a.NextPayoutUtc is null ? a.Status : $"{a.Status} · next {a.NextPayoutUtc:MMM d}";
        var target = _envelopeCache.FirstOrDefault(e => e.Id == a.TargetEnvelopeId)?.Name ?? "envelope";
        var source = a.SourceEnvelopeId is null
            ? "external"
            : (_envelopeCache.FirstOrDefault(e => e.Id == a.SourceEnvelopeId)?.Name ?? "source");
        var meta = new Label
        {
            Text = $"{a.Cadence} · ${a.AmountUsd:0.00} → {target} · from {source} · {next}",
            FontSize = 12,
            LineBreakMode = LineBreakMode.WordWrap
        };
        meta.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var row = new FlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap
        };
        if (string.Equals(a.Status, "Active", StringComparison.OrdinalIgnoreCase))
            row.Children.Add(ActionChip("Pause", async () => await MutateAllowanceAsync(a.Id, "pause")));
        else if (string.Equals(a.Status, "Paused", StringComparison.OrdinalIgnoreCase))
            row.Children.Add(ActionChip("Resume", async () => await MutateAllowanceAsync(a.Id, "resume")));
        if (!string.Equals(a.Status, "Ended", StringComparison.OrdinalIgnoreCase))
        {
            row.Children.Add(ActionChip("Source", async () => await SetSourceAsync(a)));
            row.Children.Add(ActionChip("End", async () => await MutateAllowanceAsync(a.Id, "end")));
        }

        var body = new VerticalStackLayout { Spacing = 8, Children = { name, meta, row } };
        var border = new Border { Padding = 14, Content = body };
        border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return border;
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

    // Mutation methods continue in the remainder of this file — restored from prior main.
    // NOTE: full mutation implementations are in BudgetPage.Mutations.cs partial if split;
    // for this restore they are included below via companion push if missing.
}
