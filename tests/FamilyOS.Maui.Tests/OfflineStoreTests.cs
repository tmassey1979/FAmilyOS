using FamilyOS.Maui.Services.Offline;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class OfflineStoreTests
{
    [Fact]
    public async Task Enqueue_PersistsEncryptedMutation_AndRoundTripsWithinScope()
    {
        var fixture = await StoreFixture.CreateAsync();
        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);

        var mutation = fixture.Store.Enqueue("/api/tasks", "post", "{\"title\":\"private task\"}");

        Assert.Single(fixture.Store.GetQueue());
        Assert.Equal(mutation.Id, Assert.Single(fixture.Store.GetQueue()).Id);
        var persisted = fixture.Preferences.Values.Single(x => x.Key.StartsWith("familyos.mutationQueue.v2:")).Value;
        Assert.DoesNotContain("private task", persisted);
        Assert.DoesNotContain("/api/tasks", persisted);
    }

    [Fact]
    public async Task Queue_IsolatedByUserAndHousehold_AndSurvivesScopeSwitch()
    {
        var fixture = await StoreFixture.CreateAsync();
        var firstUser = fixture.UserId;
        var firstFamily = fixture.FamilyId;
        fixture.Store.SetScope(firstUser, firstFamily);
        fixture.Store.Enqueue("/api/tasks", "POST", "{}");

        fixture.Store.SetScope(Guid.NewGuid(), firstFamily);
        Assert.Empty(fixture.Store.GetQueue());

        fixture.Store.SetScope(firstUser, Guid.NewGuid());
        Assert.Empty(fixture.Store.GetQueue());

        fixture.Store.SetScope(firstUser, firstFamily);
        Assert.Single(fixture.Store.GetQueue());
    }

    [Fact]
    public async Task Cache_IsEncryptedAndScopedToAccountAndHousehold()
    {
        var fixture = await StoreFixture.CreateAsync();
        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);
        fixture.Store.SetCache("/api/family", "{\"displayName\":\"private\"}");

        Assert.Equal("{\"displayName\":\"private\"}", fixture.Store.GetCache("/api/family")?.Json);
        var persisted = fixture.Preferences.Values.First(x => x.Key.StartsWith("familyos.cache.v2:")).Value;
        Assert.DoesNotContain("private", persisted);

        fixture.Store.SetScope(Guid.NewGuid(), fixture.FamilyId);
        Assert.Null(fixture.Store.GetCache("/api/family"));
    }

    [Fact]
    public async Task QueueMutations_UpdateAttemptsAndRequireUserAction()
    {
        var fixture = await StoreFixture.CreateAsync();
        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);
        var item = fixture.Store.Enqueue("/api/tasks", "POST", "{}");

        fixture.Store.BumpAttempt(item.Id);
        fixture.Store.MarkRequiresUserAction(item.Id, 409);

        var updated = Assert.Single(fixture.Store.GetQueue());
        Assert.Equal(1, updated.Attempts);
        Assert.True(updated.RequiresUserAction);
        Assert.Equal(409, updated.LastFailureStatusCode);

        fixture.Store.RemoveFromQueue(item.Id);
        Assert.Empty(fixture.Store.GetQueue());
    }

    [Fact]
    public async Task PrepareForRetry_ClearsFailureAndBackoffWithoutChangingMutation()
    {
        var fixture = await StoreFixture.CreateAsync();
        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);
        var original = fixture.Store.Enqueue("/api/tasks/00000000-0000-0000-0000-000000000001", "PUT", "{\\"title\\":\\"keep me\\"}");
        fixture.Store.BumpAttempt(original.Id);
        fixture.Store.MarkRequiresUserAction(original.Id, 409);

        fixture.Store.PrepareForRetry(original.Id);

        var retried = Assert.Single(fixture.Store.GetQueue());
        Assert.Equal(original.Id, retried.Id);
        Assert.Equal(original.Path, retried.Path);
        Assert.Equal(original.Method, retried.Method);
        Assert.Equal(original.Body, retried.Body);
        Assert.Equal(0, retried.Attempts);
        Assert.Null(retried.NextAttemptAtUtc);
        Assert.Null(retried.LastFailureStatusCode);
        Assert.False(retried.RequiresUserAction);
    }

    [Fact]
    public async Task Cache_and_queue_survive_store_recreation_for_the_same_account_and_household()
    {
        var preferences = new FakePreferences();
        var keys = new FakeKeyStore();
        var userId = Guid.NewGuid();
        var familyId = Guid.NewGuid();

        var originalStore = new OfflineStore(preferences, keys);
        Assert.True(await originalStore.InitializeAsync());
        originalStore.SetScope(userId, familyId);
        var queued = originalStore.Enqueue(
            "/api/tasks/00000000-0000-0000-0000-000000000001",
            "PUT",
            "{\"title\":\"persisted update\"}");
        originalStore.SetCache("/api/tasks", "{\"items\":[1]}");

        // A new store instance models process restart while the platform
        // preferences and secure key store retain their persisted values.
        var restartedStore = new OfflineStore(preferences, keys);
        Assert.True(await restartedStore.InitializeAsync());
        restartedStore.SetScope(userId, familyId);

        var retained = Assert.Single(restartedStore.GetQueue());
        Assert.Equal(queued.Id, retained.Id);
        Assert.Equal("PUT", retained.Method);
        Assert.Equal("{\"title\":\"persisted update\"}", retained.Body);
        Assert.Equal("{\"items\":[1]}", restartedStore.GetCache("/api/tasks")?.Json);
    }

    [Fact]
    public async Task ClearScope_DoesNotDeleteEncryptedPendingWork()
    {
        var fixture = await StoreFixture.CreateAsync();
        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);
        fixture.Store.Enqueue("/api/tasks", "POST", "{}");

        fixture.Store.ClearScope();
        Assert.False(fixture.Store.HasScope);

        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);
        Assert.Single(fixture.Store.GetQueue());
    }

    [Fact]
    public async Task ClearQueue_OnlyClearsCurrentScope()
    {
        var fixture = await StoreFixture.CreateAsync();
        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);
        fixture.Store.Enqueue("/api/tasks", "POST", "{}");
        var otherFamily = Guid.NewGuid();
        fixture.Store.SetScope(fixture.UserId, otherFamily);
        fixture.Store.Enqueue("/api/tasks", "POST", "{}");

        fixture.Store.ClearQueue();
        Assert.Empty(fixture.Store.GetQueue());

        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);
        Assert.Single(fixture.Store.GetQueue());
    }

    [Fact]
    public async Task Enqueue_RejectsWhenQueueCapacityReached()
    {
        var fixture = await StoreFixture.CreateAsync();
        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);
        for (var i = 0; i < OfflineQueuePolicy.MaximumPendingMutations; i++)
            fixture.Store.Enqueue("/api/tasks", "POST", "{}");

        Assert.Throws<OfflineQueueFullException>(() => fixture.Store.Enqueue("/api/tasks", "POST", "{}"));
        Assert.Equal(OfflineQueuePolicy.MaximumPendingMutations, fixture.Store.GetQueue().Count);
    }

    [Fact]
    public async Task CorruptQueue_IsPreservedAndReported()
    {
        var fixture = await StoreFixture.CreateAsync();
        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);
        fixture.Store.Enqueue("/api/tasks", "POST", "{}");
        var entry = fixture.Preferences.Values.Single(x => x.Key.StartsWith("familyos.mutationQueue.v2:"));
        fixture.Preferences.Set(entry.Key, "not-valid-ciphertext");

        Assert.Throws<InvalidDataException>(() => fixture.Store.GetQueue());
        Assert.Equal("not-valid-ciphertext", fixture.Preferences.Get(entry.Key, ""));
    }

    [Fact]
    public async Task SecureStorageFailure_DisablesOfflineWritesWithoutThrowingAtInitialization()
    {
        var preferences = new FakePreferences();
        var store = new OfflineStore(preferences, new FakeKeyStore { Fail = true });

        Assert.False(await store.InitializeAsync());
        Assert.False(store.HasScope);
        store.SetScope(Guid.NewGuid(), Guid.NewGuid());
        Assert.Throws<InvalidOperationException>(() => store.Enqueue("/api/tasks", "POST", "{}"));
    }

    [Fact]
    public async Task InitializeAsync_PropagatesRequestedCancellation()
    {
        var fixture = await StoreFixture.CreateAsync();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Store.InitializeAsync(cancellation.Token));
    }

    [Fact]
    public async Task QueueAndOnlineSubscriptions_NotifyAndUnsubscribe()
    {
        var fixture = await StoreFixture.CreateAsync();
        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);
        var counts = new List<int>();
        var online = new List<bool>();
        void OnCount(int count) => counts.Add(count);
        void OnOnline(bool value) => online.Add(value);

        fixture.Store.SubscribeQueueCount(OnCount);
        fixture.Store.SubscribeOnline(OnOnline);
        fixture.Store.Enqueue("/api/tasks", "POST", "{}");
        fixture.Store.MarkOffline();
        fixture.Store.UnsubscribeQueueCount(OnCount);
        fixture.Store.UnsubscribeOnline(OnOnline);
        fixture.Store.Enqueue("/api/tasks", "POST", "{}");
        fixture.Store.MarkOnline();

        Assert.Equal(new[] { 0, 1 }, counts);
        Assert.Equal(new[] { true, false }, online);
    }

    [Fact]
    public async Task Enqueue_NormalizesMethodAndCreatesUniqueMutationIdentifiers()
    {
        var fixture = await StoreFixture.CreateAsync();
        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);

        var first = fixture.Store.Enqueue("/api/tasks", "post", "{}");
        var second = fixture.Store.Enqueue("/api/tasks", "pOsT", "{}");

        Assert.Equal("POST", first.Method);
        Assert.Equal("POST", second.Method);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(0, first.Attempts);
        Assert.False(first.RequiresUserAction);
    }

    [Fact]
    public async Task CacheTampering_FailsClosedWithoutReturningUntrustedContent()
    {
        var fixture = await StoreFixture.CreateAsync();
        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);
        fixture.Store.SetCache("/api/family", "{\"private\":true}");
        var entry = fixture.Preferences.Values.Single(x => x.Key.StartsWith("familyos.cache.v2:"));
        fixture.Preferences.Set(entry.Key, "tampered");

        Assert.Null(fixture.Store.GetCache("/api/family"));
        Assert.Equal("tampered", fixture.Preferences.Get(entry.Key, ""));
    }

    [Fact]
    public async Task ListenerExceptions_DoNotBreakQueueOrConnectivityOperations()
    {
        var fixture = await StoreFixture.CreateAsync();
        fixture.Store.SetScope(fixture.UserId, fixture.FamilyId);
        fixture.Store.SubscribeQueueCount(_ => throw new InvalidOperationException("listener failed"));
        fixture.Store.SubscribeOnline(_ => throw new InvalidOperationException("listener failed"));

        var mutation = fixture.Store.Enqueue("/api/tasks", "POST", "{}");
        fixture.Store.MarkOffline();

        Assert.Single(fixture.Store.GetQueue());
        Assert.Equal(mutation.Id, Assert.Single(fixture.Store.GetQueue()).Id);
        Assert.False(fixture.Store.IsOnline);
    }

    [Fact]
    public async Task InitializeAsync_InvalidKeyMaterial_DisablesOfflineStorage()
    {
        var preferences = new FakePreferences();
        var keys = new FakeKeyStore();
        keys.Seed("familyos.offline.encryptionKey.v1", Convert.ToBase64String(new byte[16]));
        var store = new OfflineStore(preferences, keys);

        Assert.False(await store.InitializeAsync());
        Assert.False(store.HasScope);
    }

    private sealed class StoreFixture
    {
        private StoreFixture(FakePreferences preferences, FakeKeyStore keys, OfflineStore store)
        {
            Preferences = preferences;
            Store = store;
        }

        public FakePreferences Preferences { get; }
        public OfflineStore Store { get; }
        public Guid UserId { get; } = Guid.NewGuid();
        public Guid FamilyId { get; } = Guid.NewGuid();

        public static async Task<StoreFixture> CreateAsync()
        {
            var preferences = new FakePreferences();
            var keys = new FakeKeyStore();
            var store = new OfflineStore(preferences, keys);
            Assert.True(await store.InitializeAsync());
            return new StoreFixture(preferences, keys, store);
        }
    }

    private sealed class FakePreferences : IOfflinePreferences
    {
        private readonly Dictionary<string, string> _values = new();
        public IReadOnlyDictionary<string, string> Values => _values;
        public string Get(string key, string defaultValue) => _values.TryGetValue(key, out var value) ? value : defaultValue;
        public void Set(string key, string value) => _values[key] = value;
        public void Remove(string key) => _values.Remove(key);
    }

    private sealed class FakeKeyStore : IOfflineKeyStore
    {
        private readonly Dictionary<string, string> _values = new();
        public bool Fail { get; init; }
        public void Seed(string key, string value) => _values[key] = value;
        public Task<string?> GetAsync(string key)
        {
            if (Fail) throw new InvalidOperationException("Secure storage unavailable.");
            return Task.FromResult(_values.TryGetValue(key, out var value) ? value : null);
        }
        public Task SetAsync(string key, string value)
        {
            if (Fail) throw new InvalidOperationException("Secure storage unavailable.");
            _values[key] = value;
            return Task.CompletedTask;
        }
    }
}
