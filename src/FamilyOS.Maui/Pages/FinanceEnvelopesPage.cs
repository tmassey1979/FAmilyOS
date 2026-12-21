using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

/// <summary>Envelope detail — fund, spend, transfer, ledger, allowances.</summary>
public sealed class FinanceEnvelopesPage : ContentPage
{
    private readonly FinanceApiClient _api;
    private readonly FamilyApiClient _familyApi;
    private readonly VerticalStackLayout _list = new() { Spacing = 10 };
    private readonly VerticalStackLayout _allowances = new() { Spacing = 8 };
    private readonly Label _status = new() { FontSize = 13 };
    private bool _loading;
    private List<BudgetEnvelopeDto> _envelopes = [];
    private List<AllowanceDto> _allowanceCache = [];
    private decimal _starValueInUsd = 0.01m;

    public FinanceEnvelopesPage(FinanceApiClient api, FamilyApiClient familyApi)
    {
        _api = api;
        _familyApi = familyApi;
        Title = "Envelopes";
        _status.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var add = new Button { Text = "New envelope" };
        add.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        add.Clicked += async (_, _) => await CreateAsync();

        var title = new Label { Text = "Envelopes", FontSize = 24, FontAttributes = FontAttributes.Bold };
        title.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var sub = new Label { Text = "Fund, spend, transfer · allowances", FontSize = 13 };
        sub.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var allowHeading = new Label { Text = "Allowances", FontSize = 18, FontAttributes = FontAttributes.Bold, Margin = new Thickness(0, 12, 0, 0) };
        allowHeading.SetDynamicResource(Label.TextColorProperty, "TextPrimary");

        Content = new RefreshView
        {
            Command = new Command(async () => await LoadAsync()),
            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Padding = new Thickness(18, 12),
                    Spacing = 12,
                    Children = { title, sub, _status, _list, add, allowHeading, _allowances }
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
        _allowances.Children.Clear();
        try
        {
            var envTask = _api.ListEnvelopesAsync();
            var allTask = _api.ListAllowancesAsync();
            var familyTask = _familyApi.GetFamilyAsync();
            await Task.WhenAll(envTask, allTask, familyTask);
            _envelopes = envTask.Result;
            _allowanceCache = allTask.Result;
            _starValueInUsd = familyTask.Result.StarValueInUsd;
            _status.Text = "";

            if (_envelopes.Count == 0)
                _list.Children.Add(Muted("No envelopes yet. Create one to start budgeting."));
            else
                foreach (var e in _envelopes.OrderBy(x => x.Name))
                    _list.Children.Add(Card(e));

            if (_allowanceCache.Count == 0)
                _allowances.Children.Add(Muted("No allowances configured."));
            else
                foreach (var a in _allowanceCache.OrderBy(x => x.Name))
                    _allowances.Children.Add(AllowanceCard(a));
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not load envelopes."; }
        finally { _loading = false; }
    }

    private View Card(BudgetEnvelopeDto e)
    {
        var name = new Label { Text = e.Name, FontSize = 16, FontAttributes = FontAttributes.Bold };
        name.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var bits = new List<string> { e.Status, e.BackingKind };
        if (!string.IsNullOrWhiteSpace(e.Category)) bits.Insert(0, e.Category);
        var meta = new Label { Text = string.Join(" · ", bits), FontSize = 12 };
        meta.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        var balance = new Label
        {
            Text = string.Equals(e.Currency, "Stars", StringComparison.OrdinalIgnoreCase)
                ? $"⭐ {e.BalanceMinor:N0}  ·  {(e.BalanceMinor * _starValueInUsd):C}"
                : $"${e.BalanceUsd:0.00}",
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
        row.Children.Add(Chip("Fund", async () => await FundAsync(e)));
        row.Children.Add(Chip("Spend", async () => await ExpenseAsync(e)));
        row.Children.Add(Chip("Transfer", async () => await TransferAsync(e)));
        row.Children.Add(Chip("Ledger", async () => await ShowLedgerAsync(e)));
        if (string.Equals(e.Status, "Active", StringComparison.OrdinalIgnoreCase))
            row.Children.Add(Chip("Archive", async () => await ArchiveAsync(e)));

        var border = new Border { Padding = 14, Content = new VerticalStackLayout { Spacing = 10, Children = { grid, row } } };
        border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return border;
    }

    private View AllowanceCard(AllowanceDto a)
    {
        var name = new Label { Text = a.Name, FontSize = 15, FontAttributes = FontAttributes.Bold };
        name.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var meta = new Label
        {
            Text = $"${a.AmountUsd:0.00} · {a.Cadence} · {a.Status}" +
                    (a.NextPayoutUtc is { } next ? $" · next {next:MMM d}" : ""),
            FontSize = 12
        };
        meta.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var row = new FlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap
        };
        if (string.Equals(a.Status, "Active", StringComparison.OrdinalIgnoreCase))
            row.Children.Add(Chip("Pause", async () => await PauseAllowanceAsync(a)));
        else if (string.Equals(a.Status, "Paused", StringComparison.OrdinalIgnoreCase))
            row.Children.Add(Chip("Resume", async () => await ResumeAllowanceAsync(a)));
        if (!string.Equals(a.Status, "Ended", StringComparison.OrdinalIgnoreCase))
            row.Children.Add(Chip("End", async () => await EndAllowanceAsync(a)));

        var border = new Border
        {
            Padding = 12,
            Content = new VerticalStackLayout { Spacing = 8, Children = { name, meta, row } }
        };
        border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return border;
    }

    private async Task CreateAsync()
    {
        var name = await DisplayPromptAsync("New envelope", "Name", "Create", "Cancel", maxLength: 80);
        if (string.IsNullOrWhiteSpace(name)) return;
        var category = await DisplayPromptAsync("Category (optional)", "e.g. Groceries, Fun", "Save", "Skip", maxLength: 40);
        Guid? ownerMemberId = null;
        try
        {
            var family = await _familyApi.GetMyFamilyAsync();
            var members = family.Members.Where(member => member.IsActive).ToList();
            var sharedOption = "Shared household";
            var memberOptions = members.Select(member => $"{member.DisplayName} — {member.Role}").ToList();
            var options = new[] { sharedOption }.Concat(memberOptions).ToArray();
            var selected = await DisplayActionSheet("Who is this envelope for?", "Cancel", null, options);
            if (string.IsNullOrWhiteSpace(selected) || selected == "Cancel") return;
            if (selected != sharedOption)
            {
                var index = memberOptions.IndexOf(selected);
                if (index < 0) return;
                ownerMemberId = members[index].Id;
            }

            await _api.CreateEnvelopeAsync(
                name.Trim(),
                string.IsNullOrWhiteSpace(category) ? null : category.Trim(),
                ownerMemberId: ownerMemberId);
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not create envelope."; }
    }

    private async Task FundAsync(BudgetEnvelopeDto e)
    {
        var amt = await DisplayPromptAsync("Fund envelope", $"{e.Name} — amount (USD)", "Fund", "Cancel", keyboard: Keyboard.Numeric);
        if (!decimal.TryParse(amt, out var usd) || usd <= 0) return;
        try
        {
            await _api.FundAsync(e.Id, (long)Math.Round(usd * 100m));
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not fund."; }
    }

    private async Task ExpenseAsync(BudgetEnvelopeDto e)
    {
        var amt = await DisplayPromptAsync("Spend from envelope", $"{e.Name} — amount (USD)", "Spend", "Cancel", keyboard: Keyboard.Numeric);
        if (!decimal.TryParse(amt, out var usd) || usd <= 0) return;
        var memo = await DisplayPromptAsync("Memo (optional)", "What was this for?", "Save", "Skip", maxLength: 120);
        try
        {
            await _api.ExpenseAsync(e.Id, (long)Math.Round(usd * 100m), string.IsNullOrWhiteSpace(memo) ? null : memo.Trim());
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not record expense."; }
    }

    private async Task TransferAsync(BudgetEnvelopeDto source)
    {
        var others = _envelopes.Where(x => x.Id != source.Id && string.Equals(x.Status, "Active", StringComparison.OrdinalIgnoreCase)).ToList();
        if (others.Count == 0)
        {
            await DisplayAlert("Transfer", "Need another active envelope to transfer into.", "OK");
            return;
        }
        var labels = others.Select(x => x.Name).ToArray();
        var pick = await DisplayActionSheet("Transfer to", "Cancel", null, labels);
        if (string.IsNullOrEmpty(pick) || pick == "Cancel") return;
        var target = others.FirstOrDefault(x => x.Name == pick);
        if (target is null) return;
        var amt = await DisplayPromptAsync("Transfer amount", $"{source.Name} → {target.Name} (USD)", "Transfer", "Cancel", keyboard: Keyboard.Numeric);
        if (!decimal.TryParse(amt, out var usd) || usd <= 0) return;
        try
        {
            await _api.TransferAsync(source.Id, target.Id, (long)Math.Round(usd * 100m));
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not transfer."; }
    }

    private async Task ShowLedgerAsync(BudgetEnvelopeDto e)
    {
        try
        {
            var entries = await _api.GetLedgerAsync(e.Id, 30);
            var body = new VerticalStackLayout { Spacing = 8, Padding = 16 };
            body.Children.Add(new Label { Text = $"{e.Name} ledger", FontSize = 20, FontAttributes = FontAttributes.Bold });
            if (entries.Count == 0)
                body.Children.Add(Muted("No movements yet."));
            else
            {
                foreach (var entry in entries.OrderByDescending(x => x.OccurredAtUtc))
                {
                    var line = new Label
                    {
                        Text = $"{entry.OccurredAtUtc:MMM d HH:mm} · {entry.Kind} · ${entry.AmountMinor / 100m:0.00}" +
                                (string.IsNullOrWhiteSpace(entry.Memo) ? "" : $" — {entry.Memo}"),
                        FontSize = 13,
                        LineBreakMode = LineBreakMode.WordWrap
                    };
                    line.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
                    body.Children.Add(line);
                }
            }
            await Navigation.PushModalAsync(new NavigationPage(new ContentPage
            {
                Title = "Ledger",
                Content = new ScrollView { Content = body }
            }));
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not load ledger."; }
    }

    private async Task ArchiveAsync(BudgetEnvelopeDto e)
    {
        if (!await DisplayAlert("Archive", $"Archive {e.Name}? Balance should be zero.", "Archive", "Cancel")) return;
        try
        {
            await _api.ArchiveAsync(e.Id);
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not archive."; }
    }

    private async Task PauseAllowanceAsync(AllowanceDto a)
    {
        try { await _api.PauseAllowanceAsync(a.Id); await LoadAsync(); }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not pause allowance."; }
    }

    private async Task ResumeAllowanceAsync(AllowanceDto a)
    {
        try { await _api.ResumeAllowanceAsync(a.Id); await LoadAsync(); }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not resume allowance."; }
    }

    private async Task EndAllowanceAsync(AllowanceDto a)
    {
        if (!await DisplayAlert("End allowance", $"End {a.Name}?", "End", "Cancel")) return;
        try { await _api.EndAllowanceAsync(a.Id); await LoadAsync(); }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not end allowance."; }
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
