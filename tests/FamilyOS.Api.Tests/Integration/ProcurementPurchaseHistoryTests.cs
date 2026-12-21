using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

/// <summary>
/// Purchases are recorded once even when retried or double-submitted, keep the actual price,
/// store and date, and can be browsed as household purchase history.
/// </summary>
public sealed class ProcurementPurchaseHistoryTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public ProcurementPurchaseHistoryTests(FamilyOsApiFactory factory) => _factory = factory;

    private async Task<HttpClient> HouseholdAsync(string ownerIdentity)
    {
        var owner = _factory.CreateAuthenticatedClient(ownerIdentity);
        using var family = await owner.PostAsJsonAsync("/api/family", new
        {
            name = $"{ownerIdentity} household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, family.StatusCode);
        return owner;
    }

    private static async Task<Guid> CreateItemAsync(HttpClient client, string name)
    {
        using var response = await client.PostAsJsonAsync("/api/procurement/items", new { name, quantity = 1 });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<int> PurchaseCountAsync(HttpClient client, string name)
    {
        var products = await client.GetFromJsonAsync<JsonElement>("/api/procurement/products");
        return products.EnumerateArray()
            .Where(p => p.GetProperty("name").GetString() == name)
            .Sum(p => p.GetProperty("purchaseCount").GetInt32());
    }

    [Fact]
    public async Task Retried_purchase_is_recorded_once_and_keeps_price_store_and_date()
    {
        using var owner = await HouseholdAsync("purchase-retry-owner");
        var itemId = await CreateItemAsync(owner, "Oat milk");

        using var first = await owner.PostAsJsonAsync($"/api/procurement/items/{itemId}/purchase", new { actualPrice = 4.25m, store = "Corner Market" });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var retry = await owner.PostAsJsonAsync($"/api/procurement/items/{itemId}/purchase", new { actualPrice = 4.25m, store = "Corner Market" });
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);

        Assert.Equal(1, await PurchaseCountAsync(owner, "Oat milk"));

        var history = await owner.GetFromJsonAsync<JsonElement>("/api/procurement/purchases");
        var entry = Assert.Single(history.EnumerateArray());
        Assert.Equal(itemId, entry.GetProperty("id").GetGuid());
        Assert.Equal(4.25m, entry.GetProperty("actualPrice").GetDecimal());
        Assert.Equal("Corner Market", entry.GetProperty("purchasedStore").GetString());
        Assert.InRange(entry.GetProperty("purchasedAtUtc").GetDateTime().ToUniversalTime(), DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(1));
    }

    [Fact]
    public async Task Concurrent_double_submit_records_one_purchase()
    {
        using var owner = await HouseholdAsync("purchase-race-owner");
        var itemId = await CreateItemAsync(owner, "Bread");

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            owner.PostAsJsonAsync($"/api/procurement/items/{itemId}/purchase", new { actualPrice = 3.00m, store = "Bakery" })));
        try
        {
            Assert.All(responses, r => Assert.True(
                r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict,
                $"Unexpected {(int)r.StatusCode}"));
            Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.OK);
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }

        Assert.Equal(1, await PurchaseCountAsync(owner, "Bread"));
    }

    [Fact]
    public async Task History_is_newest_first_pages_by_date_and_stays_in_the_household()
    {
        using var owner = await HouseholdAsync("purchase-history-owner");
        using var other = await HouseholdAsync("purchase-history-other");
        foreach (var name in new[] { "Apples", "Bananas", "Cherries" })
        {
            var id = await CreateItemAsync(owner, name);
            using var bought = await owner.PostAsJsonAsync($"/api/procurement/items/{id}/purchase", new { actualPrice = 1.00m, store = (string?)null });
            Assert.Equal(HttpStatusCode.OK, bought.StatusCode);
        }
        var foreign = await CreateItemAsync(other, "Foreign item");
        using (var foreignBuy = await other.PostAsJsonAsync($"/api/procurement/items/{foreign}/purchase", new { actualPrice = 9.99m }))
            Assert.Equal(HttpStatusCode.OK, foreignBuy.StatusCode);
        await CreateItemAsync(owner, "Not bought yet");

        var page1 = (await owner.GetFromJsonAsync<JsonElement>("/api/procurement/purchases?take=2")).EnumerateArray().ToList();
        Assert.Equal(new[] { "Cherries", "Bananas" }, page1.Select(p => p.GetProperty("name").GetString()));
        var cursor = Uri.EscapeDataString(page1[^1].GetProperty("purchasedAtUtc").GetString()!);
        var page2 = (await owner.GetFromJsonAsync<JsonElement>($"/api/procurement/purchases?take=2&beforeUtc={cursor}")).EnumerateArray().ToList();
        Assert.Equal(new[] { "Apples" }, page2.Select(p => p.GetProperty("name").GetString()));

        using var badTake = await owner.GetAsync("/api/procurement/purchases?take=500");
        Assert.Equal(HttpStatusCode.BadRequest, badTake.StatusCode);
    }

    [Fact]
    public async Task Items_marked_no_longer_needed_cannot_be_bought_and_prices_cannot_be_negative()
    {
        using var owner = await HouseholdAsync("purchase-guard-owner");
        var dropped = await CreateItemAsync(owner, "Dropped item");
        using (var drop = await owner.PostAsync($"/api/procurement/items/{dropped}/no-longer-needed", null))
            Assert.Equal(HttpStatusCode.OK, drop.StatusCode);

        using var buyDropped = await owner.PostAsJsonAsync($"/api/procurement/items/{dropped}/purchase", new { actualPrice = 2.00m });
        Assert.Equal(HttpStatusCode.Conflict, buyDropped.StatusCode);

        var item = await CreateItemAsync(owner, "Priced item");
        using var negative = await owner.PostAsJsonAsync($"/api/procurement/items/{item}/purchase", new { actualPrice = -1.00m });
        Assert.Equal(HttpStatusCode.BadRequest, negative.StatusCode);
    }
}
