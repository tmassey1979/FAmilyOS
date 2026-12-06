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
            var ownerMessage = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
            var memberMessage = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var ownerSubscription = ownerConnection.On<JsonElement>(
                "messageReceived", message => ownerMessage.TrySetResult(message));
            using var memberSubscription = memberConnection.On<JsonElement>(
                "messageReceived", message => memberMessage.TrySetResult(message));

            await Task.WhenAll(ownerConnection.StartAsync(), memberConnection.StartAsync());

            var deactivate = await owner.PostAsync($"/api/family/members/{memberId:D}/deactivate", content: null);
            Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

            var send = await owner.PostAsJsonAsync("/api/chat/messages", new
            {
                body = "This message must not reach the deactivated member."
            });
            Assert.Equal(HttpStatusCode.OK, send.StatusCode);

            var deliveredToOwner = await ownerMessage.Task.WaitAsync(TimeSpan.FromSeconds(8));
            Assert.Equal("This message must not reach the deactivated member.",
                deliveredToOwner.GetProperty("body").GetString());

            Assert.Equal(HubConnectionState.Connected, memberConnection.State);
            await Task.Delay(1000);
            Assert.False(memberMessage.Task.IsCompleted,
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
