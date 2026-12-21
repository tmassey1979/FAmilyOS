using System.Globalization;

namespace FamilyOS.Maui.Services;

/// <summary>Formats a recorded purchase: what was paid, where and when. Never a catalog price.</summary>
public static class PurchaseHistoryFormatter
{
    public static string Line(string name, decimal? actualPrice, string? store, DateTime? purchasedAtUtc,
        TimeZoneInfo? timeZone = null, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        var parts = new List<string> { name };
        parts.Add(actualPrice is { } price ? price.ToString("C", culture) : "price not recorded");
        if (!string.IsNullOrWhiteSpace(store))
            parts.Add(store.Trim());
        if (purchasedAtUtc is { } at)
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(at, DateTimeKind.Utc), timeZone ?? TimeZoneInfo.Local);
            parts.Add(local.ToString("g", culture));
        }
        return string.Join(" · ", parts);
    }

    public static string Total(IEnumerable<decimal?> prices, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        var list = prices.ToList();
        var recorded = list.Where(p => p.HasValue).Sum(p => p!.Value);
        var missing = list.Count(p => !p.HasValue);
        var total = $"{list.Count} purchase{(list.Count == 1 ? "" : "s")} · {recorded.ToString("C", culture)} recorded";
        return missing == 0 ? total : $"{total} ({missing} without a price)";
    }
}
