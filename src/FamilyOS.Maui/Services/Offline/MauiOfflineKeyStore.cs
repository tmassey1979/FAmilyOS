namespace FamilyOS.Maui.Services.Offline;

public sealed class MauiOfflineKeyStore : IOfflineKeyStore
{
    public Task<string?> GetAsync(string key) => SecureStorage.Default.GetAsync(key);
    public Task SetAsync(string key, string value) => SecureStorage.Default.SetAsync(key, value);
}
