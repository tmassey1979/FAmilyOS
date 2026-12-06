using System.Net;
using System.Text;
using FamilyOS.Maui.Services.Offline;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class OfflineQueueingHandlerTests
{
    [Fact]
    public async Task SendAsync_TransportFailure_QueuesAllowedMutationAndSurfacesQueuedStatus()
    {
        var fixture = await Fixture.CreateAsync(_ => throw new HttpRequestException("offline"));
        using var request = new HttpRequestMessage(HttpMethod.Put,
            "https://api.example.com/api/tasks/00000000-0000-0000-0000-000000000001")
        {
            Content = new StringContent("{\"title\":\"Updated\"}", Encoding.UTF8, "application/json")
        };

        var exception = await Assert.ThrowsAsync<OfflineMutationQueuedException>(() => fixture.Client.SendAsync(request));

        var queued = Assert.Single(fixture.Store.GetQueue());
        Assert.Equal(exception.MutationId, queued.Id);
        Assert.Equal(queued.Id, fixture.LastIdempotencyKey);
        Assert.Equal("PUT", queued.Method);
        Assert.Equal("api/tasks/00000000-0000-0000-0000-000000000001", queued.Path);
        Assert.Equal("{\"title\":\"Updated\"}", queued.Body);
        Assert.Contains("saved on this device", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SendAsync_UnsupportedPost_DoesNotQueueOnTransportFailure()
    {
        var fixture = await Fixture.CreateAsync(_ => throw new HttpRequestException("offline"));
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.example.com/api/tasks")
        {
            Content = new StringContent("{\"title\":\"New task\"}", Encoding.UTF8, "application/json")
        };

        await Assert.ThrowsAsync<HttpRequestException>(() => fixture.Client.SendAsync(request));

        Assert.Empty(fixture.Store.GetQueue());
    }

    [Fact]
    public async Task SendAsync_ExternalHost_DoesNotQueueOnTransportFailure()
    {
        var fixture = await Fixture.CreateAsync(_ => throw new HttpRequestException("offline"));
        using var request = new HttpRequestMessage(HttpMethod.Put, "https://evil.example/api/family");

        await Assert.ThrowsAsync<HttpRequestException>(() => fixture.Client.SendAsync(request));

        Assert.Empty(fixture.Store.GetQueue());
    }

    [Fact]
    public async Task SendAsync_NoVerifiedScope_DoesNotQueueOnTransportFailure()
    {
        var fixture = await Fixture.CreateAsync(_ => throw new HttpRequestException("offline"), activateScope: false);
        using var request = new HttpRequestMessage(HttpMethod.Put, "https://api.example.com/api/family");

        await Assert.ThrowsAsync<HttpRequestException>(() => fixture.Client.SendAsync(request));

        Assert.False(fixture.Store.HasScope);
    }

    [Fact]
    public async Task SendAsync_SuccessfulRequest_DoesNotQueue()
    {
        var fixture = await Fixture.CreateAsync(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent)));
        using var request = new HttpRequestMessage(HttpMethod.Put, "https://api.example.com/api/family");

        using var response = await fixture.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(fixture.Store.GetQueue());
    }

    [Fact]
    public async Task SendAsync_ReplayBypassHeader_DoesNotQueueAgain()
    {
        var fixture = await Fixture.CreateAsync(_ => throw new HttpRequestException("offline"));
        using var request = new HttpRequestMessage(HttpMethod.Put, "https://api.example.com/api/family");
        request.Headers.TryAddWithoutValidation(OfflineQueueingHandler.ReplayBypassHeader, "true");

        await Assert.ThrowsAsync<HttpRequestException>(() => fixture.Client.SendAsync(request));

        Assert.Empty(fixture.Store.GetQueue());
    }

    private sealed class Fixture
    {
        private Fixture(OfflineStore store, HttpClient client, CallbackHandler callback)
        {
            Store = store;
            Client = client;
            Callback = callback;
        }

        public OfflineStore Store { get; }
        public HttpClient Client { get; }
        private CallbackHandler Callback { get; }
        public string? LastIdempotencyKey => Callback.LastIdempotencyKey;

        public static async Task<Fixture> CreateAsync(
            Func<CancellationToken, Task<HttpResponseMessage>> send,
            bool activateScope = true)
        {
            var preferences = new FakePreferences();
            var keys = new FakeKeyStore();
            var store = new OfflineStore(preferences, keys);
            Assert.True(await store.InitializeAsync());
            if (activateScope)
                store.SetScope(Guid.NewGuid(), Guid.NewGuid());

            var callback = new CallbackHandler(send);
            var handler = new OfflineQueueingHandler(store, new Uri("https://api.example.com/"), callback);
            return new Fixture(store, new HttpClient(handler), callback);
        }
    }

    private sealed class CallbackHandler : HttpMessageHandler
    {
        private readonly Func<CancellationToken, Task<HttpResponseMessage>> _send;
        public string? LastIdempotencyKey { get; private set; }
        public CallbackHandler(Func<CancellationToken, Task<HttpResponseMessage>> send) => _send = send;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastIdempotencyKey = request.Headers.TryGetValues(OfflineQueueingHandler.IdempotencyHeader, out var values)
                ? values.Single()
                : null;
            return _send(cancellationToken);
        }
    }

    private sealed class FakePreferences : IOfflinePreferences
    {
        private readonly Dictionary<string, string> _values = new();
        public string Get(string key, string defaultValue) => _values.TryGetValue(key, out var value) ? value : defaultValue;
        public void Set(string key, string value) => _values[key] = value;
        public void Remove(string key) => _values.Remove(key);
    }

    private sealed class FakeKeyStore : IOfflineKeyStore
    {
        private readonly Dictionary<string, string> _values = new();
        public Task<string?> GetAsync(string key) => Task.FromResult(_values.TryGetValue(key, out var value) ? value : null);
        public Task SetAsync(string key, string value)
        {
            _values[key] = value;
            return Task.CompletedTask;
        }
    }
}
