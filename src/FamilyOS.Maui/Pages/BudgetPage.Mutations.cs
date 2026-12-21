using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

public sealed partial class BudgetPage
{
    private static long? ParseUsdToMinor(string? text)
    {
        if (!decimal.TryParse(text, out var usd) || usd <= 0) return null;
        return (long)Math.Round(usd * 100m);
    }

    private async Task CreateAccountAsync()
    {
        var name = await DisplayPromptAsync("New account", "Name", "Next", "Cancel", "Checking", maxLength: 80);
        if (string.IsNullOrWhiteSpace(name)) return;
        var type = await DisplayActionSheet("Type", "Cancel", null, "Checking", "Savings", "Cash", "Credit", "Other");
        if (string.IsNullOrEmpty(type) || type == "Cancel") return;
        var balText = await DisplayPromptAsync("Opening balance", "USD (optional)", "Create", "Skip", "0", keyboard: Keyboard.Numeric);
        var minor = ParseUsdToMinor(balText) ?? 0;
        var institution = await DisplayPromptAsync("Institution", "Bank name (optional)", "Create", "Skip", maxLength: 120);
        try
        {
            await _api.CreateAccountAsync(
                name.Trim(),
                type,
                minor,
                string.IsNullOrWhiteSpace(institution) ? null : institution.Trim(),
                isIncomeAccount: type is "Checking" or "Savings");
            _status.Text = $"Created account “{name.Trim()}”.";
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not create account."; }
    }

    private async Task RecordIncomeAsync(PhysicalAccountDto a)
    {
        var amt = await DisplayPromptAsync("Record income", "Amount (USD)", "Save", "Cancel", keyboard: Keyboard.Numeric);
        var minor = ParseUsdToMinor(amt);
        if (minor is null) return;
        var note = await DisplayPromptAsync("Note", "Optional", "Save", "Skip", maxLength: 200);
        try
        {
            await _api.RecordIncomeAsync(a.Id, minor.Value, string.IsNullOrWhiteSpace(note) ? null : note.Trim());
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not record income."; }
    }

    private async Task SetBalanceAsync(PhysicalAccountDto a)
    {
        var amt = await DisplayPromptAsync("Set balance", "New balance (USD)", "Save", "Cancel", a.BalanceUsd.ToString("0.00"), keyboard: Keyboard.Numeric);
        if (!decimal.TryParse(amt, out var usd)) return;
        var minor = (long)Math.Round(usd * 100m);
        try
        {
            await _api.SetAccountBalanceAsync(a.Id, minor);
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not set balance."; }
    }

    private async Task ArchiveAccountAsync(PhysicalAccountDto a)
    {
        if (!await DisplayAlert("Archive account", $"Archive {a.Name}?", "Archive", "Cancel")) return;
        try
        {
            await _api.ArchiveAccountAsync(a.Id);
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not archive account."; }
    }

    private async Task CreateEnvelopeAsync()
    {
        var name = await DisplayPromptAsync("New envelope", "Name", "Next", "Cancel", maxLength: 80);
        if (string.IsNullOrWhiteSpace(name)) return;
        var category = await DisplayPromptAsync("Category", "Optional (e.g. Housing, Food, Emergency)", "Next", "Skip", maxLength: 40);
        string backing = "Cash";
        Guid? accountId = null;
        if (_accountCache.Count > 0)
        {
            var pick = await DisplayActionSheet("Backed by", "Cancel", null,
                new[] { "Cash" }.Concat(_accountCache.OrderBy(a => a.Name).Select(a => a.Name)).ToArray());
            if (string.IsNullOrEmpty(pick) || pick == "Cancel") return;
            if (pick != "Cash")
            {
                backing = "PhysicalAccount";
                accountId = _accountCache.First(a => a.Name == pick).Id;
            }
        }
        try
        {
            await _api.CreateEnvelopeAsync(
                name.Trim(),
                string.IsNullOrWhiteSpace(category) ? null : category.Trim(),
                initialFundMinor: 0,
                backingKind: backing,
                physicalAccountId: accountId);
            _status.Text = $"Created envelope “{name.Trim()}”.";
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not create envelope."; }
    }

    private async Task SetBackingAsync(BudgetEnvelopeDto env)
    {
        var options = new List<string> { "Cash" };
        options.AddRange(_accountCache.OrderBy(a => a.Name).Select(a => a.Name));
        var pick = await DisplayActionSheet("Backing", "Cancel", null, options.ToArray());
        if (string.IsNullOrEmpty(pick) || pick == "Cancel") return;
        try
        {
            if (pick == "Cash")
                await _api.SetBackingAsync(env.Id, "Cash", null);
            else
                await _api.SetBackingAsync(env.Id, "PhysicalAccount", _accountCache.First(a => a.Name == pick).Id);
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not update backing."; }
    }

    private async Task RenameEnvelopeAsync(BudgetEnvelopeDto env)
    {
        var name = await DisplayPromptAsync("Rename", "New name", "Save", "Cancel", env.Name, maxLength: 80);
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            await _api.RenameAsync(env.Id, name.Trim());
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not rename."; }
    }

    private async Task ArchiveEnvelopeAsync(BudgetEnvelopeDto env)
    {
        if (!await DisplayAlert("Archive", $"Archive {env.Name}?", "Archive", "Cancel")) return;
        try
        {
            await _api.ArchiveAsync(env.Id);
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not archive."; }
    }

    private async Task FundEnvelopeAsync(BudgetEnvelopeDto env)
    {
        var amt = await DisplayPromptAsync("Fund", "Amount (USD)", "Fund", "Cancel", keyboard: Keyboard.Numeric);
        var minor = ParseUsdToMinor(amt);
        if (minor is null) return;
        try
        {
            await _api.FundAsync(env.Id, minor.Value);
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not fund envelope."; }
    }

    private async Task ExpenseEnvelopeAsync(BudgetEnvelopeDto env)
    {
        var amt = await DisplayPromptAsync("Spend", "Amount (USD)", "Spend", "Cancel", keyboard: Keyboard.Numeric);
        var minor = ParseUsdToMinor(amt);
        if (minor is null) return;
        var note = await DisplayPromptAsync("Note", "Optional", "Save", "Skip", maxLength: 200);
        try
        {
            await _api.ExpenseAsync(env.Id, minor.Value, string.IsNullOrWhiteSpace(note) ? null : note.Trim());
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not record spend."; }
    }

    private async Task TransferAsync(BudgetEnvelopeDto source)
    {
        var targets = _envelopeCache.Where(e => e.Id != source.Id).OrderBy(e => e.Name).ToList();
        if (targets.Count == 0)
        {
            await DisplayAlert("Transfer", "Need another envelope.", "OK");
            return;
        }
        var pick = await DisplayActionSheet("To envelope", "Cancel", null, targets.Select(t => t.Name).ToArray());
        if (string.IsNullOrEmpty(pick) || pick == "Cancel") return;
        var target = targets.First(t => t.Name == pick);
        var amt = await DisplayPromptAsync("Transfer", "Amount (USD)", "Transfer", "Cancel", keyboard: Keyboard.Numeric);
        var minor = ParseUsdToMinor(amt);
        if (minor is null) return;
        try
        {
            await _api.TransferAsync(source.Id, target.Id, minor.Value);
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not transfer."; }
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
            var lines = entries.Take(20).Select(e =>
            {
                var usd = e.AmountMinor / 100m;
                return $"{e.OccurredAtUtc:MMM d} · {e.Kind} · ${usd:0.00} · {e.Memo ?? ""}";
            });
            await DisplayAlert($"{env.Name} ledger", string.Join("\n", lines), "OK");
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not load ledger."; }
    }

    private async Task CreateBillAsync()
    {
        if (_envelopeCache.Count == 0)
        {
            await DisplayAlert("Bill", "Create an envelope first.", "OK");
            return;
        }
        var name = await DisplayPromptAsync("New bill", "Name", "Next", "Cancel", maxLength: 80);
        if (string.IsNullOrWhiteSpace(name)) return;
        var amt = await DisplayPromptAsync("Amount", "USD", "Next", "Cancel", keyboard: Keyboard.Numeric);
        var minor = ParseUsdToMinor(amt);
        if (minor is null) return;
        var cadence = await DisplayActionSheet("Cadence", "Cancel", null, "Weekly", "BiWeekly", "Monthly", "Quarterly", "Yearly");
        if (string.IsNullOrEmpty(cadence) || cadence == "Cancel") return;
        var envPick = await DisplayActionSheet("Pay from envelope", "Cancel", null,
            _envelopeCache.OrderBy(e => e.Name).Select(e => e.Name).ToArray());
        if (string.IsNullOrEmpty(envPick) || envPick == "Cancel") return;
        var env = _envelopeCache.First(e => e.Name == envPick);
        try
        {
            await _api.CreateBillAsync(name.Trim(), minor.Value, cadence, env.Id);
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not create bill."; }
    }

    private async Task PayBillAsync(BillDto b)
    {
        if (!await DisplayAlert("Pay bill", $"Pay {b.Name} (${b.AmountUsd:0.00}) from its envelope?", "Pay", "Cancel"))
            return;
        try
        {
            await _api.PayBillAsync(b.Id);
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not pay bill."; }
    }

    private async Task SetBillEnvelopeAsync(BillDto b)
    {
        var pick = await DisplayActionSheet("Envelope", "Cancel", null,
            _envelopeCache.OrderBy(e => e.Name).Select(e => e.Name).ToArray());
        if (string.IsNullOrEmpty(pick) || pick == "Cancel") return;
        try
        {
            await _api.SetBillEnvelopeAsync(b.Id, _envelopeCache.First(e => e.Name == pick).Id);
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not update bill envelope."; }
    }

    private async Task MutateBillAsync(Guid id, string action)
    {
        try
        {
            if (action == "pause") await _api.PauseBillAsync(id);
            else if (action == "resume") await _api.ResumeBillAsync(id);
            else if (action == "end")
            {
                if (!await DisplayAlert("End bill", "Stop this bill?", "End", "Cancel")) return;
                await _api.EndBillAsync(id);
            }
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not update bill."; }
    }

    private async Task CreateAllowanceAsync()
    {
        if (_envelopeCache.Count == 0)
        {
            await DisplayAlert("Allowance", "Create a target envelope first.", "OK");
            return;
        }
        var name = await DisplayPromptAsync("Allowance", "Name", "Next", "Cancel", maxLength: 80);
        if (string.IsNullOrWhiteSpace(name)) return;
        var amt = await DisplayPromptAsync("Amount", "USD", "Next", "Cancel", keyboard: Keyboard.Numeric);
        var minor = ParseUsdToMinor(amt);
        if (minor is null) return;
        var cadence = await DisplayActionSheet("Cadence", "Cancel", null, "Weekly", "BiWeekly", "Monthly");
        if (string.IsNullOrEmpty(cadence) || cadence == "Cancel") return;
        var targetPick = await DisplayActionSheet("Target envelope", "Cancel", null,
            _envelopeCache.OrderBy(e => e.Name).Select(e => e.Name).ToArray());
        if (string.IsNullOrEmpty(targetPick) || targetPick == "Cancel") return;
        var target = _envelopeCache.First(e => e.Name == targetPick);
        Guid? sourceId = null;
        var sources = _envelopeCache.Where(e => e.Id != target.Id).OrderBy(e => e.Name).ToList();
        if (sources.Count > 0)
        {
            var srcPick = await DisplayActionSheet("Source envelope", "External", null, sources.Select(s => s.Name).ToArray());
            if (!string.IsNullOrEmpty(srcPick) && srcPick != "External")
                sourceId = sources.First(s => s.Name == srcPick).Id;
        }
        var beneficiaryId = _family?.Members?.FirstOrDefault()?.Id ?? Guid.Empty;
        try
        {
            await _api.CreateAllowanceAsync(name.Trim(), beneficiaryId, target.Id, minor.Value, cadence, sourceId);
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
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
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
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
                if (!await DisplayAlert("End allowance", "Stop future payouts?", "End", "Cancel")) return;
                await _api.EndAllowanceAsync(id);
            }
            await LoadAsync();
        }
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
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
        catch (FamilyApiException ex) { _status.Text = UserErrorMessage.From(ex); }
        catch { _status.Text = "Could not apply allowances."; }
    }
}
