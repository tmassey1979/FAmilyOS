using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed class ChatIdempotentSendTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public ChatIdempotentSendTests(FamilyOsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Retried_send_with_the_same_client_id_returns_the_original_message()
    {
        using var owner = _factory.CreateAuthenticatedClient("chat-idempotent-owner");
        var familyId = await CreateFamilyAsync(owner, "Chat Idempotent Household");
        var clientId = Guid.NewGuid();

        var first = await SendAsync(owner, "Dinner at six", clientId);
        var retry = await SendAsync(owner, "Dinner at six", clientId);
        var other = await SendAsync(owner, "Dinner at six", Guid.NewGuid());
        var legacy = await SendAsync(owner, "Dinner at six", null);

        Assert.Equal(first.Id, retry.Id);
        Assert.NotEqual(first.Id, other.Id);
        Assert.NotEqual(first.Id, legacy.Id);
        Assert.Equal(3, await CountMessagesAsync(familyId, "Dinner at six"));
    }

    [Fact]
    public async Task Concurrent_sends_with_the_same_client_id_store_one_message()
    {
        using var owner = _factory.CreateAuthenticatedClient("chat-idempotent-race-owner");
        var familyId = await CreateFamilyAsync(owner, "Chat Idempotent Race Household");
        var clientId = Guid.NewGuid();

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SendAsync(owner, "On my way", clientId)));

        Assert.Single(results.Select(r => r.Id).Distinct());
        Assert.Equal(1, await CountMessagesAsync(familyId, "On my way"));
    }

    [Fact]
    public async Task Client_id_is_scoped_to_the_sender()
    {
        using var owner = _factory.CreateAuthenticatedClient("chat-idempotent-scope-owner");
        var familyId = await CreateFamilyAsync(owner, "Chat Idempotent Scope Household");
        await _factory.CreateFamilyMemberAsync(
            "chat-idempotent-scope-owner", "chat-idempotent-scope-member",
            "chat-idempotent-scope-member@integration.test", "Second Member");
        using var member = _factory.CreateAuthenticatedClient("chat-idempotent-scope-member");
        var sharedId = Guid.NewGuid();

        var fromOwner = await SendAsync(owner, "Same id, different sender", sharedId);
        var fromMember = await SendAsync(member, "Same id, different sender", sharedId);

        Assert.NotEqual(fromOwner.Id, fromMember.Id);
        Assert.Equal(2, await CountMessagesAsync(familyId, "Same id, different sender"));
    }

    private static async Task<Sent> SendAsync(HttpClient client, string body, Guid? clientMessageId)
    {
        var response = await client.PostAsJsonAsync("/api/chat/messages", new { body, clientMessageId });
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{(int)response.StatusCode}: {text}");
        using var json = JsonDocument.Parse(text);
        return new Sent(json.RootElement.GetProperty("id").GetGuid());
    }

    private async Task<int> CountMessagesAsync(Guid familyId, string body)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        return await db.ChatMessages.CountAsync(m => m.FamilyId == familyId && m.Body == body);
    }

    private static async Task<Guid> CreateFamilyAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/family", new
        {
            name, timeZone = "America/Chicago", currency = "USD", ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private sealed record Sent(Guid Id);
}
