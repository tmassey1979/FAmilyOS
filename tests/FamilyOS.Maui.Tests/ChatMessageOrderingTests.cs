using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class ChatMessageOrderingTests
{
    [Fact]
    public void FindInsertionIndex_InsertsOlderMessagesBeforeNewerMessages()
    {
        var first = new ChatMessageOrderKey(Guid.NewGuid(), new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc));
        var third = new ChatMessageOrderKey(Guid.NewGuid(), new DateTime(2026, 12, 6, 12, 2, 0, DateTimeKind.Utc));
        var ordered = new List<ChatMessageOrderKey> { first, third };
        var older = new ChatMessageOrderKey(Guid.NewGuid(), new DateTime(2026, 12, 6, 11, 59, 0, DateTimeKind.Utc));

        var index = ChatMessageOrdering.FindInsertionIndex(ordered, older);

        Assert.Equal(0, index);
    }

    [Fact]
    public void FindInsertionIndex_InsertsNewerMessagesAfterExistingMessages()
    {
        var first = new ChatMessageOrderKey(Guid.NewGuid(), DateTime.UtcNow);
        var ordered = new List<ChatMessageOrderKey> { first };
        var newer = new ChatMessageOrderKey(Guid.NewGuid(), first.SentAtUtc.AddSeconds(1));

        Assert.Equal(1, ChatMessageOrdering.FindInsertionIndex(ordered, newer));
    }

    [Fact]
    public void FindInsertionIndex_UsesMessageIdAsDeterministicTieBreaker()
    {
        var timestamp = DateTime.UtcNow;
        var lowerId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var higherId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var ordered = new List<ChatMessageOrderKey> { new(lowerId, timestamp) };

        Assert.Equal(1, ChatMessageOrdering.FindInsertionIndex(ordered, new(higherId, timestamp)));
        Assert.Equal(0, ChatMessageOrdering.FindInsertionIndex(ordered, new(Guid.Empty, timestamp)));
    }

    [Fact]
    public void FindInsertionIndex_RejectsDuplicateMessageIdsEvenWhenTimestampDiffers()
    {
        var id = Guid.NewGuid();
        var ordered = new List<ChatMessageOrderKey> { new(id, DateTime.UtcNow) };

        Assert.Equal(-1, ChatMessageOrdering.FindInsertionIndex(ordered, new(id, DateTime.UtcNow.AddMinutes(1))));
    }

    [Fact]
    public void FindInsertionIndex_HandlesEmptyCollection()
    {
        Assert.Equal(0, ChatMessageOrdering.FindInsertionIndex(
            Array.Empty<ChatMessageOrderKey>(),
            new(Guid.NewGuid(), DateTime.UtcNow)));
    }
}
