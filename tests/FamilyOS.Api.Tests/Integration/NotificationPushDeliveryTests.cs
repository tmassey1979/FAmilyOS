using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using FamilyOS.Application.Interfaces;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

/// <summary>
/// Every inbox notification is pushed exactly once, by the SaveChanges interceptor, so quiet
/// hours apply to all of them. Handlers must not push on their own.
/// </summary>
public sealed class NotificationPushDeliveryTests : IClassFixture<FamilyOsApiFactory>, IDisposable
{
    private readonly FamilyOsApiFactory _factory;
    private readonly RecordingPushSender _pushes = new();
    private readonly WebApplicationFactory<Program> _recording;

    public NotificationPushDeliveryTests(FamilyOsApiFactory factory)
    {
        _factory = factory;
        _recording = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IPushNotificationSender>();
                services.AddSingleton<IPushNotificationSender>(_pushes);
            }));
    }

    // Stop this test's host now rather than at class cleanup, where several MassTransit buses
    // stopping together intermittently throw inside ReceiveEndpoint.Stop.
    public void Dispose() => _recording.Dispose();

    private HttpClient Client(string identity)
    {
        var client = _recording.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.IdentityHeader, identity);
        return client;
    }

    private async Task<Guid> CreateHouseholdWithTeenAsync(string prefix)
    {
        using var owner = Client($"{prefix}-owner");
        using var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = $"{prefix} household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);
        return await _factory.CreateFamilyMemberAsync(
            $"{prefix}-owner", $"{prefix}-teen", $"{prefix}-teen@integration.test", "Teen");
    }

    private async Task AssignTaskAsync(string prefix, Guid teenId, string title)
    {
        using var owner = Client($"{prefix}-owner");
        using var createTask = await owner.PostAsJsonAsync("/api/tasks", new
        {
            title,
            description = "Push delivery check",
            assignToMemberId = teenId,
            priority = "Normal",
            dueDate = DateTime.UtcNow.Date.AddDays(2),
            category = (string?)null,
            calendarBacked = false,
            estimatedDurationMinutes = 15
        });
        Assert.Equal(HttpStatusCode.OK, createTask.StatusCode);
    }

    [Fact]
    public async Task Task_assignment_pushes_the_assignee_exactly_once()
    {
        var teenId = await CreateHouseholdWithTeenAsync("push-once");

        await AssignTaskAsync("push-once", teenId, "Feed the cat");

        Assert.Equal(1, _pushes.CountFor(teenId));
    }

    [Fact]
    public async Task Task_assignment_respects_the_assignee_quiet_hours()
    {
        var teenId = await CreateHouseholdWithTeenAsync("push-quiet");
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var teen = await db.FamilyMembers.IgnoreQueryFilters().SingleAsync(x => x.Id == teenId);
            teen.SetQuietHours(true, 0, 0); // equal start and end means quiet all day
            await db.SaveChangesAsync();
        }

        await AssignTaskAsync("push-quiet", teenId, "Empty the dishwasher");

        Assert.Equal(0, _pushes.CountFor(teenId));
        await using var verify = _factory.Services.CreateAsyncScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        Assert.True(await verifyDb.Notifications.IgnoreQueryFilters().AnyAsync(x => x.RecipientMemberId == teenId));
    }

    private sealed class RecordingPushSender : IPushNotificationSender
    {
        private readonly ConcurrentQueue<Guid> _recipients = new();

        public int CountFor(Guid memberId) => _recipients.Count(x => x == memberId);

        public Task SendToMemberAsync(Guid memberId, string title, string body,
            IReadOnlyDictionary<string, string>? data = null, CancellationToken ct = default)
        {
            _recipients.Enqueue(memberId);
            return Task.CompletedTask;
        }

        public Task SendToMembersAsync(IEnumerable<Guid> memberIds, string title, string body,
            IReadOnlyDictionary<string, string>? data = null, CancellationToken ct = default)
        {
            foreach (var id in memberIds) _recipients.Enqueue(id);
            return Task.CompletedTask;
        }
    }
}
