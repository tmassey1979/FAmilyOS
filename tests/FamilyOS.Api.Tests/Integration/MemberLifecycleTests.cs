using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOS.Domain.Common;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Concurrent_accepts_of_one_invite_admit_exactly_one_account()
    {
        using var owner = _factory.CreateAuthenticatedClient("invite-race-owner");
        var familyId = await CreateLifecycleFamilyAsync(owner, "Invite Race Household");
        var (inviteId, code) = await CreateLifecycleInviteAsync(owner, "Adult");

        var invitees = Enumerable.Range(0, 4)
            .Select(i => _factory.CreateAuthenticatedClient($"invite-race-user-{i}"))
            .ToList();
        try
        {
            var responses = await Task.WhenAll(invitees.Select((client, i) => client.PostAsJsonAsync(
                $"/api/invites/{Uri.EscapeDataString(code)}/accept",
                new { displayName = $"Racer {i}" })));

            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
            Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK),
                r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        }
        finally
        {
            foreach (var client in invitees) client.Dispose();
        }

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var racers = await db.FamilyMembers
            .Where(m => m.FamilyId == familyId && m.DisplayName.StartsWith("Racer"))
            .ToListAsync();
        var winner = Assert.Single(racers);
        var invite = await db.FamilyInvites.SingleAsync(i => i.Id == inviteId);
        Assert.Equal(winner.Id, invite.AcceptedByMemberId);
        var linkedUsers = await db.Users.CountAsync(u => u.FamilyId == familyId && u.FamilyMemberId != null);
        Assert.Equal(2, linkedUsers); // owner + the single winner
    }

    [Fact]
    public async Task Revoke_racing_accept_never_leaves_a_revoked_invite_with_a_member()
    {
        using var owner = _factory.CreateAuthenticatedClient("invite-revoke-race-owner");
        using var invitee = _factory.CreateAuthenticatedClient("invite-revoke-race-user");
        var familyId = await CreateLifecycleFamilyAsync(owner, "Invite Revoke Race Household");
        var (inviteId, code) = await CreateLifecycleInviteAsync(owner, "Adult");

        var accept = invitee.PostAsJsonAsync(
            $"/api/invites/{Uri.EscapeDataString(code)}/accept", new { displayName = "Race Invitee" });
        var revoke = owner.PostAsync($"/api/invites/{inviteId:D}/revoke", null);
        await Task.WhenAll(accept, revoke);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var invite = await db.FamilyInvites.SingleAsync(i => i.Id == inviteId);
        var joined = await db.FamilyMembers.AnyAsync(m => m.FamilyId == familyId && m.DisplayName == "Race Invitee" && m.IsActive);
        Assert.False(invite.IsRevoked && invite.AcceptedAtUtc.HasValue);
        Assert.Equal(invite.AcceptedAtUtc.HasValue, joined);
        Assert.Equal(joined, accept.Result.StatusCode == HttpStatusCode.OK);
    }

    [Fact]
    public async Task Deactivated_member_loses_api_access_on_the_next_request_and_can_rejoin_by_invite()
    {
        using var owner = _factory.CreateAuthenticatedClient("deactivate-next-owner");
        using var member = _factory.CreateAuthenticatedClient("deactivate-next-member");
        await CreateLifecycleFamilyAsync(owner, "Deactivate Next Request Household");
        var memberId = await _factory.CreateFamilyMemberAsync(
            "deactivate-next-owner", "deactivate-next-member",
            "deactivate-next-member@integration.test", "Leaving Member");

        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/family")).StatusCode);

        var deactivate = await owner.PostAsync($"/api/family/members/{memberId:D}/deactivate", null);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

        var family = await member.GetAsync("/api/family");
        var tasks = await member.GetAsync("/api/tasks");
        Assert.NotEqual(HttpStatusCode.OK, family.StatusCode);
        Assert.Contains(tasks.StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound, HttpStatusCode.Unauthorized });

        var (_, code) = await CreateLifecycleInviteAsync(owner, "Adult");
        var rejoin = await member.PostAsJsonAsync(
            $"/api/invites/{Uri.EscapeDataString(code)}/accept", new { displayName = "Returning Member" });
        Assert.Equal(HttpStatusCode.OK, rejoin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/family")).StatusCode);
    }

    [Fact]
    public async Task Ownership_transfer_leaves_exactly_one_owner_and_moves_owner_powers()
    {
        using var owner = _factory.CreateAuthenticatedClient("ownership-transfer-owner");
        using var adult = _factory.CreateAuthenticatedClient("ownership-transfer-adult");
        var familyId = await CreateLifecycleFamilyAsync(owner, "Ownership Transfer Household");
        var adultId = await _factory.CreateFamilyMemberAsync(
            "ownership-transfer-owner", "ownership-transfer-adult",
            "ownership-transfer-adult@integration.test", "Next Owner");

        Guid originalOwnerId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            originalOwnerId = await db.FamilyMembers
                .Where(m => m.FamilyId == familyId && m.Role == FamilyRole.Owner)
                .Select(m => m.Id).SingleAsync();
        }

        var selfDemote = await owner.PostAsJsonAsync(
            $"/api/family/members/{originalOwnerId:D}/change-role", new { role = "Adult" });
        Assert.Equal(HttpStatusCode.Conflict, selfDemote.StatusCode);
        var deactivateOwner = await adult.PostAsync($"/api/family/members/{originalOwnerId:D}/deactivate", null);
        Assert.Equal(HttpStatusCode.Forbidden, deactivateOwner.StatusCode);

        var transfer = await owner.PostAsJsonAsync(
            $"/api/family/members/{adultId:D}/change-role", new { role = "Owner" });
        Assert.Equal(HttpStatusCode.OK, transfer.StatusCode);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var owners = await db.FamilyMembers
                .Where(m => m.FamilyId == familyId && m.IsActive && m.Role == FamilyRole.Owner)
                .Select(m => m.Id).ToListAsync();
            Assert.Equal(new[] { adultId }, owners);
        }

        // Owner powers move on the very next request in both directions.
        var formerOwnerDeactivates = await owner.PostAsync($"/api/family/members/{adultId:D}/deactivate", null);
        Assert.Equal(HttpStatusCode.Forbidden, formerOwnerDeactivates.StatusCode);
        var newOwnerCannotDeactivateSelf = await adult.PostAsync($"/api/family/members/{adultId:D}/deactivate", null);
        Assert.Equal(HttpStatusCode.Conflict, newOwnerCannotDeactivateSelf.StatusCode);
    }

    private static async Task<Guid> CreateLifecycleFamilyAsync(HttpClient owner, string name)
    {
        var response = await owner.PostAsJsonAsync("/api/family", new
        {
            name, timeZone = "America/Chicago", currency = "USD", ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<(Guid Id, string Code)> CreateLifecycleInviteAsync(HttpClient owner, string role)
    {
        var response = await owner.PostAsJsonAsync("/api/invites", new { role });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (json.RootElement.GetProperty("id").GetGuid(),
            json.RootElement.GetProperty("code").GetString()!);
    }
}
