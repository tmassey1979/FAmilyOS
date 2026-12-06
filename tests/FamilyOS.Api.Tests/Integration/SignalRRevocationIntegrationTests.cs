using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOS.Api.Hubs;
using FamilyOS.Application.Interfaces;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Realtime_notifier_omits_a_deactivated_member_from_existing_member_groups()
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

        using var meJson = JsonDocument.Parse(await (await owner.GetAsync("/api/me")).Content.ReadAsStringAsync());
        var familyId = meJson.RootElement.GetProperty("familyId").GetGuid();
        var ownerMemberId = meJson.RootElement.GetProperty("memberId").GetGuid();

        var memberId = await _factory.CreateFamilyMemberAsync(
            "hub-revocation-owner",
            "hub-revocation-teen",
            "hub-teen@integration.test",
            "Teen");

        var deactivate = await owner.PostAsync($"/api/family/members/{memberId:D}/deactivate", content: null);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IFamilyOsDbContext>();
        var hub = new RecordingHubContext();
        var notifier = new SignalRFamilyChatNotifier(hub, db);

        await notifier.MessageSentAsync(
            familyId,
            new ChatMessageRealtimeDto(
                Guid.NewGuid(),
                Guid.NewGuid(),
                ownerMemberId,
                "Owner",
                "This must only be routed to active household members.",
                DateTime.UtcNow));

        var ownerGroup = FamilyChatHub.MemberGroupName(familyId, ownerMemberId);
        var deactivatedGroup = FamilyChatHub.MemberGroupName(familyId, memberId);
        Assert.Contains(ownerGroup, hub.Clients.LastGroups);
        Assert.DoesNotContain(deactivatedGroup, hub.Clients.LastGroups);
        Assert.Single(hub.Clients.LastGroups);
        Assert.Equal("messageReceived", hub.Clients.LastMethod);
    }

    private sealed class RecordingHubContext : IHubContext<FamilyChatHub>
    {
        public RecordingHubClients Clients { get; } = new();
        IHubClients IHubContext<FamilyChatHub>.Clients => Clients;
        public IGroupManager Groups { get; } = new RecordingGroupManager();
    }

    private sealed class RecordingHubClients : IHubClients
    {
        public IReadOnlyList<string> LastGroups { get; private set; } = Array.Empty<string>();
        public string? LastMethod { get; private set; }
        private readonly RecordingClientProxy _proxy;

        public RecordingHubClients() => _proxy = new RecordingClientProxy(method => LastMethod = method);

        public IClientProxy All => _proxy;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => _proxy;
        public IClientProxy Client(string connectionId) => _proxy;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => _proxy;
        public IClientProxy Group(string groupName) => _proxy;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => _proxy;
        public IClientProxy Groups(IReadOnlyList<string> groupNames)
        {
            LastGroups = groupNames.ToArray();
            return _proxy;
        }
        public IClientProxy User(string userId) => _proxy;
        public IClientProxy Users(IReadOnlyList<string> userIds) => _proxy;
    }

    private sealed class RecordingClientProxy(Action<string> recordMethod) : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
        {
            recordMethod(method);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingGroupManager : IGroupManager
    {
        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
