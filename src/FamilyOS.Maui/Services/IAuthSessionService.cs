namespace FamilyOS.Maui.Services;

/// <summary>Authenticated session operations consumed by API and background services.</summary>
public interface IAuthSessionService
{
    Task<string> SignInAsync(CancellationToken cancellationToken = default);
    Task<string> SignInWithPasswordAsync(string username, string password, string? oneTimeCode = null, CancellationToken cancellationToken = default);
    Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken = default);
    Task InvalidateSessionAsync() => SignOutAsync();
    Task SignOutAsync();
}
