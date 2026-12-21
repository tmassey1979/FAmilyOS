using FamilyOS.Maui.Services;
using Microsoft.Maui.Controls.Shapes;

namespace FamilyOS.Maui.Pages;

/// <summary>
/// Read-only personal money view for Child and Teen members. Spending and
/// transfers remain governed by the existing server-side envelope permissions;
/// purchase requests are handled in the Requests workflow.
/// </summary>
public sealed class MyMoneyPage : ContentPage
{
    private readonly FamilyApiClient _familyApi;
    private readonly FinanceApiClient _financeApi;
    private readonly VerticalStackLayout _content = new() { Spacing = 14, Padding = new Thickness(18, 14, 18, 24) };
    private bool _loading;

    public MyMoneyPage(FamilyApiClient familyApi, FinanceApiClient financeApi)
    {
        _familyApi = familyApi;
        _financeApi = financeApi;
        Title = "My Money";
        Content = new RefreshView
        {
            Command = new Command(async () => await LoadAsync()),
            Content = new ScrollView { Content = _content }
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
        _content.Children.Clear();
        _content.Children.Add(Heading("My money"));
        _content.Children.Add(Muted("Your balance and activity, straight from your family envelope."));
        try
        {
            var family = await _familyApi.GetMyFamilyAsync();
            var member = family.Members.FirstOrDefault(x => x.Id == family.CurrentMemberId);
            if (member is null || !(member.Role.Equals("Child", StringComparison.OrdinalIgnoreCase)
                || member.Role.Equals("Teen", StringComparison.OrdinalIgnoreCase)))
            {
                _content.Children.Add(Muted("This view is available to Child and Teen members."));
                return;
            }

            var envelopes = (await _financeApi.ListEnvelopesAsync())
                .Where(x => x.OwnerMemberId == member.Id)
                .OrderBy(x => x.Name)
                .ToList();

            if (envelopes.Count == 0)
            {
                _content.Children.Add(Card(new VerticalStackLayout
                {
                    Spacing = 8,
                    Children =
                    {
                        Heading("Your money space is ready"),
                        Muted("Ask a parent or guardian to set up your personal envelope.")
                    }
                }));
                return;
            }

            var totalMinor = envelopes.Sum(x => x.BalanceMinor);
            var currencies = envelopes.Select(x => x.Currency).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var totalText = currencies.Count == 1
                ? FormatBalance(totalMinor, currencies[0])
                : $"{envelopes.Count} envelopes";
            var totalBalance = new Label { Text = totalText, FontSize = 30, FontAttributes = FontAttributes.Bold };
            totalBalance.SetDynamicResource(Label.TextColorProperty, "AccentGlow");
            _content.Children.Add(Card(new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    Muted(member.Role.Equals("Child", StringComparison.OrdinalIgnoreCase) ? "AVAILABLE TO YOU" : "TOTAL AVAILABLE"),
                    totalBalance,
                    Muted("This is your current server-backed balance.")
                }
            }));

            var goals = await _financeApi.ListSavingsGoalsAsync();
            _content.Children.Add(Heading("Savings goals"));
            if (goals.Count == 0)
                _content.Children.Add(Muted("Pick something you want to save for. Your progress follows the balance in your personal wallet."));
            foreach (var goal in goals)
            {
                var progress = new ProgressBar
                {
                    Progress = Math.Clamp((double)(goal.ProgressPercent / 100m), 0d, 1d),
                    HeightRequest = 10
                };
                var progressText = goal.Currency.Equals("Stars", StringComparison.OrdinalIgnoreCase)
                    ? $"{goal.CurrentAmountMinor:N0} / {goal.TargetAmountMinor:N0} Stars"
                    : $"{FormatBalance(goal.CurrentAmountMinor, goal.Currency)} / {FormatBalance(goal.TargetAmountMinor, goal.Currency)}";
                _content.Children.Add(Card(new VerticalStackLayout
                {
                    Spacing = 8,
                    Children =
                    {
                        new Label { Text = goal.Name, FontSize = 17, FontAttributes = FontAttributes.Bold },
                        progress,
                        Muted(goal.IsAchieved ? "Goal reached! 🎉" : $"{progressText} · {goal.ProgressPercent:N0}%")
                    }
                }));
            }

            var goalName = new Entry { Placeholder = "What are you saving for?" };
            var goalTarget = new Entry
            {
                Placeholder = envelopes[0].Currency.Equals("Stars", StringComparison.OrdinalIgnoreCase)
                    ? "Target in whole Stars"
                    : "Target in cents (e.g. 2500 = $25.00)",
                Keyboard = Keyboard.Numeric
            };
            var addGoal = new Button { Text = "Create savings goal" };
            addGoal.SetDynamicResource(VisualElement.StyleProperty, "FoSecondaryButtonStyle");
            addGoal.Clicked += async (_, _) =>
            {
                if (string.IsNullOrWhiteSpace(goalName.Text)
                    || !long.TryParse(goalTarget.Text, out var targetAmount)
                    || targetAmount <= 0)
                {
                    await DisplayAlert("Check your goal", "Enter a name and a positive target amount.", "OK");
                    return;
                }

                try
                {
                    await _financeApi.CreateSavingsGoalAsync(member.Id, envelopes[0].Id,
                        goalName.Text.Trim(), targetAmount);
                    await LoadAsync();
                }
                catch (FamilyApiException ex)
                {
                    await DisplayAlert("Could not create goal", UserErrorMessage.From(ex), "OK");
                }
            };
            _content.Children.Add(Card(new VerticalStackLayout
            {
                Spacing = 8,
                Children = { goalName, goalTarget, addGoal }
            }));

            if (member.Role.Equals("Teen", StringComparison.OrdinalIgnoreCase))
            {
                _content.Children.Add(Heading("Track your spending"));
                _content.Children.Add(Muted("Record purchases from your own wallet so your balance and activity stay up to date."));
                var spendAmount = new Entry
                {
                    Placeholder = envelopes[0].Currency.Equals("Stars", StringComparison.OrdinalIgnoreCase)
                        ? "Amount in whole Stars"
                        : "Amount in cents",
                    Keyboard = Keyboard.Numeric
                };
                var spendMemo = new Entry { Placeholder = "What did you spend it on?" };
                var spendButton = new Button { Text = "Record spending" };
                spendButton.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
                spendButton.Clicked += async (_, _) =>
                {
                    if (!long.TryParse(spendAmount.Text, out var amount) || amount <= 0)
                    {
                        await DisplayAlert("Check the amount", "Enter a positive amount to record.", "OK");
                        return;
                    }

                    var unit = envelopes[0].Currency.Equals("Stars", StringComparison.OrdinalIgnoreCase)
                        ? "Stars"
                        : "cents";
                    var confirmed = await DisplayAlert("Confirm spending",
                        $"Record {amount:N0} {unit} from your wallet?", "Record", "Cancel");
                    if (!confirmed) return;

                    try
                    {
                        await _financeApi.ExpenseAsync(envelopes[0].Id, amount,
                            string.IsNullOrWhiteSpace(spendMemo.Text) ? "Teen spending" : spendMemo.Text.Trim());
                        await LoadAsync();
                    }
                    catch (FamilyApiException ex)
                    {
                        await DisplayAlert("Could not record spending", UserErrorMessage.From(ex), "OK");
                    }
                };
                _content.Children.Add(Card(new VerticalStackLayout
                {
                    Spacing = 8,
                    Children = { spendAmount, spendMemo, spendButton }
                }));
            }

            foreach (var envelope in envelopes)
            {
                _content.Children.Add(Heading(envelope.Name));
                _content.Children.Add(Card(new VerticalStackLayout
                {
                    Spacing = 6,
                    Children =
                    {
                        new Label { Text = FormatBalance(envelope.BalanceMinor, envelope.Currency), FontSize = 22, FontAttributes = FontAttributes.Bold },
                        Muted(string.IsNullOrWhiteSpace(envelope.Category) ? "Personal envelope" : envelope.Category!)
                    }
                }));

                var ledger = await _financeApi.GetLedgerAsync(envelope.Id, 30);
                if (ledger.Count == 0)
                {
                    _content.Children.Add(Muted("No activity yet. When money is earned or spent, it will show here."));
                    continue;
                }

                _content.Children.Add(Muted("RECENT ACTIVITY"));
                foreach (var entry in ledger.OrderByDescending(x => x.OccurredAtUtc))
                {
                    var amount = FormatBalance(entry.AmountMinor, envelope.Currency);
                    var row = new Grid
                    {
                        ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                        ColumnSpacing = 12
                    };
                    row.Add(new VerticalStackLayout
                    {
                        Spacing = 2,
                        Children =
                        {
                            new Label { Text = FriendlyKind(entry.Kind), FontSize = 14, FontAttributes = FontAttributes.Bold },
                            Muted(string.IsNullOrWhiteSpace(entry.Memo) ? entry.OccurredAtUtc.ToLocalTime().ToString("MMM d") : entry.Memo!)
                        }
                    }, 0, 0);
                    row.Add(new VerticalStackLayout
                    {
                        Spacing = 2,
                        HorizontalOptions = LayoutOptions.End,
                        Children =
                        {
                            new Label { Text = amount, FontSize = 14, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.End },
                            Muted($"Balance {FormatBalance(entry.BalanceAfterMinor, envelope.Currency)}")
                        }
                    }, 1, 0);
                    _content.Children.Add(Card(row));
                }
            }

            var request = new Button { Text = "Ask for a purchase or reward" };
            request.SetDynamicResource(VisualElement.StyleProperty, "FoPrimaryButtonStyle");
            request.Clicked += async (_, _) => await Shell.Current.GoToAsync(nameof(RequestsPage));
            _content.Children.Add(request);
        }
        catch (FamilyApiException ex)
        {
            _content.Children.Add(Card(Muted(UserErrorMessage.From(ex))));
        }
        catch
        {
            _content.Children.Add(Card(Muted("Your money information could not load. Pull down to try again.")));
        }
        finally
        {
            _loading = false;
        }
    }

    private static string FriendlyKind(string kind) => kind switch
    {
        "AllowancePayout" => "Allowance earned",
        "Expense" => "Spent",
        "TransferIn" => "Money moved in",
        "TransferOut" => "Money moved out",
        "Fund" => "Money added",
        _ => kind.Replace('_', ' ')
    };

    private static string FormatBalance(long amount, string currency)
    {
        if (string.Equals(currency, "Stars", StringComparison.OrdinalIgnoreCase))
            return $"⭐ {amount:N0} Stars";
        // Currency codes such as "USD" are not .NET culture names. Use the
        // supported USD display culture instead of falling back to "USD 12.50".
        if (string.Equals(currency, "USD", StringComparison.OrdinalIgnoreCase))
            return (amount / 100m).ToString("C", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        try { return (amount / 100m).ToString("C", System.Globalization.CultureInfo.GetCultureInfo(currency)); }
        catch { return $"{currency} {amount / 100m:0.00}"; }
    }

    private static View Card(View content)
    {
        var card = new Border
        {
            Padding = 14,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Content = content
        };
        card.SetDynamicResource(Border.BackgroundColorProperty, "BgSurface");
        card.SetDynamicResource(Border.StrokeProperty, "BorderSubtle");
        return card;
    }

    private static Label Heading(string text)
    {
        var label = new Label { Text = text, FontSize = 20, FontAttributes = FontAttributes.Bold };
        label.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        return label;
    }

    private static Label Muted(string text)
    {
        var label = new Label { Text = text, FontSize = 13, LineBreakMode = LineBreakMode.WordWrap };
        label.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        return label;
    }
}
