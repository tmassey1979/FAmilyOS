using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Deactivated_member_stops_receiving_chat_on_an_already_open_signalr_connection()
    {
        using var owner = _factory.CreateAuthenticatedClient("hub-revocation-owner");
        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Realtime Revocation Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var memberId = await _factory.CreateFamilyMemberAsync(
            "hub-revocation-owner",
            "hub-revocation-teen",
            "hub-teen@integration.test",
            "Teen");

        var ownerConnection = CreateConnection("hub-revocation-owner");
        var memberConnection = CreateConnection("hub-revocation-teen");
        await using (ownerConnection)
        await using (memberConnection)
        {
            var ownerFirstMessage = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
            var ownerSecondMessage = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
            var memberFirstMessage = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
            var memberSecondMessage = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
            var ownerMessageCount = 0;
            var memberMessageCount = 0;
            using var ownerSubscription = ownerConnection.On<JsonElement>("messageReceived", message =>
            {
                if (Interlocked.Increment(ref ownerMessageCount) == 1)
                    ownerFirstMessage.TrySetResult(message);
                else
                    ownerSecondMessage.TrySetResult(message);
            });
            using var memberSubscription = memberConnection.On<JsonElement>("messageReceived", message =>
            {
                if (Interlocked.Increment(ref memberMessageCount) == 1)
                    memberFirstMessage.TrySetResult(message);
                else
                    memberSecondMessage.TrySetResult(message);
            });

            await Task.WhenAll(ownerConnection.StartAsync(), memberConnection.StartAsync());
            Assert.Equal(HubConnectionState.Connected, ownerConnection.State);
            Assert.Equal(HubConnectionState.Connected, memberConnection.State);

            // Prove both long-lived connections are receiving before changing membership.
            var firstSend = await owner.PostAsJsonAsync("/api/chat/messages", new
            {
                body = "The active member should receive this first message."
            });
            Assert.Equal(HttpStatusCode.OK, firstSend.StatusCode);
            await ownerFirstMessage.Task.WaitAsync(TimeSpan.FromSeconds(8));
            await memberFirstMessage.Task.WaitAsync(TimeSpan.FromSeconds(8));

            var deactivate = await owner.PostAsync($"/api/family/members/{memberId:D}/deactivate", content: null);
            Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

            var secondSend = await owner.PostAsJsonAsync("/api/chat/messages", new
            {
                body = "This message must not reach the deactivated member."
            });
            Assert.Equal(HttpStatusCode.OK, secondSend.StatusCode);

            var deliveredToOwner = await ownerSecondMessage.Task.WaitAsync(TimeSpan.FromSeconds(8));
            Assert.Equal("This message must not reach the deactivated member.",
                deliveredToOwner.GetProperty("body").GetString());

            Assert.Equal(HubConnectionState.Connected, memberConnection.State);
            await Task.Delay(1000);
            Assert.Equal(1, memberMessageCount);
            Assert.False(memberSecondMessage.Task.IsCompleted,
                "A connection that was already open received a message after its member was deactivated.");
        }
    }

    private HubConnection CreateConnection(string externalIdentityId) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, "/hubs/chat"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                options.Headers.Add(TestAuthenticationHandler.IdentityHeader, externalIdentityId);
            })
            .Build();
}
