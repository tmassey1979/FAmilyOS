using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

/// <summary>Household budget envelopes and allowances (finance module).</summary>
public sealed class BudgetPage : ContentPage
{
    private readonly FinanceApiClient _api;
    private readonly FamilyApiClient _familyApi;
    private readonly VerticalStackLayout _envelopes = new() { Spacing = 10 };
    private readonly VerticalStackLayout _allowances = new() { Spacing = 10 };
    private readonly Label _status = new() { FontSize = 13 };
    private readonly Label _total = new() { FontSize = 22, FontAttributes = FontAttributes.Bold };
    private readonly Label _summary = new() { FontSize = 13, LineBreakMode = LineBreakMode.WordWrap };
    private readonly Button _refresh = new() { Text = "Refresh" };
    private readonly Button _newEnvelope = new() { Text = "New envelope" };
    private readonly Button _newAllowance = new() { Text = "New allowance" };
    private readonly Button _applyDue = new() { Text = "Apply due" };
    private bool _loading;
    private List<BudgetEnvelopeDto> _envelopeCache = [];
    private List<AllowanceDto> _allowanceCache = [];
    private FamilyDto? _family;

    public BudgetPage(FinanceApiClient api, FamilyApiClient familyApi)
    {
        _api = api;
        _familyApi = familyApi;
        Title = "Budget";

        _status.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        _total.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        _summary.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        _refresh.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _newEnvelope.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        _newAllowance.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _applyDue.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");

        _refresh.Clicked += async (_, _) => await LoadAsync();
        _newEnvelope.Clicked += async (_, _) => await CreateEnvelopeAsync();
        _newAllowance.Clicked += async (_, _) => await CreateAllowanceAsync();
        _applyDue.Clicked += async (_, _) => await ApplyDueAsync();

        var heading = new Label { Text = "Budget", FontSize = 26, FontAttributes = FontAttributes.Bold };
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
            Text = "USD envelopes. Spend and transfers cannot overdraft — move money first.",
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
        foreach (var b in new[] { _newEnvelope, _newAllowance, _applyDue })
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
                _total,
                _summary,
                actions,
                _status,
                Section("Envelopes"),
                _envelopes,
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
        _status.Text = "Loading budgets…";
        try
        {
            try { _family = await _familyApi.GetMyFamilyAsync(); } catch { /* optional */ }

            var envelopesTask = _api.ListEnvelopesAsync();
            var allowancesTask = _api.ListAllowancesAsync();
            await Task.WhenAll(envelopesTask, allowancesTask);

            _envelopeCache = envelopesTask.Result;
            _allowanceCache = allowancesTask.Result;

            _envelopes.Children.Clear();
            _allowances.Children.Clear();

            var totalUsd = _envelopeCache.Sum(e => e.BalanceUsd);
            _total.Text = $"Household total  ${totalUsd:0.00}";

            var activeAllowances = _allowanceCache.Count(a => string.Equals(a.Status, "Active", StringComparison.OrdinalIgnoreCase));
            var dueSoon = _allowanceCache.Count(a =>
                a.NextPayoutUtc is not null && a.NextPayoutUtc <= DateTime.UtcNow.AddDays(7)
                && string.Equals(a.Status, "Active", StringComparison.OrdinalIgnoreCase));
            var weeklyBurn = _allowanceCache
                .Where(a => string.Equals(a.Status, "Active", StringComparison.OrdinalIgnoreCase))
                .Sum(a => a.Cadence switch
                {
                    "Weekly" => a.AmountUsd,
                    "BiWeekly" => a.AmountUsd / 2m,
                    "Monthly" => a.AmountUsd / 4.345m,
                    _ => 0m
                });
            _summary.Text =
                $"{_envelopeCache.Count} envelope(s) · {activeAllowances} active allowance(s)"
                + (dueSoon > 0 ? $" · {dueSoon} due within 7 days" : "")
                + (weeklyBurn > 0 ? $" · ~${weeklyBurn:0.00}/wk planned" : "");

            if (_envelopeCache.Count == 0)
                _envelopes.Children.Add(Muted("No envelopes yet. Create one to start tracking spending."));
            else
                foreach (var env in _envelopeCache.OrderBy(e => e.Name))
                    _envelopes.Children.Add(EnvelopeCard(env));

            if (_allowanceCache.Count == 0)
                _allowances.Children.Add(Muted("No allowances configured. Parents can set weekly or monthly payouts."));
            else
                foreach (var a in _allowanceCache.OrderBy(a => a.Name))
                    _allowances.Children.Add(AllowanceCard(a));

            _status.Text = "Up to date.";
        }
        catch (OperationCanceledException) { _status.Text = "Timed out. Pull to refresh."; }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch (HttpRequestException) { _status.Text = "Could not reach FamilyOS. Check your connection."; }
        catch { _status.Text = "Something went wrong while loading budgets."; }
        finally
        {
            _loading = false;
            _refresh.IsEnabled = true;
        }
    }

