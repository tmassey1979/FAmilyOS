using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

public sealed partial class BudgetPage
{
    private static readonly Color BarTrack = Color.FromArgb("#1A2438");
    private static readonly Color BarFill = Color.FromArgb("#45F3FF");
    private static readonly Color BarWarn = Color.FromArgb("#F5A524");
    private static readonly Color BarGood = Color.FromArgb("#3DDC97");
    private static readonly Color BarDebt = Color.FromArgb("#FF6B6B");

    private void RebuildDashboard()
    {
        _dashboard.Children.Clear();

        var assets = _accountCache
            .Where(a => !string.Equals(a.AccountType, "Credit", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var debts = _accountCache
            .Where(a => string.Equals(a.AccountType, "Credit", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var assetTotal = assets.Sum(a => a.BalanceUsd);
        var debtTotal = debts.Sum(a => Math.Abs(a.BalanceUsd));
        var envelopeTotal = _envelopeCache.Sum(e => e.BalanceUsd);
        var net = assetTotal - debtTotal;

        var heroNet = new Label
        {
            Text = $"${net:0.00}",
            FontSize = 32,
            FontAttributes = FontAttributes.Bold
        };
        heroNet.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var heroCaption = new Label
        {
            Text = "Net (accounts − credit balances)",
            FontSize = 12
        };
        heroCaption.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var metrics = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            },
            ColumnSpacing = 8
        };
        metrics.Add(MetricTile("Assets", $"${assetTotal:0.00}"), 0, 0);
        metrics.Add(MetricTile("Debt", $"${debtTotal:0.00}"), 1, 0);
        metrics.Add(MetricTile("Envelopes", $"${envelopeTotal:0.00}"), 2, 0);

        _dashboard.Children.Add(Card(new VerticalStackLayout
        {
            Spacing = 6,
            Children = { heroNet, heroCaption, metrics }
        }));

        if (_accountCache.Count > 0)
        {
            var maxBal = Math.Max(1.0, (double)_accountCache.Max(a => Math.Abs(a.BalanceUsd)));
            var bars = new VerticalStackLayout { Spacing = 8 };
            bars.Children.Add(DashTitle("Account balances"));
            foreach (var a in _accountCache.OrderByDescending(a => Math.Abs(a.BalanceUsd)))
            {
                var isDebt = string.Equals(a.AccountType, "Credit", StringComparison.OrdinalIgnoreCase);
                bars.Children.Add(LabeledBar(
                    $"{a.Name} · {a.AccountType}",
                    $"${a.BalanceUsd:0.00}",
                    Math.Abs((double)a.BalanceUsd) / maxBal,
                    isDebt ? BarDebt : BarFill));
            }
            _dashboard.Children.Add(Card(bars));
        }

        if (_envelopeCache.Count > 0)
        {
            var maxEnv = Math.Max(1.0, (double)_envelopeCache.Max(e => Math.Abs(e.BalanceUsd)));
            var bars = new VerticalStackLayout { Spacing = 8 };
            bars.Children.Add(DashTitle("Envelope allocation"));
            bars.Children.Add(Muted("Zero-based idea: every dollar in an envelope has a job."));
            foreach (var e in _envelopeCache.OrderByDescending(e => e.BalanceUsd))
            {
                bars.Children.Add(LabeledBar(
                    e.Name + (string.IsNullOrWhiteSpace(e.Category) ? "" : $" · {e.Category}"),
                    $"${e.BalanceUsd:0.00}",
                    Math.Abs((double)e.BalanceUsd) / maxEnv,
                    BarGood));
            }
            _dashboard.Children.Add(Card(bars));
        }

        var upcoming = _billCache
            .Where(b => string.Equals(b.Status, "Active", StringComparison.OrdinalIgnoreCase)
                        && b.NextDueUtc is not null
                        && b.NextDueUtc <= DateTime.UtcNow.AddDays(14))
            .OrderBy(b => b.NextDueUtc)
            .ToList();
        if (upcoming.Count > 0)
        {
            var dueSum = upcoming.Sum(b => b.AmountUsd);
            var box = new VerticalStackLayout { Spacing = 6 };
            box.Children.Add(DashTitle($"Bills due (14d) · ${dueSum:0.00}"));
            foreach (var b in upcoming.Take(6))
            {
                var line = new Label
                {
                    Text = $"{b.NextDueUtc:MMM d} · {b.Name} · ${b.AmountUsd:0.00}",
                    FontSize = 13
                };
                line.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
                box.Children.Add(line);
            }
            _dashboard.Children.Add(Card(box));
        }

        _dashboard.Children.Add(BuildMoneyPlanCard(assets, debts, assetTotal, debtTotal));
    }

    private View BuildMoneyPlanCard(
        List<PhysicalAccountDto> assets,
        List<PhysicalAccountDto> debts,
        decimal assetTotal,
        decimal debtTotal)
    {
        var stack = new VerticalStackLayout { Spacing = 10 };
        stack.Children.Add(DashTitle("Money plan"));
        stack.Children.Add(Muted(
            "Guided by common household budgeting practices popularized by teachers like Dave Ramsey: " +
            "budget every dollar, build a starter emergency fund, then attack debt smallest-balance first."));

        var efAccounts = assets.Where(a =>
            string.Equals(a.AccountType, "Savings", StringComparison.OrdinalIgnoreCase)
            || a.Name.Contains("emergency", StringComparison.OrdinalIgnoreCase)
            || a.Name.Contains("rainy", StringComparison.OrdinalIgnoreCase)).ToList();
        var efEnvelopes = _envelopeCache.Where(e =>
            (e.Category ?? "").Contains("emergency", StringComparison.OrdinalIgnoreCase)
            || e.Name.Contains("emergency", StringComparison.OrdinalIgnoreCase)
            || e.Name.Contains("rainy", StringComparison.OrdinalIgnoreCase)).ToList();
        var efTotal = efAccounts.Sum(a => a.BalanceUsd) + efEnvelopes.Sum(e => e.BalanceUsd);
        const decimal starterGoal = 1000m;
        var efPct = Math.Min(1.0, (double)efTotal / (double)starterGoal);

        var efLabel = new Label
        {
            Text = $"Starter emergency fund: ${efTotal:0.00} / ${starterGoal:0}",
            FontSize = 14,
            FontAttributes = FontAttributes.Bold
        };
        efLabel.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        stack.Children.Add(efLabel);
        stack.Children.Add(ProgressTrack(efPct, efPct >= 1 ? BarGood : BarWarn));
        if (efPct < 1)
            stack.Children.Add(Muted("Tip: park the first $1,000 in a named Savings account or Emergency envelope before aggressive investing."));
        else
            stack.Children.Add(Muted("Starter fund looks funded. Next: grow toward 3–6 months of essential expenses."));

        if (debts.Count > 0)
        {
            var snowLabel = new Label
            {
                Text = "Debt snowball (smallest balance first)",
                FontSize = 14,
                FontAttributes = FontAttributes.Bold,
                Margin = new Thickness(0, 6, 0, 0)
            };
            snowLabel.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
            stack.Children.Add(snowLabel);
            stack.Children.Add(Muted($"Credit balances total ${debtTotal:0.00}. Pay minimums on all; put extra on #1."));
            var ordered = debts.OrderBy(d => Math.Abs(d.BalanceUsd)).ToList();
            var debtTotalD = Math.Max(1.0, (double)debtTotal);
            for (var i = 0; i < ordered.Count; i++)
            {
                var d = ordered[i];
                var rank = i == 0 ? "→ Focus" : $"#{i + 1}";
                stack.Children.Add(LabeledBar(
                    $"{rank} · {d.Name}",
                    $"${Math.Abs(d.BalanceUsd):0.00}",
                    Math.Abs((double)d.BalanceUsd) / debtTotalD,
                    i == 0 ? BarWarn : BarDebt));
            }
        }
        else
        {
            stack.Children.Add(Muted("No credit accounts on file — great. Keep consumer debt at zero while funding envelopes."));
        }

        if (_envelopeCache.Count == 0)
            stack.Children.Add(Muted("Next step: create envelopes (Housing, Food, Transport, Giving, Fun) so spending is planned before it happens."));
        else if (_envelopeCache.Sum(e => e.BalanceUsd) <= 0 && assetTotal > 0)
            stack.Children.Add(Muted("You have account balances but empty envelopes. Fund envelopes from checking so the plan matches the money."));

        return Card(stack);
    }

    private static View MetricTile(string label, string value)
    {
        var t = new Label { Text = label, FontSize = 11 };
        t.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        var v = new Label { Text = value, FontSize = 15, FontAttributes = FontAttributes.Bold };
        v.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var border = new Border { Padding = new Thickness(10, 8), Content = new VerticalStackLayout { Spacing = 2, Children = { t, v } } };
        border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return border;
    }

    private static Label DashTitle(string text)
    {
        var l = new Label { Text = text, FontSize = 16, FontAttributes = FontAttributes.Bold };
        l.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        return l;
    }

    private static View LabeledBar(string label, string value, double ratio, Color fill)
    {
        ratio = Math.Clamp(ratio, 0.02, 1.0);
        var name = new Label { Text = label, FontSize = 12, LineBreakMode = LineBreakMode.TailTruncation };
        name.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        var amt = new Label { Text = value, FontSize = 12, HorizontalTextAlignment = TextAlignment.End };
        amt.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        var row = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8
        };
        row.Add(name, 0, 0);
        row.Add(amt, 1, 0);
        return new VerticalStackLayout { Spacing = 4, Children = { row, ProgressTrack(ratio, fill) } };
    }

    private static View ProgressTrack(double ratio, Color fill)
    {
        ratio = Math.Clamp(ratio, 0, 1);
        var track = new Grid { HeightRequest = 12, BackgroundColor = BarTrack };
        track.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(Math.Max(ratio, 0.001), GridUnitType.Star)));
        track.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(Math.Max(1 - ratio, 0.001), GridUnitType.Star)));
        track.Add(new BoxView { Color = fill, CornerRadius = 4 }, 0, 0);
        return track;
    }

    private static Border Card(View content)
    {
        var border = new Border { Padding = 14, Content = content };
        border.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return border;
    }
}
