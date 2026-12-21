using System.Globalization;
using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class PurchaseHistoryFormatterTests
{
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    [Fact]
    public void Line_shows_paid_price_store_and_local_time()
    {
        var at = new DateTime(2026, 12, 21, 21, 5, 0, DateTimeKind.Utc);
        var line = PurchaseHistoryFormatter.Line("Oat milk", 4.25m, " Corner Market ", at, TimeZoneInfo.Utc, Us);
        // ICU may put a narrow no-break space before "PM", so build the time part the same way.
        Assert.Equal($"Oat milk · $4.25 · Corner Market · {at.ToString("g", Us)}", line);
        Assert.StartsWith("Oat milk · $4.25 · Corner Market · 12/21/2026 9:05", line);
    }

    [Fact]
    public void Missing_price_and_store_are_explicit_not_guessed()
    {
        var line = PurchaseHistoryFormatter.Line("Bread", null, null, null, TimeZoneInfo.Utc, Us);
        Assert.Equal("Bread · price not recorded", line);
    }

    [Fact]
    public void Total_counts_only_recorded_prices()
    {
        Assert.Equal("3 purchases · $5.50 recorded (1 without a price)",
            PurchaseHistoryFormatter.Total(new decimal?[] { 1.50m, 4.00m, null }, Us));
        Assert.Equal("1 purchase · $2.00 recorded", PurchaseHistoryFormatter.Total(new decimal?[] { 2m }, Us));
    }
}
