using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Family;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.SignalR.Client;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{

    [Fact]
    public async Task Deactivated_member_stops_receiving_messages_on_an_existing_signalr_connection()
    {
        using var owner = _factory.CreateAuthenticatedClient("signalr-owner");
        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Realtime Authorization Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Realtime Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var memberId = await _factory.CreateFamilyMemberAsync(
            "signalr-owner",
            "signalr-member",
            "signalr-member@integration.test",
            "Realtime Member");

        using var memberClient = _factory.CreateAuthenticatedClient("signalr-member");
        var memberContext = await memberClient.GetFromJsonAsync<JsonElement>("/api/me");
        Assert.True(memberContext.GetProperty("familyId").GetGuid() != Guid.Empty);
        Assert.Equal(memberId, memberContext.GetProperty("memberId").GetGuid());

        var firstMessageReceived = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var receivedMessageCount = 0;
        Exception? connectionClosedException = null;

        var webSocketClient = _factory.Server.CreateWebSocketClient();
        webSocketClient.ConfigureRequest = request =>
            request.Headers[TestAuthenticationHandler.IdentityHeader] = "signalr-member";

        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, "/hubs/chat"), options =>
            {
                // TestServer provides an in-memory WebSocket client. Skip HTTP negotiation,
                // which would otherwise escape TestServer and attempt localhost:80.
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                options.WebSocketFactory = async (context, cancellationToken) =>
                    await webSocketClient.ConnectAsync(context.Uri, cancellationToken);
            })
            .Build();

        connection.Closed += exception =>
        {
            connectionClosedException = exception;
            return Task.CompletedTask;
        };

        connection.On<JsonElement>("messageReceived", _ =>
        {
            if (Interlocked.Increment(ref receivedMessageCount) == 1)
                firstMessageReceived.TrySetResult(true);
        });

        await connection.StartAsync();
        Assert.Equal(HubConnectionState.Connected, connection.State);
        Assert.Null(connectionClosedException);
        // Explicitly join after negotiation as well as relying on OnConnectedAsync;
        // this exercises the public hub membership path used by reconnecting clients.
        await connection.InvokeAsync("JoinFamily");

        var firstSend = await owner.PostAsJsonAsync(
            "/api/chat/messages",
            new { body = "The active member should receive this message." });
        Assert.Equal(HttpStatusCode.OK, firstSend.StatusCode);
        await firstMessageReceived.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var deactivate = await owner.PostAsync(
            $"/api/family/members/{memberId:D}/deactivate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

        var secondSend = await owner.PostAsJsonAsync(
            "/api/chat/messages",
            new { body = "The deactivated member must not receive this message." });
        Assert.Equal(HttpStatusCode.OK, secondSend.StatusCode);

        // The send completes only after the notifier has selected recipients and
        // dispatched the SignalR event. Allow the long-poll receive cycle to settle.
        await Task.Delay(TimeSpan.FromSeconds(1));

        Assert.Equal(1, Volatile.Read(ref receivedMessageCount));
    }

    [Fact]
    public async Task Reassigned_member_stops_receiving_messages_on_an_existing_signalr_connection()
    {
        const string ownerAIdentity = "signalr-reassign-owner-a";
        const string ownerBIdentity = "signalr-reassign-owner-b";
        const string memberIdentity = "signalr-reassign-member";
        using var ownerA = _factory.CreateAuthenticatedClient(ownerAIdentity);
        using var ownerB = _factory.CreateAuthenticatedClient(ownerBIdentity);

        var createFamilyA = await ownerA.PostAsJsonAsync("/api/family", new
        {
            name = "Realtime Reassignment Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner A"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyA.StatusCode);

        var createFamilyB = await ownerB.PostAsJsonAsync("/api/family", new
        {
            name = "Realtime Reassignment Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner B"
        });
        Assert.Equal(HttpStatusCode.OK, createFamilyB.StatusCode);

        var originalMemberId = await _factory.CreateFamilyMemberAsync(
            ownerAIdentity,
            memberIdentity,
            "signalr-reassign-member@integration.test",
            "Reassigned Member");

        var firstMessageReceived = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var receivedMessageCount = 0;
        var webSocketClient = _factory.Server.CreateWebSocketClient();
        webSocketClient.ConfigureRequest = request =>
            request.Headers[TestAuthenticationHandler.IdentityHeader] = memberIdentity;

        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, "/hubs/chat"), options =>
            {
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                options.WebSocketFactory = async (context, cancellationToken) =>
                    await webSocketClient.ConnectAsync(context.Uri, cancellationToken);
            })
            .Build();

        connection.On<JsonElement>("messageReceived", _ =>
        {
            if (Interlocked.Increment(ref receivedMessageCount) == 1)
                firstMessageReceived.TrySetResult(true);
        });

        await connection.StartAsync();
        await connection.InvokeAsync("JoinFamily");

        var firstSend = await ownerA.PostAsJsonAsync(
            "/api/chat/messages",
            new { body = "The original household member should receive this." });
        Assert.Equal(HttpStatusCode.OK, firstSend.StatusCode);
        await firstMessageReceived.Task.WaitAsync(TimeSpan.FromSeconds(10));

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var user = await db.Users.SingleAsync(x => x.ExternalIdentityId == memberIdentity);
            var ownerBFamilyId = await db.Users
                .Where(x => x.ExternalIdentityId == ownerBIdentity)
                .Select(x => x.FamilyId)
                .SingleAsync();
            Assert.NotNull(ownerBFamilyId);

            var originalMember = await db.FamilyMembers.SingleAsync(x => x.Id == originalMemberId);
            Assert.True(originalMember.IsActive);

            var replacementMember = FamilyMember.Create(
                ownerBFamilyId.Value,
                user.Id,
                FamilyRole.Teen,
                "Reassigned Member");
            user.ClearFamilyAssociation();
            user.AssignToFamily(ownerBFamilyId.Value, replacementMember.Id);
            db.FamilyMembers.Add(replacementMember);
            await db.SaveChangesAsync();
        }

        var secondSend = await ownerA.PostAsJsonAsync(
            "/api/chat/messages",
            new { body = "The reassigned member must not receive this." });
        Assert.Equal(HttpStatusCode.OK, secondSend.StatusCode);
        await Task.Delay(TimeSpan.FromSeconds(1));

        Assert.Equal(1, Volatile.Read(ref receivedMessageCount));
    }
}
