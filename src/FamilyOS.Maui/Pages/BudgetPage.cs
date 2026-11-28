using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

/// <summary>Household budget envelopes and allowances (finance module).</summary>
public sealed class BudgetPage : ContentPage
{
    private readonly FinanceApiClient _api;
    private readonly VerticalStackLayout _envelopes = new() { Spacing = 10 };
    private readonly VerticalStackLayout _allowances = new() { Spacing = 10 };
    private readonly Label _status = new() { FontSize = 13 };
    private readonly Label _total = new() { FontSize = 22, FontAttributes = FontAttributes.Bold };
    private readonly Button _refresh = new() { Text = "Refresh" };
    private readonly Button _newEnvelope = new() { Text = "New envelope" };
    private readonly Button _applyDue = new() { Text = "Apply due allowances" };
    private bool _loading;

    public BudgetPage(FinanceApiClient api)
    {
        _api = api;
        Title = "Budget";

        _status.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        _total.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        _refresh.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        _newEnvelope.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        _applyDue.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");

        _refresh.Clicked += async (_, _) => await LoadAsync();
        _newEnvelope.Clicked += async (_, _) => await CreateEnvelopeAsync();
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
            Text = "Virtual envelopes and allowances in USD. Overdrafts are blocked — transfer funds first.",
            FontSize = 13,
            LineBreakMode = LineBreakMode.WordWrap
        };
        subtitle.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var actions = new HorizontalStackLayout
        {
            Spacing = 10,
            Children = { _newEnvelope, _applyDue }
        };

        var root = new VerticalStackLayout
        {
            Padding = new Thickness(18, 12),
            Spacing = 14,
            Children =
            {
                header,
                subtitle,
                _total,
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
            var envelopesTask = _api.ListEnvelopesAsync();
            var allowancesTask = _api.ListAllowancesAsync();
            await Task.WhenAll(envelopesTask, allowancesTask);

            var envelopes = envelopesTask.Result;
            var allowances = allowancesTask.Result;

            _envelopes.Children.Clear();
            _allowances.Children.Clear();

            var totalUsd = envelopes.Sum(e => e.BalanceUsd);
            _total.Text = $"Household total  ${totalUsd:0.00}";

            if (envelopes.Count == 0)
            {
                _envelopes.Children.Add(Muted("No envelopes yet. Create one to start tracking spending."));
            }
            else
            {
                foreach (var env in envelopes.OrderBy(e => e.Name))
                    _envelopes.Children.Add(EnvelopeCard(env));
            }

            if (allowances.Count == 0)
            {
                _allowances.Children.Add(Muted("No allowances configured."));
            }
            else
            {
                foreach (var a in allowances.OrderBy(a => a.Name))
                    _allowances.Children.Add(AllowanceCard(a));
            }

            _status.Text = $"{envelopes.Count} envelope(s) · {allowances.Count} allowance(s)";
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Timed out. Pull to refresh.";
        }
        catch (FamilyApiException ex)
        {
            _status.Text = ex.Message;
        }
        catch (HttpRequestException)
        {
            _status.Text = "Could not reach FamilyOS. Check your connection.";
        }
        catch (Exception)
        {
            _status.Text = "Something went wrong while loading budgets.";
        }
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
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 12
        };
        grid.Add(new VerticalStackLayout { Spacing = 2, Children = { name, meta } }, 0, 0);
        grid.Add(balance, 1, 0);

        var fund = new Button
        {
            Text = "Fund",
            FontSize = 13,
            HeightRequest = 36,
            Padding = new Thickness(14, 0),
            HorizontalOptions = LayoutOptions.Start
        };
        fund.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");
        fund.Clicked += async (_, _) => await FundEnvelopeAsync(env);

        var body = new VerticalStackLayout { Spacing = 10, Children = { grid, fund } };
        var border = new Border { Padding = 14, Content = body };
        border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return border;
    }

    private View AllowanceCard(AllowanceDto a)
    {
        var name = new Label { Text = a.Name, FontSize = 16, FontAttributes = FontAttributes.Bold };
        name.SetDynamicResource(Label.TextColorProperty, "TextPrimary");

        var next = a.NextPayoutUtc is null
            ? a.Status
            : $"{a.Status} · next {a.NextPayoutUtc:MMM d}";
        var meta = new Label
        {
            Text = $"{a.Cadence} · ${a.AmountUsd:0.00} · {next}",
            FontSize = 12
        };
        meta.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var body = new VerticalStackLayout { Spacing = 4, Children = { name, meta } };
        var border = new Border { Padding = 14, Content = body };
        border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return border;
    }

    private static Label Muted(string text)
    {
        var label = new Label { Text = text, FontSize = 13, LineBreakMode = LineBreakMode.WordWrap };
        label.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        return label;
    }

    private async Task CreateEnvelopeAsync()
    {
        var name = await DisplayPromptAsync("New envelope", "Name", "Create", "Cancel", "Groceries", maxLength: 80);
        if (string.IsNullOrWhiteSpace(name)) return;

        var fundText = await DisplayPromptAsync("Initial funding", "Amount in USD (optional)", "Create", "Skip", "0", keyboard: Keyboard.Numeric);
        long minor = 0;
        if (decimal.TryParse(fundText, out var usd) && usd > 0)
            minor = (long)Math.Round(usd * 100m);

        try
        {
            await _api.CreateEnvelopeAsync(name.Trim(), initialFundMinor: minor);
            _status.Text = $"Created “{name.Trim()}”.";
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch { _status.Text = "Could not create envelope."; }
    }

    private async Task FundEnvelopeAsync(BudgetEnvelopeDto env)
    {
        var fundText = await DisplayPromptAsync($"Fund {env.Name}", "Amount in USD", "Fund", "Cancel", keyboard: Keyboard.Numeric);
        if (!decimal.TryParse(fundText, out var usd) || usd <= 0) return;

        try
        {
            await _api.FundAsync(env.Id, (long)Math.Round(usd * 100m), "Manual top-up");
            _status.Text = $"Funded {env.Name} with ${usd:0.00}.";
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch { _status.Text = "Could not fund envelope."; }
    }

    private async Task ApplyDueAsync()
    {
        try
        {
            // ApplyDueAllowances returns int via custom path; use list+status for UX if post shape differs.
            var envelopesBefore = await _api.ListEnvelopesAsync();
            await _api.ApplyDueAllowancesAsync();
            await LoadAsync();
            _status.Text = "Applied due allowances (skipped if source lacked funds)."
                + (envelopesBefore.Count == 0 ? "" : "");
        }
        catch (FamilyApiException ex) { _status.Text = ex.Message; }
        catch { _status.Text = "Could not apply allowances."; }
    }
}
