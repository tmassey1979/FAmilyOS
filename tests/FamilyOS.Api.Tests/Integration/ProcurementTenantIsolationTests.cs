using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyOS.Api.Tests.Integration;

public sealed class ProcurementTenantIsolationTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public ProcurementTenantIsolationTests(FamilyOsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Cart_contents_never_include_an_item_owned_by_another_household()
    {
        using var householdA = _factory.CreateAuthenticatedClient("procurement-cart-household-a");
        using var householdB = _factory.CreateAuthenticatedClient("procurement-cart-household-b");

        using var createFamilyA = await householdA.PostAsJsonAsync("/api/family", new
        {
            name = "Procurement Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner A"
        });
        using var createFamilyB = await householdB.PostAsJsonAsync("/api/family", new
        {
            name = "Procurement Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner B"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyA.StatusCode);
        Assert.Equal(HttpStatusCode.OK, createFamilyB.StatusCode);

        using var createCart = await householdA.PostAsJsonAsync("/api/procurement/carts", new
        {
            storeName = "Household A store"
        });
        Assert.Equal(HttpStatusCode.OK, createCart.StatusCode);
        using var cartJson = JsonDocument.Parse(await createCart.Content.ReadAsStringAsync());
        var cartId = cartJson.RootElement.GetProperty("id").GetGuid();

        using var createItem = await householdB.PostAsJsonAsync("/api/procurement/items", new
        {
            name = "Household B private item"
        });
        Assert.Equal(HttpStatusCode.OK, createItem.StatusCode);
        using var itemJson = JsonDocument.Parse(await createItem.Content.ReadAsStringAsync());
        var itemId = itemJson.RootElement.GetProperty("id").GetGuid();

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var item = await db.ProcurementItems.SingleAsync(x => x.Id == itemId);
            // Simulate a stale/corrupt cross-tenant cart reference. Normal API writes
            // already validate both the item and cart household.
            item.AddToCart(cartId);
            await db.SaveChangesAsync();
        }

        using var getCarts = await householdA.GetAsync("/api/procurement/carts");
        Assert.Equal(HttpStatusCode.OK, getCarts.StatusCode);
        using var cartsJson = JsonDocument.Parse(await getCarts.Content.ReadAsStringAsync());
        var cart = Assert.Single(cartsJson.RootElement.EnumerateArray().ToArray());
        Assert.Equal(0, cart.GetProperty("items").GetArrayLength());
    }
}
