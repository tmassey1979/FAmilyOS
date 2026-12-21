using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    // Smallest valid PNG (1x1 transparent pixel).
    private static readonly byte[] OnePixelPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");

    [Fact]
    public async Task Profile_photos_are_served_only_to_signed_in_members_of_the_same_household()
    {
        const string ownerIdentity = "avatar-privacy-owner";
        const string childIdentity = "avatar-privacy-child";
        const string outsiderIdentity = "avatar-privacy-outsider";
        using var owner = _factory.CreateAuthenticatedClient(ownerIdentity);
        using var child = _factory.CreateAuthenticatedClient(childIdentity);
        using var outsider = _factory.CreateAuthenticatedClient(outsiderIdentity);
        using var anonymous = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Avatar Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await outsider.PostAsJsonAsync("/api/family", new
        {
            name = "Other Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Outsider"
        })).StatusCode);
        await _factory.CreateFamilyMemberAsync(ownerIdentity, childIdentity, "avatar-child@integration.test", "Kid",
            dateOfBirth: new DateOnly(2018, 5, 1));

        using var upload = new MultipartFormDataContent();
        var image = new ByteArrayContent(OnePixelPng);
        image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        upload.Add(image, "file", "kid.png");
        var uploaded = await child.PostAsync("/api/me/avatar", upload);
        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        using var profile = JsonDocument.Parse(await uploaded.Content.ReadAsStringAsync());
        var avatarUrl = profile.RootElement.GetProperty("avatarUrl").GetString();
        Assert.StartsWith("/avatars/", avatarUrl);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(avatarUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(avatarUrl)).StatusCode);

        var ownView = await child.GetAsync(avatarUrl);
        Assert.Equal(HttpStatusCode.OK, ownView.StatusCode);
        Assert.Equal("image/png", ownView.Content.Headers.ContentType?.MediaType);

        var householdView = await owner.GetAsync(avatarUrl);
        Assert.Equal(HttpStatusCode.OK, householdView.StatusCode);
        Assert.Equal(OnePixelPng, await householdView.Content.ReadAsByteArrayAsync());

        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/avatars/not-a-member.png")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/avatars/{Guid.NewGuid():N}.png")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await child.DeleteAsync("/api/me/avatar")).StatusCode);
    }
}
