namespace FamilyOS.Maui.Services;

public readonly record struct ChatMessageOrderKey(Guid Id, DateTime SentAtUtc);

/// <summary>Maintains deterministic chronological ordering and message-ID deduplication.</summary>
public static class ChatMessageOrdering
{
    /// <returns>The insertion index, or -1 when the message ID is already present.</returns>
    public static int FindInsertionIndex(IReadOnlyList<ChatMessageOrderKey> ordered, ChatMessageOrderKey candidate)
    {
        ArgumentNullException.ThrowIfNull(ordered);

        var low = 0;
        var high = ordered.Count - 1;
        while (low <= high)
        {
            var middle = low + ((high - low) / 2);
            var current = ordered[middle];
            if (current.Id == candidate.Id)
                return -1;

            var comparison = current.SentAtUtc.CompareTo(candidate.SentAtUtc);
            if (comparison == 0)
                comparison = current.Id.CompareTo(candidate.Id);

            if (comparison < 0)
                low = middle + 1;
            else
                high = middle - 1;
        }

        return low;
    }
}
