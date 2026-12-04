using FamilyOS.Maui.Services.Offline;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class OfflineQueuePolicyTests
{
    [Fact]
    public void Allows_enqueue_when_queue_has_capacity()
    {
        var exception = Record.Exception(() =>
            OfflineQueuePolicy.EnsureCapacity(OfflineQueuePolicy.MaximumPendingMutations - 1));

        Assert.Null(exception);
    }

    [Fact]
    public void Rejects_enqueue_at_capacity_without_discarding_existing_work()
    {
        var exception = Assert.Throws<OfflineQueueFullException>(() =>
            OfflineQueuePolicy.EnsureCapacity(OfflineQueuePolicy.MaximumPendingMutations));

        Assert.Equal(OfflineQueuePolicy.MaximumPendingMutations, exception.MaximumPendingMutations);
        Assert.Contains("Connect to sync", exception.Message);
    }

    [Fact]
    public void Rejects_invalid_negative_queue_count()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => OfflineQueuePolicy.EnsureCapacity(-1));
    }
}
