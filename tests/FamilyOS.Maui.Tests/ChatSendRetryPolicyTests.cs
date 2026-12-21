using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class ChatSendRetryPolicyTests
{
    [Fact]
    public void Retrying_the_same_text_after_a_failure_reuses_the_client_id()
    {
        var policy = new ChatSendRetryPolicy();
        var first = policy.IdFor("Dinner at six");
        var retry = policy.IdFor("  Dinner at six ");
        Assert.Equal(first, retry);
        Assert.True(policy.HasPending);
    }

    [Fact]
    public void Confirmed_send_gives_the_next_message_a_new_id_even_with_identical_text()
    {
        var policy = new ChatSendRetryPolicy();
        var first = policy.IdFor("ok");
        policy.Confirmed(first);
        Assert.False(policy.HasPending);
        Assert.NotEqual(first, policy.IdFor("ok"));
    }

    [Fact]
    public void Editing_the_text_after_a_failure_starts_a_new_message()
    {
        var policy = new ChatSendRetryPolicy();
        var first = policy.IdFor("Pick up milk");
        Assert.NotEqual(first, policy.IdFor("Pick up milk and bread"));
    }

    [Fact]
    public void Stale_confirmation_does_not_clear_a_newer_pending_message()
    {
        var policy = new ChatSendRetryPolicy();
        var old = policy.IdFor("first");
        var current = policy.IdFor("second");
        policy.Confirmed(old);
        Assert.True(policy.HasPending);
        Assert.Equal(current, policy.IdFor("second"));
    }
}
