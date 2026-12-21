using System.Net;
using FamilyOS.Maui.Configuration;
using FamilyOS.Maui.Services;
using FamilyOS.Maui.Services.Offline;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class OfflineFlushServiceTests
{
    [Fact]
    public async Task FlushAsync_SuccessfulReplay_RemovesMutationAndUsesCurrentBearerToken()
    {
        var fixture = await FlushFixture.CreateAsync((request, _) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.example.com/api/tasks", request.RequestUri!.ToString());
            Assert.True(request.Headers.Contains(OfflineQueueingHandler.ReplayBypassHeader));
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("fresh-token", request.Headers.Authorization?.Parameter);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created));
        });
        fixture.Store.Enqueue("/api/tasks", "post", "{\"title\":\"offline task\"}");
        fixture.Store.MarkOffline();

        var flushed = await fixture.Service.FlushAsync();

        Assert.Equal(1, flushed);
        Assert.Empty(fixture.Store.GetQueue());
        Assert.True(fixture.Store.IsOnline);
    }

    [Fact]
    public async Task FlushAsync_MutationPastReplayHorizon_IsHeldForReviewAndNeverSent()
    {
        var fixture = await FlushFixture.CreateAsync((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)),
            utcNow: () => DateTime.UtcNow.Add(OfflineReplayHorizon.MaxReplayAge).AddHours(1));
        var item = fixture.Store.Enqueue("/api/tasks", "POST", "{}");

        Assert.Equal(0, await fixture.Service.FlushAsync());

        var retained = Assert.Single(fixture.Store.GetQueue());
        Assert.Equal(item.Id, retained.Id);
        Assert.True(retained.RequiresUserAction);
        Assert.Equal(OfflineReplayHorizon.ExpiredStatusCode, retained.LastFailureStatusCode);
        Assert.Equal(0, fixture.Handler.RequestCount);

        // An explicit retry cannot sneak an expired mutation through either.
        fixture.Store.PrepareForRetry(item.Id);
        Assert.Equal(0, await fixture.Service.FlushAsync());
        Assert.Equal(0, fixture.Handler.RequestCount);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(6, false)]
    [InlineData(7, false)]
    [InlineData(8, true)]
    public void Replay_horizon_is_seven_days(int ageDays, bool expired)
    {
        var now = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(expired, OfflineReplayHorizon.IsExpired(now.AddDays(-ageDays), now));
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(409)]
    [InlineData(422)]
    public async Task FlushAsync_PermanentClientFailure_RetainsMutationForUserAction(int statusCode)
    {
        var fixture = await FlushFixture.CreateAsync((_, _) =>
            Task.FromResult(new HttpResponseMessage((HttpStatusCode)statusCode)));
        var item = fixture.Store.Enqueue("/api/tasks", "POST", "{}");

        var flushed = await fixture.Service.FlushAsync();

        Assert.Equal(0, flushed);
        var retained = Assert.Single(fixture.Store.GetQueue());
        Assert.Equal(item.Id, retained.Id);
        Assert.True(retained.RequiresUserAction);
        Assert.Equal(statusCode, retained.LastFailureStatusCode);

        Assert.Equal(0, await fixture.Service.FlushAsync());
        Assert.Single(fixture.Store.GetQueue());
    }

    [Theory]
    [InlineData(408)]
    [InlineData(429)]
    [InlineData(500)]
    [InlineData(503)]
    public async Task FlushAsync_TransientFailure_RetainsMutationAndIncrementsAttempt(int statusCode)
    {
        var fixture = await FlushFixture.CreateAsync((_, _) =>
            Task.FromResult(new HttpResponseMessage((HttpStatusCode)statusCode)));
        fixture.Store.Enqueue("/api/tasks", "POST", "{}");

        Assert.Equal(0, await fixture.Service.FlushAsync());

        var retained = Assert.Single(fixture.Store.GetQueue());
        Assert.Equal(1, retained.Attempts);
        Assert.False(retained.RequiresUserAction);
        Assert.False(fixture.Store.IsOnline);
    }

    [Fact]
    public async Task FlushAsync_MissingAccessToken_DoesNotSendOrRemoveMutation()
    {
        var handler = new RecordingHandler((_, _) => throw new Xunit.Sdk.XunitException("Request must not be sent."));
        var fixture = await FlushFixture.CreateAsync(handler, token: null);
        fixture.Store.Enqueue("/api/tasks", "POST", "{}");

        Assert.Equal(0, await fixture.Service.FlushAsync());
        Assert.Single(fixture.Store.GetQueue());
        Assert.False(fixture.Store.IsOnline);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task FlushAsync_NetworkException_RetainsMutationAndIncrementsAttempt()
    {
        var fixture = await FlushFixture.CreateAsync((_, _) => throw new HttpRequestException("network unavailable"));
        fixture.Store.Enqueue("/api/tasks", "POST", "{}");

        Assert.Equal(0, await fixture.Service.FlushAsync());

        Assert.Equal(1, Assert.Single(fixture.Store.GetQueue()).Attempts);
        Assert.False(fixture.Store.IsOnline);
    }

    [Fact]
    public async Task FlushAsync_AccountChangesDuringRequest_DoesNotApplyResponseToNewScope()
    {
        FlushFixture? fixture = null;
        var handler = new RecordingHandler((_, _) =>
        {
            fixture!.Store.SetScope(Guid.NewGuid(), Guid.NewGuid());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        fixture = await FlushFixture.CreateAsync(handler);
        fixture.Store.Enqueue("/api/tasks", "POST", "{}");

        Assert.Equal(0, await fixture.Service.FlushAsync());
        Assert.Empty(fixture.Store.GetQueue());

        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);
        Assert.Single(fixture.Store.GetQueue());
    }

    [Fact]
    public async Task FlushAsync_AccountChangesDuringTokenRefresh_DoesNotSendRequest()
    {
        var handler = new RecordingHandler((_, _) => throw new Xunit.Sdk.XunitException("Request must not be sent."));
        var fixture = await FlushFixture.CreateAsync(handler);
        fixture.Store.Enqueue("/api/tasks", "POST", "{}");
        fixture.Auth.OnGetAccessToken = _ =>
        {
            fixture.Store.SetScope(Guid.NewGuid(), Guid.NewGuid());
            return Task.FromResult<string?>("fresh-token");
        };

        Assert.Equal(0, await fixture.Service.FlushAsync());
        Assert.Equal(0, handler.RequestCount);
        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);
        Assert.Single(fixture.Store.GetQueue());
    }

    [Fact]
    public async Task FlushAsync_ConcurrentInvocation_IsSerialized()
    {
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new RecordingHandler(async (_, ct) =>
        {
            entered.TrySetResult(true);
            await release.Task.WaitAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var fixture = await FlushFixture.CreateAsync(handler);
        fixture.Store.Enqueue("/api/tasks", "POST", "{}");

        var first = fixture.Service.FlushAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = await fixture.Service.FlushAsync();
        release.SetResult(true);

        Assert.Equal(0, second);
        Assert.Equal(1, await first);
        Assert.Empty(fixture.Store.GetQueue());
    }

    [Fact]
    public async Task FlushAsync_Cancellation_ReleasesFlushLockAndPreservesMutation()
    {
        var requestNumber = 0;
        var firstRequestStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new RecordingHandler(async (_, ct) =>
        {
            if (Interlocked.Increment(ref requestNumber) == 1)
            {
                firstRequestStarted.TrySetResult(true);
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            }
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var fixture = await FlushFixture.CreateAsync(handler);
        fixture.Store.Enqueue("/api/tasks", "POST", "{}");
        using var cancellation = new CancellationTokenSource();
        var first = fixture.Service.FlushAsync(cancellation.Token);
        await firstRequestStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.Single(fixture.Store.GetQueue());
        Assert.Equal(1, await fixture.Service.FlushAsync());
        Assert.Empty(fixture.Store.GetQueue());
    }


    [Fact]
    public async Task FlushAsync_BackedOffMutation_IsNotRetriedBeforeItsScheduledTime()
    {
        var handler = new RecordingHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        var fixture = await FlushFixture.CreateAsync(handler);
        var item = fixture.Store.Enqueue("/api/tasks", "POST", "{}");
        fixture.Store.BumpAttempt(item.Id);

        Assert.Equal(0, await fixture.Service.FlushAsync());

        var retained = Assert.Single(fixture.Store.GetQueue());
        Assert.Equal(1, retained.Attempts);
        Assert.NotNull(retained.NextAttemptAtUtc);
        Assert.True(retained.NextAttemptAtUtc!.Value > DateTime.UtcNow);
        Assert.Equal(0, handler.RequestCount);
    }


    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(3, 120)]
    [InlineData(8, 3600)]
    [InlineData(20, 3600)]
    public void OfflineRetryPolicy_UsesBoundedExponentialDelay(int attempts, int expectedSeconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), OfflineRetryPolicy.GetDelay(attempts));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void OfflineRetryPolicy_RejectsInvalidAttemptCounts(int attempts)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => OfflineRetryPolicy.GetDelay(attempts));
    }

    private sealed class FlushFixture
    {
        private FlushFixture(OfflineStore store, FakeAuthSession auth, OfflineFlushService service, Guid userId, Guid familyId)
        {
            Store = store;
            Auth = auth;
            Service = service;
            UserId = userId;
            FamilyId = familyId;
        }

        public OfflineStore Store { get; }
        public RecordingHandler Handler { get; private set; } = null!;
        public FakeAuthSession Auth { get; }
        public OfflineFlushService Service { get; }
        public Guid UserId { get; }
        public Guid FamilyId { get; }

        public static async Task<FlushFixture> CreateAsync(
            Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send,
            string? token = "fresh-token",
            Func<DateTime>? utcNow = null) =>
            await CreateAsync(new RecordingHandler(send), token, utcNow);

        public static async Task<FlushFixture> CreateAsync(RecordingHandler handler, string? token = "fresh-token", Func<DateTime>? utcNow = null)
        {
            FamilyOsEndpointConfiguration.Initialize(FamilyOsEndpointOptions.Create(
                "https://api.example.com/", "https://auth.example.com/realms/familyos", isReleaseBuild: true));
            var preferences = new FakePreferences();
            var keys = new FakeKeyStore();
            var store = new OfflineStore(preferences, keys);
            Assert.True(await store.InitializeAsync());
            var userId = Guid.NewGuid();
            var familyId = Guid.NewGuid();
            store.SetScope(userId, familyId);
            var auth = new FakeAuthSession { AccessToken = token };
            var service = new OfflineFlushService(store, auth, new HttpClient(handler), utcNow);
            return new FlushFixture(store, auth, service, userId, familyId) { Handler = handler };
        }
    }

    private sealed class FakeAuthSession : IAuthSessionService
    {
        public string? AccessToken { get; init; }
        public Func<CancellationToken, Task<string?>>? OnGetAccessToken { get; set; }
        public Task<string> SignInAsync(CancellationToken cancellationToken = default) => Task.FromResult("unused");
        public Task<string> SignInWithPasswordAsync(string username, string password, string? oneTimeCode = null, CancellationToken cancellationToken = default)
            => Task.FromResult("unused");
        public Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken = default) =>
            OnGetAccessToken?.Invoke(cancellationToken) ?? Task.FromResult(AccessToken);
        public Task SignOutAsync() => Task.CompletedTask;
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;
        private int _requestCount;

        public RecordingHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) => _send = send;
        public int RequestCount => Volatile.Read(ref _requestCount);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requestCount);
            return _send(request, cancellationToken);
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
