namespace FamilyOS.Maui.Services.Offline;

/// <summary>Calculates bounded exponential delays for transient offline replay failures.</summary>
public static class OfflineRetryPolicy
{
    public static TimeSpan GetDelay(int attempts)
    {
        if (attempts < 1)
            throw new ArgumentOutOfRangeException(nameof(attempts), "Attempts must be at least one.");

        // 30 seconds, 1, 2, 4, 8... minutes, capped at one hour.
        var exponent = Math.Min(attempts - 1, 7);
        var seconds = Math.Min(30 * Math.Pow(2, exponent), TimeSpan.FromHours(1).TotalSeconds);
        return TimeSpan.FromSeconds(seconds);
    }
}
