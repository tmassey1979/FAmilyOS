namespace FamilyOS.Maui.Services.Offline;

/// <summary>Signals that a safe mutation was persisted locally for later replay.</summary>
public sealed class OfflineMutationQueuedException : Exception
{
    public OfflineMutationQueuedException(string mutationId, Exception? innerException = null)
        : base("You're offline. This change has been saved on this device and will sync when your connection returns.", innerException)
    {
        MutationId = mutationId;
    }

    public string MutationId { get; }
}
