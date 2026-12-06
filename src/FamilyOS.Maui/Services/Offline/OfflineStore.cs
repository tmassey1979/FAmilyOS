using System.Text.Json;

namespace FamilyOS.Maui.Services.Offline;

public sealed class CacheEntry
{
    public string Path { get; set; } = "";
    public string Json { get; set; } = "";
    public DateTime SavedAtUtc { get; set; }
}

public sealed class QueuedMutation
{
    public string Id { get; set; } = "";
    public string Path { get; set; } = "";
    public string Method { get; set; } = "POST";
    public string? Body { get; set; }
    public DateTime EnqueuedAtUtc { get; set; }
    public int Attempts { get; set; }
    public DateTime? NextAttemptAtUtc { get; set; }
    public int? LastFailureStatusCode { get; set; }
    public bool RequiresUserAction { get; set; }
}

/// <summary>
/// Preference-backed GET cache + mutation queue (parity with Expo offline #52 / #44).
/// </summary>
public sealed class OfflineStore
{
    private const string ActiveScopeKey = "familyos.offline.activeScope.v2";
    private const string MetaKeyPrefix = "familyos.cache.meta.v2:";
    private const string QueueKeyPrefix = "familyos.mutationQueue.v2:";
    private const string CachePrefix = "familyos.cache.v2:";
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly List<Action<int>> _queueListeners = new();
    private readonly List<Action<bool>> _onlineListeners = new();
    private readonly object _gate = new();
    private OfflineDataProtector? _protector;
    private readonly IOfflinePreferences _preferences;
    private readonly IOfflineKeyStore _keyStore;
    private const string EncryptionKeyName = "familyos.offline.encryptionKey.v1";

    public OfflineStore(IOfflinePreferences preferences, IOfflineKeyStore keyStore)
    {
        _preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
        _keyStore = keyStore ?? throw new ArgumentNullException(nameof(keyStore));
    }

    public async Task<bool> InitializeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var encodedKey = await _keyStore.GetAsync(EncryptionKeyName).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            byte[] key;
            if (string.IsNullOrWhiteSpace(encodedKey))
            {
                key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
                await _keyStore.SetAsync(EncryptionKeyName, Convert.ToBase64String(key)).ConfigureAwait(false);
            }
            else
            {
                key = Convert.FromBase64String(encodedKey);
            }

