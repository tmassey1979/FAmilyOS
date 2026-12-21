using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

/// <summary>Bills detail — pay, pause, resume, end.</summary>
public sealed class FinanceBillsPage : ContentPage
{
    private readonly FinanceApiClient _api;
    private readonly VerticalStackLayout _list = new() { Spacing = 10 };
    private readonly Label _status = new() { FontSize = 13 };
    private bool _loading;
    private List<BillDto> _bills = [];
    private List<BudgetEnvelopeDto> _envelopes = [];

    public FinanceBillsPage(FinanceApiClient api)
    {
        _api = api;
        Title = "Bills";
        _status.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var add = new Button { Text = "New bill" };
        add.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
        add.Clicked += async (_, _) => await CreateAsync();

        var title = new Label { Text = "Bills", FontSize = 24, FontAttributes = FontAttributes.Bold };
        title.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var sub = new Label { Text = "Recurring · pay · pause", FontSize = 13 };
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
            var billsTask = _api.ListBillsAsync(includeEnded: true);
            var envTask = _api.ListEnvelopesAsync();
            await Task.WhenAll(billsTask, envTask);
            _bills = billsTask.Result;
            _envelopes = envTask.Result;
            _status.Text = "";

            if (_bills.Count == 0)
            {
                _list.Children.Add(Muted("No bills yet."));
                return;
            }

            foreach (var b in _bills.OrderBy(x => x.NextDueUtc ?? DateTime.MaxValue).ThenBy(x => x.Name))
                _list.Children.Add(Card(b));
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not load bills."; }
        finally { _loading = false; }
    }

    private View Card(BillDto b)
    {
        var name = new Label { Text = b.Name, FontSize = 16, FontAttributes = FontAttributes.Bold };
        name.SetDynamicResource(Label.TextColorProperty, "TextPrimary");

        var envName = _envelopes.FirstOrDefault(e => e.Id == b.EnvelopeId)?.Name ?? "envelope";
        var bits = new List<string> { b.Status, b.Cadence, envName };
        if (!string.IsNullOrWhiteSpace(b.Payee)) bits.Insert(0, b.Payee);
        if (b.NextDueUtc is { } due) bits.Add($"due {due:MMM d}");
        var meta = new Label { Text = string.Join(" · ", bits), FontSize = 12 };
        meta.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var amount = new Label
        {
            Text = $"${b.AmountUsd:0.00}",
            FontSize = 18,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.End
        };
        amount.SetDynamicResource(Label.TextColorProperty, "AccentGlow");

        var grid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 12
        };
        grid.Add(new VerticalStackLayout { Spacing = 2, Children = { name, meta } }, 0, 0);
        grid.Add(amount, 1, 0);

        var row = new FlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap
        };

        if (string.Equals(b.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            row.Children.Add(Chip("Pay", async () => await PayAsync(b)));
            row.Children.Add(Chip("Pause", async () => await PauseAsync(b)));
        }
        else if (string.Equals(b.Status, "Paused", StringComparison.OrdinalIgnoreCase))
        {
            row.Children.Add(Chip("Resume", async () => await ResumeAsync(b)));
        }

        if (!string.Equals(b.Status, "Ended", StringComparison.OrdinalIgnoreCase))
            row.Children.Add(Chip("End", async () => await EndAsync(b)));

        var border = new Border { Padding = 14, Content = new VerticalStackLayout { Spacing = 10, Children = { grid, row } } };
        border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return border;
    }

    private async Task CreateAsync()
    {
        var name = await DisplayPromptAsync("New bill", "Name", "Next", "Cancel", maxLength: 80);
        if (string.IsNullOrWhiteSpace(name)) return;

        var amt = await DisplayPromptAsync("Amount", "USD", "Next", "Cancel", keyboard: Keyboard.Numeric);
        if (!decimal.TryParse(amt, out var usd) || usd <= 0) return;

        var cadence = await DisplayActionSheet("Cadence", "Cancel", null, "Weekly", "Biweekly", "Monthly", "Quarterly", "Yearly");
        if (string.IsNullOrEmpty(cadence) || cadence == "Cancel") return;

        var activeEnvelopes = _envelopes.Where(e => string.Equals(e.Status, "Active", StringComparison.OrdinalIgnoreCase)).ToList();
        if (activeEnvelopes.Count == 0)
        {
            await DisplayAlert("New bill", "Create an envelope first so the bill has somewhere to draw from.", "OK");
            return;
        }

        var labels = activeEnvelopes.Select(e => e.Name).ToArray();
        var pick = await DisplayActionSheet("Pay from envelope", "Cancel", null, labels);
        if (string.IsNullOrEmpty(pick) || pick == "Cancel") return;
        var envelope = activeEnvelopes.FirstOrDefault(e => e.Name == pick);
        if (envelope is null) return;

        var payee = await DisplayPromptAsync("Payee (optional)", "Who gets paid?", "Create", "Skip", maxLength: 80);

        try
        {
            await _api.CreateBillAsync(
                name.Trim(),
                (long)Math.Round(usd * 100m),
                cadence,
                envelope.Id,
                payee: string.IsNullOrWhiteSpace(payee) ? null : payee.Trim());
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not create bill."; }
    }

    private async Task PayAsync(BillDto b)
    {
        var overrideAmt = await DisplayPromptAsync(
            "Pay bill",
            $"{b.Name} — leave blank for ${b.AmountUsd:0.00}, or enter actual amount",
            "Pay",
            "Cancel",
            keyboard: Keyboard.Numeric);

        long? actual = null;
        if (!string.IsNullOrWhiteSpace(overrideAmt))
        {
            if (!decimal.TryParse(overrideAmt, out var usd) || usd <= 0) return;
            actual = (long)Math.Round(usd * 100m);
        }

        try
        {
            await _api.PayBillAsync(b.Id, actual);
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not pay bill."; }
    }

    private async Task PauseAsync(BillDto b)
    {
        try { await _api.PauseBillAsync(b.Id); await LoadAsync(); }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not pause bill."; }
    }

    private async Task ResumeAsync(BillDto b)
    {
        try { await _api.ResumeBillAsync(b.Id); await LoadAsync(); }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not resume bill."; }
    }

    private async Task EndAsync(BillDto b)
    {
        if (!await DisplayAlert("End bill", $"End {b.Name}? It will no longer appear as due.", "End", "Cancel")) return;
        try { await _api.EndBillAsync(b.Id); await LoadAsync(); }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not end bill."; }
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
