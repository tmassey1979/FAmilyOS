using System.Net;
using System.Net.Http.Headers;
using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class AvatarImageLoaderTests
{
    private static readonly Uri ApiBase = new("https://api.familyos.test/");
    private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 };

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = new();
        public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => Image(Png);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(Respond(request));
        }
    }

    private static HttpResponseMessage Image(byte[] bytes, string mediaType = "image/png")
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private static (AvatarImageLoader Loader, RecordingHandler Handler) Create(string? token = "access-token")
    {
        var handler = new RecordingHandler();
        var loader = new AvatarImageLoader(new HttpClient(handler), ApiBase, _ => Task.FromResult(token));
        return (loader, handler);
    }

    [Fact]
    public async Task Relative_avatar_is_fetched_from_the_api_with_the_bearer_token()
    {
        var (loader, handler) = Create();

        var bytes = await loader.GetAsync("/avatars/0f8fad5bd9cb469fa16570867728950e.png");

        Assert.Equal(Png, bytes);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.familyos.test/avatars/0f8fad5bd9cb469fa16570867728950e.png", request.RequestUri!.AbsoluteUri);
        Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
        Assert.Equal("access-token", request.Headers.Authorization?.Parameter);
    }

    [Theory]
    [InlineData("https://attacker.example/avatars/x.png")]
    [InlineData("http://api.familyos.test/avatars/x.png")]
    [InlineData("https://api.familyos.test:8443/avatars/x.png")]
    public async Task Token_is_never_sent_to_another_origin(string url)
    {
        var (loader, handler) = Create();

        Assert.Null(loader.Resolve(url));
        Assert.Null(await loader.GetAsync(url));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Absolute_api_origin_url_is_allowed()
    {
        var (loader, handler) = Create();

        Assert.NotNull(await loader.GetAsync("https://api.familyos.test/avatars/a.png"));
        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Missing_avatar_makes_no_request(string? url)
    {
        var (loader, handler) = Create();

        Assert.Null(await loader.GetAsync(url));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Signed_out_session_makes_no_request()
    {
        var (loader, handler) = Create(token: null);

        Assert.Null(await loader.GetAsync("/avatars/a.png"));
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Refused_photos_fall_back_to_placeholder(HttpStatusCode status)
    {
        var (loader, handler) = Create();
        handler.Respond = _ => new HttpResponseMessage(status);

        Assert.Null(await loader.GetAsync("/avatars/a.png"));
    }

    [Fact]
    public async Task Non_image_responses_are_ignored()
    {
        var (loader, handler) = Create();
        handler.Respond = _ => Image("<html>"u8.ToArray(), "text/html");

        Assert.Null(await loader.GetAsync("/avatars/a.png"));
    }

    [Fact]
    public async Task Photos_are_cached_until_invalidated_or_cleared()
    {
        var (loader, handler) = Create();
        const string url = "/avatars/a.png";

        await loader.GetAsync(url);
        await loader.GetAsync(url);
        Assert.Single(handler.Requests);

        loader.Invalidate(url);
        await loader.GetAsync(url);
        Assert.Equal(2, handler.Requests.Count);

        loader.Clear();
        await loader.GetAsync(url);
        Assert.Equal(3, handler.Requests.Count);
    }
}