            _protector = new OfflineDataProtector(key);
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(key);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            _protector = null;
            return false;
        }
    }

    public bool IsOnline { get; private set; } = true;

    public bool HasScope => _protector is not null && ScopeKey is not null;

    public string? ScopeKey => CurrentScopeKey;

    public void SetScope(Guid? userId, Guid? familyId)
    {
        if (_protector is null) return;
        var scopeKey = OfflineScopePolicy.CreateKey(userId, familyId);
        _preferences.Set(ActiveScopeKey, scopeKey);
        NotifyQueue();
    }

    public void ClearScope()
    {
        _preferences.Remove(ActiveScopeKey);
        NotifyQueue();
    }

    private string? CurrentScopeKey
    {
        get
        {
            var scope = _preferences.Get(ActiveScopeKey, string.Empty);
            return OfflineScopePolicy.IsValidKey(scope) ? scope : null;
        }
    }

    public void MarkOnline()
    {
        if (IsOnline) return;
        IsOnline = true;
        NotifyOnline();
    }

    public void MarkOffline()
    {
        if (!IsOnline) return;
        IsOnline = false;
        NotifyOnline();
    }

    public void SubscribeQueueCount(Action<int> listener)
    {
        lock (_gate) _queueListeners.Add(listener);
        if (TryGetQueueCount(out var count))
        {
            try { listener(count); } catch { /* ignore subscriber failures */ }
        }
    }

    public void UnsubscribeQueueCount(Action<int> listener)
    {
        lock (_gate) _queueListeners.Remove(listener);
    }

    public void SubscribeOnline(Action<bool> listener)
    {
        lock (_gate) _onlineListeners.Add(listener);
        try { listener(IsOnline); } catch { /* ignore subscriber failures */ }
    }

    public void UnsubscribeOnline(Action<bool> listener)
    {
        lock (_gate) _onlineListeners.Remove(listener);
    }

    private void NotifyQueue()
    {
        if (!TryGetQueueCount(out var count))
            return;

        List<Action<int>> copy;
        lock (_gate) copy = _queueListeners.ToList();
        foreach (var l in copy)
        {
            try { l(count); } catch { /* ignore */ }
        }
    }

    private bool TryGetQueueCount(out int count)
    {
        try
        {
            count = GetQueue().Count;
            return true;
        }
        catch (InvalidDataException)
        {
            count = 0;
            return false;
        }
    }

    private void NotifyOnline()
    {
        var online = IsOnline;
        List<Action<bool>> copy;
        lock (_gate) copy = _onlineListeners.ToList();
        foreach (var l in copy)
        {
            try { l(online); } catch { /* ignore */ }
        }
    }

    public CacheEntry? GetCache(string path)
    {
        if (_protector is null || CurrentScopeKey is not { } scopeKey) return null;
        var raw = _preferences.Get(CacheKey(scopeKey, path), string.Empty);
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try { return JsonSerializer.Deserialize<CacheEntry>(_protector.Unprotect(raw), JsonOptions); }
        catch { return null; }
    }

    public void SetCache(string path, string json)
    {
        if (_protector is null || CurrentScopeKey is not { } scopeKey) return;
        var entry = new CacheEntry
        {
            Path = path,
            Json = json,
            SavedAtUtc = DateTime.UtcNow
        };
        _preferences.Set(CacheKey(scopeKey, path), _protector.Protect(JsonSerializer.Serialize(entry, JsonOptions)));

        var meta = LoadMeta(scopeKey);
        if (!meta.Contains(path))
        {
            meta.Add(path);
            if (meta.Count > 80)
                meta = meta.Skip(meta.Count - 80).ToList();
            SaveMeta(scopeKey, meta);
        }
    }

    public List<QueuedMutation> GetQueue(string? expectedScopeKey = null)
    {
        var scopeKey = expectedScopeKey ?? CurrentScopeKey;
        if (_protector is null || scopeKey is null
            || !string.Equals(CurrentScopeKey, scopeKey, StringComparison.Ordinal))
            return new();

        var raw = _preferences.Get(QueueKey(scopeKey), string.Empty);
        if (string.IsNullOrWhiteSpace(raw)) return new();
        try
        {
            return JsonSerializer.Deserialize<List<QueuedMutation>>(_protector.Unprotect(raw), JsonOptions)
                ?? throw new InvalidDataException("The encrypted offline queue contains an invalid payload.");
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or FormatException or JsonException)
        {
            throw new InvalidDataException("The offline queue could not be decrypted. It has been preserved and will not be overwritten.", ex);
        }
    }

    public QueuedMutation Enqueue(string path, string method, string? body, string? idempotencyKey = null)
    {
        var scopeKey = ScopeKey;
        if (!HasScope || scopeKey is null)
            throw new InvalidOperationException("Offline changes require secure storage and a verified account and household.");

        var item = new QueuedMutation
        {
            Id = string.IsNullOrWhiteSpace(idempotencyKey) ? Guid.NewGuid().ToString("N") : idempotencyKey,
            Path = path,
            Method = method.ToUpperInvariant(),
            Body = body,
            EnqueuedAtUtc = DateTime.UtcNow,
            Attempts = 0
        };
        var q = GetQueue(scopeKey);
        OfflineQueuePolicy.EnsureCapacity(q.Count);
        q.Add(item);
        SaveQueue(q, scopeKey);
        return item;
    }

    public void RemoveFromQueue(string id, string? expectedScopeKey = null)
    {
        var scopeKey = expectedScopeKey ?? ScopeKey;
        if (scopeKey is null) return;
        var q = GetQueue(scopeKey).Where(x => x.Id != id).ToList();
        SaveQueue(q, scopeKey);
    }

    public void BumpAttempt(string id, string? expectedScopeKey = null)
    {
        var scopeKey = expectedScopeKey ?? ScopeKey;
        if (scopeKey is null) return;
        var q = GetQueue(scopeKey);
        foreach (var item in q.Where(x => x.Id == id))
        {
            item.Attempts++;
            item.NextAttemptAtUtc = DateTime.UtcNow.Add(OfflineRetryPolicy.GetDelay(item.Attempts));
        }
        SaveQueue(q, scopeKey);
    }

    public void MarkRequiresUserAction(string id, int statusCode, string? expectedScopeKey = null)
    {
        var scopeKey = expectedScopeKey ?? ScopeKey;
        if (scopeKey is null) return;
        var q = GetQueue(scopeKey);
        foreach (var item in q.Where(x => x.Id == id))
        {
            item.LastFailureStatusCode = statusCode;
            item.RequiresUserAction = true;
        }
        SaveQueue(q, scopeKey);
    }

    public void PrepareForRetry(string id, string? expectedScopeKey = null)
    {
        var scopeKey = expectedScopeKey ?? ScopeKey;
        if (scopeKey is null) return;
        var queue = GetQueue(scopeKey);
        foreach (var item in queue.Where(x => x.Id == id))
        {
            item.Attempts = 0;
            item.NextAttemptAtUtc = null;
            item.LastFailureStatusCode = null;
            item.RequiresUserAction = false;
        }
        SaveQueue(queue, scopeKey);
    }

    public void ClearQueue()
    {
        if (ScopeKey is { } scopeKey)
            SaveQueue(new List<QueuedMutation>(), scopeKey);
    }

    private void SaveQueue(List<QueuedMutation> items, string expectedScopeKey)
    {
        if (_protector is null || !string.Equals(CurrentScopeKey, expectedScopeKey, StringComparison.Ordinal))
            throw new InvalidOperationException("The active account changed before the offline queue could be saved.");

        var encryptedQueue = _protector.Protect(JsonSerializer.Serialize(items, JsonOptions));
        _preferences.Set(QueueKey(expectedScopeKey), encryptedQueue);
        NotifyQueue();
    }

    private static string QueueKey(string scopeKey) => QueueKeyPrefix + scopeKey;
    private static string CacheKey(string scopeKey, string path) => CachePrefix + scopeKey + ":" + path;
    private static string MetaKey(string scopeKey) => MetaKeyPrefix + scopeKey;

    private List<string> LoadMeta(string scopeKey)
    {
        var raw = _preferences.Get(MetaKey(scopeKey), string.Empty);
        if (string.IsNullOrWhiteSpace(raw)) return new();
        try
        {
            return JsonSerializer.Deserialize<List<string>>(_protector!.Unprotect(raw), JsonOptions)
                ?? throw new InvalidDataException("The encrypted offline cache index is invalid.");
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or FormatException or JsonException)
        {
            throw new InvalidDataException("The offline cache index could not be decrypted. It has been preserved.", ex);
        }
    }

    private void SaveMeta(string scopeKey, List<string> meta) =>
        _preferences.Set(MetaKey(scopeKey), _protector!.Protect(JsonSerializer.Serialize(meta)));
}
