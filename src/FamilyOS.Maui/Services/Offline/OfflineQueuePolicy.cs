namespace FamilyOS.Maui.Services.Offline;

public static class OfflineQueuePolicy
{
    public const int MaximumPendingMutations = 100;

    public static void EnsureCapacity(int pendingCount)
    {
        if (pendingCount < 0)
            throw new ArgumentOutOfRangeException(nameof(pendingCount));

        if (pendingCount >= MaximumPendingMutations)
            throw new OfflineQueueFullException(MaximumPendingMutations);
    }
}

public sealed class OfflineQueueFullException : InvalidOperationException
{
    public OfflineQueueFullException(int maximumPendingMutations)
        : base($"Your offline changes are full ({maximumPendingMutations} pending). Connect to sync before adding more changes.")
    {
        MaximumPendingMutations = maximumPendingMutations;
    }

    public int MaximumPendingMutations { get; }
}