    private View EnvelopeCard(BudgetEnvelopeDto env)
    {
        var name = new Label { Text = env.Name, FontSize = 16, FontAttributes = FontAttributes.Bold };
        name.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var meta = new Label
        {
            Text = string.IsNullOrWhiteSpace(env.Category) ? env.Status : $"{env.Category} · {env.Status}",
            FontSize = 12
        };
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
        row.Children.Add(ActionChip("Rename", async () => await RenameEnvelopeAsync(env)));
        if (env.BalanceMinor == 0)
            row.Children.Add(ActionChip("Archive", async () => await ArchiveEnvelopeAsync(env)));

        var body = new VerticalStackLayout { Spacing = 10, Children = { grid, row } };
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

    private static long? ParseUsdToMinor(string? text)
    {
        if (!decimal.TryParse(text, out var usd) || usd <= 0) return null;
        return (long)Math.Round(usd * 100m);
    }

    private async Task CreateEnvelopeAsync()
    {
        var name = await DisplayPromptAsync("New envelope", "Name", "Create", "Cancel", "Groceries", maxLength: 80);
        if (string.IsNullOrWhiteSpace(name)) return;
        var fundText = await DisplayPromptAsync("Initial funding", "Amount in USD (optional)", "Create", "Skip", "0", keyboard: Keyboard.Numeric);
        var minor = ParseUsdToMinor(fundText) ?? 0;
        try
        {
            await _api.CreateEnvelopeAsync(name.Trim(), initialFundMinor: minor);
            _status.Text = $"Created “{name.Trim()}”.";
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch { _status.Text = "Could not create envelope."; }
    }

    private async Task RenameEnvelopeAsync(BudgetEnvelopeDto env)
    {
        var name = await DisplayPromptAsync("Rename envelope", "New name", "Save", "Cancel", env.Name, maxLength: 80);
        if (string.IsNullOrWhiteSpace(name) || name.Trim() == env.Name) return;
        try
        {
            await _api.RenameAsync(env.Id, name.Trim());
            _status.Text = $"Renamed to “{name.Trim()}”.";
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch { _status.Text = "Could not rename envelope."; }
    }

    private async Task ArchiveEnvelopeAsync(BudgetEnvelopeDto env)
    {
        if (env.BalanceMinor != 0)
        {
            _status.Text = "Transfer the balance out before archiving.";
            return;
        }
        if (!await DisplayAlert("Archive envelope", $"Archive “{env.Name}”? Balance must stay at $0.", "Archive", "Cancel"))
            return;
        try
        {
            await _api.ArchiveAsync(env.Id);
            _status.Text = $"Archived {env.Name}.";
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch { _status.Text = "Could not archive envelope."; }
    }

    private async Task FundEnvelopeAsync(BudgetEnvelopeDto env)
    {
        var fundText = await DisplayPromptAsync($"Fund {env.Name}", "Amount in USD", "Fund", "Cancel", keyboard: Keyboard.Numeric);
        var minor = ParseUsdToMinor(fundText);
        if (minor is null) return;
        try
        {
            await _api.FundAsync(env.Id, minor.Value, "Manual top-up");
            _status.Text = $"Funded {env.Name} with ${minor.Value / 100m:0.00}.";
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch { _status.Text = "Could not fund envelope."; }
    }

    private async Task ExpenseEnvelopeAsync(BudgetEnvelopeDto env)
    {
        var amountText = await DisplayPromptAsync($"Spend from {env.Name}", "Amount in USD", "Spend", "Cancel", keyboard: Keyboard.Numeric);
        var minor = ParseUsdToMinor(amountText);
        if (minor is null) return;
        var memo = await DisplayPromptAsync("Memo", "What was this for? (optional)", "Save", "Skip", maxLength: 120);
        try
        {
            await _api.ExpenseAsync(env.Id, minor.Value, string.IsNullOrWhiteSpace(memo) ? null : memo.Trim());
            _status.Text = $"Recorded ${minor.Value / 100m:0.00} from {env.Name}.";
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch { _status.Text = "Could not record expense (insufficient funds?)."; }
    }

    private async Task TransferAsync(BudgetEnvelopeDto source)
    {
        var others = _envelopeCache.Where(e => e.Id != source.Id).OrderBy(e => e.Name).ToList();
        if (others.Count == 0)
        {
            _status.Text = "Create another envelope before transferring.";
            return;
        }

        var pick = await DisplayActionSheet("Transfer to", "Cancel", null, others.Select(o => o.Name).ToArray());
        if (string.IsNullOrEmpty(pick) || pick == "Cancel") return;
        var target = others.FirstOrDefault(o => o.Name == pick);
        if (target is null) return;

        var amountText = await DisplayPromptAsync($"Transfer {source.Name} → {target.Name}", "Amount in USD", "Transfer", "Cancel", keyboard: Keyboard.Numeric);
        var minor = ParseUsdToMinor(amountText);
        if (minor is null) return;

        try
        {
            await _api.TransferAsync(source.Id, target.Id, minor.Value, $"Transfer {source.Name} → {target.Name}");
            _status.Text = $"Moved ${minor.Value / 100m:0.00} to {target.Name}.";
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch { _status.Text = "Transfer failed (insufficient funds?)."; }
    }

    private async Task ShowLedgerAsync(BudgetEnvelopeDto env)
    {
        try
        {
            var entries = await _api.GetLedgerAsync(env.Id);
            if (entries.Count == 0)
            {
                await DisplayAlert(env.Name, "No ledger entries yet.", "OK");
                return;
            }

            var lines = entries
                .OrderByDescending(e => e.OccurredAtUtc)
                .Take(25)
                .Select(e =>
                {
                    var amt = e.AmountMinor / 100m;
                    var sign = amt >= 0 ? "+" : "";
                    var memo = string.IsNullOrWhiteSpace(e.Memo) ? e.Kind : e.Memo;
                    return $"{e.OccurredAtUtc:MMM d}  {sign}${amt:0.00}  {memo}";
                });
            await DisplayAlert($"{env.Name} ledger", string.Join("\n", lines), "OK");
        }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch { _status.Text = "Could not load ledger."; }
    }

    private async Task CreateAllowanceAsync()
    {
        if (_envelopeCache.Count == 0)
        {
            _status.Text = "Create an envelope first.";
            return;
        }

        var name = await DisplayPromptAsync("New allowance", "Name", "Next", "Cancel", "Weekly allowance", maxLength: 80);
        if (string.IsNullOrWhiteSpace(name)) return;

        var amountText = await DisplayPromptAsync("Amount", "USD per payout", "Next", "Cancel", "10", keyboard: Keyboard.Numeric);
        var minor = ParseUsdToMinor(amountText);
        if (minor is null) return;

        var cadence = await DisplayActionSheet("Cadence", "Cancel", null, "Weekly", "BiWeekly", "Monthly");
        if (string.IsNullOrEmpty(cadence) || cadence == "Cancel") return;

        var targetPick = await DisplayActionSheet("Target envelope", "Cancel", null, _envelopeCache.Select(e => e.Name).ToArray());
        if (string.IsNullOrEmpty(targetPick) || targetPick == "Cancel") return;
        var target = _envelopeCache.First(e => e.Name == targetPick);

        Guid? sourceId = null;
        var sourceNames = _envelopeCache.Where(e => e.Id != target.Id).Select(e => e.Name).ToList();
        if (sourceNames.Count > 0)
        {
            var sourcePick = await DisplayActionSheet("Source envelope (optional)", "None (external)", null, sourceNames.ToArray());
            if (!string.IsNullOrEmpty(sourcePick) && sourcePick != "None (external)")
                sourceId = _envelopeCache.First(e => e.Name == sourcePick).Id;
        }

        var beneficiaryId = _family?.CurrentMemberId ?? Guid.Empty;
        if (_family?.Members is { Count: > 0 } members)
        {
            var options = members.Where(m => m.IsActive).OrderBy(m => m.DisplayName).ToList();
            var pick = await DisplayActionSheet("Beneficiary", "Cancel", null, options.Select(m => m.DisplayName).ToArray());
            if (string.IsNullOrEmpty(pick) || pick == "Cancel") return;
            beneficiaryId = options.First(m => m.DisplayName == pick).Id;
        }
        if (beneficiaryId == Guid.Empty)
        {
            _status.Text = "Could not resolve a beneficiary member.";
            return;
        }

        try
        {
            await _api.CreateAllowanceAsync(
                name.Trim(), beneficiaryId, target.Id, minor.Value, cadence, sourceId);
            _status.Text = $"Created allowance “{name.Trim()}”.";
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch { _status.Text = "Could not create allowance."; }
    }

    private async Task SetSourceAsync(AllowanceDto a)
    {
        var options = new List<string> { "None (external fund)" };
        options.AddRange(_envelopeCache.Where(e => e.Id != a.TargetEnvelopeId).OrderBy(e => e.Name).Select(e => e.Name));
        var pick = await DisplayActionSheet("Source envelope", "Cancel", null, options.ToArray());
        if (string.IsNullOrEmpty(pick) || pick == "Cancel") return;

        Guid? sourceId = pick.StartsWith("None") ? null : _envelopeCache.First(e => e.Name == pick).Id;
        try
        {
            await _api.SetAllowanceSourceAsync(a.Id, sourceId);
            _status.Text = "Allowance source updated.";
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch { _status.Text = "Could not update source."; }
    }

    private async Task MutateAllowanceAsync(Guid id, string action)
    {
        try
        {
            if (action == "pause") await _api.PauseAllowanceAsync(id);
            else if (action == "resume") await _api.ResumeAllowanceAsync(id);
            else if (action == "end")
            {
                if (!await DisplayAlert("End allowance", "Stop future payouts for this allowance?", "End", "Cancel"))
                    return;
                await _api.EndAllowanceAsync(id);
            }
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch { _status.Text = "Could not update allowance."; }
    }

    private async Task ApplyDueAsync()
    {
        try
        {
            var applied = await _api.ApplyDueAllowancesAsync();
            await LoadAsync();
            _status.Text = applied == 0
                ? "No due allowances (or source envelopes lacked funds)."
                : $"Applied {applied} allowance payout(s).";
        }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch { _status.Text = "Could not apply allowances."; }
    }
}
