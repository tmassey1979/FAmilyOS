namespace FamilyOS.Maui.Services.Offline;

/// <summary>Small persistence contracts keep offline behavior testable without MAUI platform services.</summary>
public interface IOfflinePreferences
{
    string Get(string key, string defaultValue);
    void Set(string key, string value);
    void Remove(string key);
}

public interface IOfflineKeyStore
{
    Task<string?> GetAsync(string key);
    Task SetAsync(string key, string value);
}
