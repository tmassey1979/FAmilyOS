using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed class CalendarRangeAndLifecycleTests : IClassFixture<FamilyOsApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly FamilyOsApiFactory _factory;

    public CalendarRangeAndLifecycleTests(FamilyOsApiFactory factory) => _factory = factory;

    private static DateTime Utc(int y, int mo, int d, int h = 0, int mi = 0) => new(y, mo, d, h, mi, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Range_uses_half_open_overlap_and_point_events_only_appear_on_their_start()
    {
        using var owner = _factory.CreateAuthenticatedClient("calendar-range-owner");
        await CreateFamilyAsync(owner, "Calendar Range");
        var from = Utc(2026, 3, 8, 6);  // Chicago midnight, DST start day
        var to = Utc(2026, 3, 9, 5);    // next Chicago midnight (23 hours later)

        await CreateAsync(owner, "point before", Utc(2026, 3, 7, 15), null);
        await CreateAsync(owner, "ends at from", Utc(2026, 3, 8, 5), from);
        await CreateAsync(owner, "starts at to", to, to.AddHours(1));
        await CreateAsync(owner, "spans from", Utc(2026, 3, 8, 4), Utc(2026, 3, 8, 8));
        await CreateAsync(owner, "point inside", Utc(2026, 3, 8, 15), null);
        await CreateAsync(owner, "all day", from, to, allDay: true);

        var titles = (await RangeAsync(owner, from, to)).Select(e => e.Title).ToList();

        Assert.Equal(new[] { "spans from", "all day", "point inside" }, titles);
    }

    [Fact]
    public async Task All_day_event_round_trips_household_midnights_through_update_and_cancel()
    {
        using var owner = _factory.CreateAuthenticatedClient("calendar-all-day-owner");
        await CreateFamilyAsync(owner, "Calendar All Day");
        var start = Utc(2026, 11, 1, 5);   // Chicago midnight Nov 1 (CDT)
        var end = Utc(2026, 11, 2, 6);     // Chicago midnight Nov 2 (CST), 25 hours later

        var created = await CreateAsync(owner, "Fall back", start, end, allDay: true);
        Assert.True(created.AllDay);
        Assert.Equal(start, created.StartUtc.ToUniversalTime());
        Assert.Equal(end, created.EndUtc!.Value.ToUniversalTime());

        var moveStart = Utc(2026, 11, 3, 6);
        var moveEnd = Utc(2026, 11, 4, 6);
        var update = await owner.PutAsJsonAsync($"/api/calendar/{created.Id:D}", new
        {
            title = "Fall back (moved)", startUtc = moveStart, endUtc = moveEnd, allDay = true, location = (string?)null
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = (await update.Content.ReadFromJsonAsync<EventDto>(Json))!;
        Assert.True(updated.AllDay);
        Assert.Equal(moveStart, updated.StartUtc.ToUniversalTime());

        Assert.Empty(await RangeAsync(owner, start, end));
        Assert.Single(await RangeAsync(owner, moveStart, moveEnd));

        var cancel = await owner.PostAsync($"/api/calendar/{created.Id:D}/cancel", null);
        Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
        Assert.Empty(await RangeAsync(owner, moveStart, moveEnd));
    }

    [Fact]
    public async Task Inverted_or_oversized_ranges_are_rejected_as_bad_requests()
    {
        using var owner = _factory.CreateAuthenticatedClient("calendar-range-validation-owner");
        await CreateFamilyAsync(owner, "Calendar Validation");

        var inverted = await owner.GetAsync(RangeUrl(Utc(2026, 5, 2), Utc(2026, 5, 1)));
        var oversized = await owner.GetAsync(RangeUrl(Utc(2026, 1, 1), Utc(2028, 1, 1)));

        Assert.Equal(HttpStatusCode.BadRequest, inverted.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, oversized.StatusCode);
    }

    private static string RangeUrl(DateTime from, DateTime to)
        => $"/api/calendar?from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}";

    private static async Task<List<EventDto>> RangeAsync(HttpClient client, DateTime from, DateTime to)
    {
        var response = await client.GetAsync(RangeUrl(from, to));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<EventDto>>(Json))!;
    }

    private static async Task<EventDto> CreateAsync(HttpClient client, string title, DateTime start, DateTime? end, bool allDay = false)
    {
        var response = await client.PostAsJsonAsync("/api/calendar", new
        {
            title, startUtc = start, endUtc = end, allDay, location = (string?)null
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<EventDto>(Json))!;
    }

    private static async Task CreateFamilyAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/family", new
        {
            name, timeZone = "America/Chicago", currency = "USD", ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private sealed record EventDto(Guid Id, string Title, DateTime StartUtc, DateTime? EndUtc, bool AllDay);
}
