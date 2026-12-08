using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FamilyOS.Application.Calendar;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed partial class TenantIsolationIntegrationTests
{
    [Fact]
    public async Task Expired_invite_is_previewable_as_closed_but_cannot_be_accepted()
    {
        using var owner = _factory.CreateAuthenticatedClient("invite-expiry-owner");
        using var invitee = _factory.CreateAuthenticatedClient("invite-expiry-user");

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Expired Invite Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var createInvite = await owner.PostAsJsonAsync("/api/invites", new { role = "Teen" });
        Assert.Equal(HttpStatusCode.OK, createInvite.StatusCode);
        using var inviteJson = JsonDocument.Parse(await createInvite.Content.ReadAsStringAsync());
        var inviteId = inviteJson.RootElement.GetProperty("id").GetGuid();
        var code = inviteJson.RootElement.GetProperty("code").GetString()
            ?? throw new InvalidOperationException("Invite code was missing.");

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var updated = await db.FamilyInvites
                .Where(invite => invite.Id == inviteId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(
                    invite => invite.ExpiresAtUtc,
                    DateTime.UtcNow.AddMinutes(-1)));
            Assert.Equal(1, updated);
        }

        var preview = await invitee.GetAsync($"/api/invites/{Uri.EscapeDataString(code)}");
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        using var previewJson = JsonDocument.Parse(await preview.Content.ReadAsStringAsync());
        Assert.False(previewJson.RootElement.GetProperty("isOpen").GetBoolean());

        var accept = await invitee.PostAsJsonAsync(
            $"/api/invites/{Uri.EscapeDataString(code)}/accept",
            new { displayName = "Expired Invitee" });
        Assert.Equal(HttpStatusCode.Conflict, accept.StatusCode);
    }

    [Fact]
    public async Task Existing_member_cannot_accept_a_new_or_previously_used_invite_again()
    {
        using var owner = _factory.CreateAuthenticatedClient("invite-repeat-owner");
        using var invitee = _factory.CreateAuthenticatedClient("invite-repeat-user");

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Repeat Invite Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var firstInviteResponse = await owner.PostAsJsonAsync("/api/invites", new { role = "Teen" });
        Assert.Equal(HttpStatusCode.OK, firstInviteResponse.StatusCode);
        using var firstInviteJson = JsonDocument.Parse(await firstInviteResponse.Content.ReadAsStringAsync());
        var firstCode = firstInviteJson.RootElement.GetProperty("code").GetString()
            ?? throw new InvalidOperationException("First invite code was missing.");

        var firstAccept = await invitee.PostAsJsonAsync(
            $"/api/invites/{Uri.EscapeDataString(firstCode)}/accept",
            new { displayName = "Invitee", dateOfBirth = "2010-04-12" });
        Assert.Equal(HttpStatusCode.OK, firstAccept.StatusCode);

        var repeatedAccept = await invitee.PostAsJsonAsync(
            $"/api/invites/{Uri.EscapeDataString(firstCode)}/accept",
            new { displayName = "Invitee" });
        Assert.Equal(HttpStatusCode.Conflict, repeatedAccept.StatusCode);

        var secondInviteResponse = await owner.PostAsJsonAsync("/api/invites", new { role = "Child" });
        Assert.Equal(HttpStatusCode.OK, secondInviteResponse.StatusCode);
        using var secondInviteJson = JsonDocument.Parse(await secondInviteResponse.Content.ReadAsStringAsync());
        var secondCode = secondInviteJson.RootElement.GetProperty("code").GetString()
            ?? throw new InvalidOperationException("Second invite code was missing.");

        var alreadyMemberAccept = await invitee.PostAsJsonAsync(
            $"/api/invites/{Uri.EscapeDataString(secondCode)}/accept",
            new { displayName = "Invitee" });
        Assert.Equal(HttpStatusCode.Conflict, alreadyMemberAccept.StatusCode);

        var members = await owner.GetAsync("/api/family");
        Assert.Equal(HttpStatusCode.OK, members.StatusCode);
        var membersJson = await members.Content.ReadAsStringAsync();
        Assert.Equal(1, CountOccurrences(membersJson, "Invitee"));
    }


    [Fact]
    public async Task Child_invite_requires_date_of_birth_and_persists_it_without_exposing_it_in_member_response()
    {
        using var owner = _factory.CreateAuthenticatedClient("child-dob-owner");
        using var invitee = _factory.CreateAuthenticatedClient("child-dob-user");

        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Child DOB Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var createInvite = await owner.PostAsJsonAsync("/api/invites", new { role = "Child" });
        Assert.Equal(HttpStatusCode.OK, createInvite.StatusCode);
        using var inviteJson = JsonDocument.Parse(await createInvite.Content.ReadAsStringAsync());
        var code = inviteJson.RootElement.GetProperty("code").GetString()
            ?? throw new InvalidOperationException("Invite code was missing.");

        var missingDate = await invitee.PostAsJsonAsync(
            $"/api/invites/{Uri.EscapeDataString(code)}/accept",
            new { displayName = "Child" });
        Assert.Equal(HttpStatusCode.BadRequest, missingDate.StatusCode);

        var mismatchedDate = await invitee.PostAsJsonAsync(
            $"/api/invites/{Uri.EscapeDataString(code)}/accept",
            new { displayName = "Child", dateOfBirth = "2010-04-12" });
        Assert.Equal(HttpStatusCode.BadRequest, mismatchedDate.StatusCode);

        var futureDate = await invitee.PostAsJsonAsync(
            $"/api/invites/{Uri.EscapeDataString(code)}/accept",
            new { displayName = "Child", dateOfBirth = "2027-01-01" });
        Assert.Equal(HttpStatusCode.BadRequest, futureDate.StatusCode);

        var accepted = await invitee.PostAsJsonAsync(
            $"/api/invites/{Uri.EscapeDataString(code)}/accept",
            new { displayName = "Child", dateOfBirth = "2015-05-10" });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var responseBody = await accepted.Content.ReadAsStringAsync();
        Assert.DoesNotContain("dateOfBirth", responseBody, StringComparison.OrdinalIgnoreCase);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var member = await db.FamilyMembers.SingleAsync(m => m.DisplayName == "Child");
        Assert.Equal(new DateOnly(2015, 5, 10), member.DateOfBirth);
        Assert.Equal(FamilyOS.Domain.Common.FamilyRole.Child, member.Role);

        var ownerBirthDate = await owner.GetAsync($"/api/family/members/{member.Id:D}/date-of-birth");
        Assert.Equal(HttpStatusCode.OK, ownerBirthDate.StatusCode);
        using var ownerBirthDateJson = JsonDocument.Parse(await ownerBirthDate.Content.ReadAsStringAsync());
        Assert.Equal("2015-05-10", ownerBirthDateJson.RootElement.GetProperty("dateOfBirth").GetString());

        var childBirthDate = await invitee.GetAsync($"/api/family/members/{member.Id:D}/date-of-birth");
        Assert.Equal(HttpStatusCode.Forbidden, childBirthDate.StatusCode);

        var futureCorrection = await owner.PutAsJsonAsync(
            $"/api/family/members/{member.Id:D}/date-of-birth",
            new { dateOfBirth = "2027-01-01" });
        Assert.Equal(HttpStatusCode.BadRequest, futureCorrection.StatusCode);

        var corrected = await owner.PutAsJsonAsync(
            $"/api/family/members/{member.Id:D}/date-of-birth",
            new { dateOfBirth = "2015-05-11" });
        Assert.Equal(HttpStatusCode.NoContent, corrected.StatusCode);

        await using var verifyScope = _factory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var correctedMember = await verifyDb.FamilyMembers.SingleAsync(m => m.Id == member.Id);
        Assert.Equal(new DateOnly(2015, 5, 11), correctedMember.DateOfBirth);
    }



    [Fact]
    public async Task Birthday_event_sync_is_idempotent_and_tracks_member_changes()
    {
        using var owner = _factory.CreateAuthenticatedClient("birthday-sync-owner");
        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Birthday Sync Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var uniqueId = Guid.NewGuid().ToString("N");
        using var child = _factory.CreateAuthenticatedClient($"birthday-child-{uniqueId}");
        var createInvite = await owner.PostAsJsonAsync("/api/invites", new { role = "Child" });
        Assert.Equal(HttpStatusCode.OK, createInvite.StatusCode);
        using var inviteJson = JsonDocument.Parse(await createInvite.Content.ReadAsStringAsync());
        var code = inviteJson.RootElement.GetProperty("code").GetString()
            ?? throw new InvalidOperationException("Invite code was missing.");
        var accepted = await child.PostAsJsonAsync(
            $"/api/invites/{Uri.EscapeDataString(code)}/accept",
            new { displayName = "Birthday Kid", dateOfBirth = "2016-08-22" });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var member = await db.FamilyMembers.SingleAsync(m => m.DisplayName == "Birthday Kid");
        var now = new DateTimeOffset(2026, 12, 8, 18, 0, 0, TimeSpan.Zero);

        await BirthdayCalendarEventSynchronizer.SyncAsync(db, utcNow: now);
        var first = await db.CalendarEvents.SingleAsync(e => e.RelatedMemberId == member.Id);
        Assert.True(first.IsSystemGenerated);
        Assert.True(first.AllDay);
        Assert.Equal("Birthday Kid's birthday", first.Title);
        var firstEventId = first.Id;

        await BirthdayCalendarEventSynchronizer.SyncAsync(db, utcNow: now);
        Assert.Equal(1, await db.CalendarEvents.CountAsync(e => e.RelatedMemberId == member.Id));

        member.UpdateDisplayName("Updated Birthday Kid");
        member.SetDateOfBirth(new DateOnly(2016, 8, 23));
        await db.SaveChangesAsync();
        await BirthdayCalendarEventSynchronizer.SyncAsync(db, utcNow: now);

        var updated = await db.CalendarEvents.SingleAsync(e => e.RelatedMemberId == member.Id);
        Assert.Equal(firstEventId, updated.Id);
        Assert.Equal("Updated Birthday Kid's birthday", updated.Title);
        Assert.Equal(new DateTime(2027, 8, 23, 5, 0, 0, DateTimeKind.Utc), updated.StartUtc);
    }

    [Fact]
    public async Task Adult_birthday_is_private_until_the_adult_opts_in()
    {
        using var owner = _factory.CreateAuthenticatedClient("adult-birthday-optin-owner");
        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Adult Birthday Privacy",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);
        using var familyJson = JsonDocument.Parse(await createFamily.Content.ReadAsStringAsync());
        var memberId = familyJson.RootElement.GetProperty("currentMemberId").GetGuid();

        var privateDate = await owner.PutAsJsonAsync(
            $"/api/family/members/{memberId:D}/date-of-birth",
            new { dateOfBirth = "1980-04-12", shareBirthday = false });
        Assert.Equal(HttpStatusCode.NoContent, privateDate.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var now = new DateTimeOffset(2026, 12, 8, 18, 0, 0, TimeSpan.Zero);
        await BirthdayCalendarEventSynchronizer.SyncAsync(db, utcNow: now);
        Assert.Empty(await db.CalendarEvents.Where(e => e.RelatedMemberId == memberId).ToListAsync());

        var shareDate = await owner.PutAsJsonAsync(
            $"/api/family/members/{memberId:D}/date-of-birth",
            new { dateOfBirth = "1980-04-12", shareBirthday = true });
        Assert.Equal(HttpStatusCode.NoContent, shareDate.StatusCode);

        await BirthdayCalendarEventSynchronizer.SyncAsync(db, utcNow: now);
        var birthdayEvent = await db.CalendarEvents.SingleAsync(e => e.RelatedMemberId == memberId);
        Assert.Equal("Owner's birthday", birthdayEvent.Title);
    }



    [Fact]
    public async Task Direct_child_member_creation_is_rejected_and_requires_invitation_acceptance()
    {
        using var owner = _factory.CreateAuthenticatedClient("direct-child-block-owner");
        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Direct Child Block Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var uniqueId = Guid.NewGuid().ToString("N");
        var response = await owner.PostAsJsonAsync("/api/family/members", new
        {
            email = $"blocked-child-{uniqueId}@example.test",
            displayName = "Blocked Child",
            role = "Child",
            externalIdentityId = $"blocked-child-{uniqueId}",
            firstName = "Blocked",
            lastName = "Child",
            dateOfBirth = "2016-08-22"
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("invitation", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        Assert.Empty(await db.FamilyMembers.Where(m => m.DisplayName == "Blocked Child").ToListAsync());
        Assert.Empty(await db.Users.Where(u => u.Email == $"blocked-child-{uniqueId}@example.test").ToListAsync());
    }

    [Fact]
    public async Task Role_changes_require_dob_and_match_the_age_based_experience()
    {
        using var owner = _factory.CreateAuthenticatedClient("role-transition-owner");
        using var adult = _factory.CreateAuthenticatedClient("role-transition-adult");
        var createFamily = await owner.PostAsJsonAsync("/api/family", new
        {
            name = "Role Transition Household",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Owner"
        });
        Assert.Equal(HttpStatusCode.OK, createFamily.StatusCode);

        var invite = await owner.PostAsJsonAsync("/api/invites", new { role = "Adult" });
        Assert.Equal(HttpStatusCode.OK, invite.StatusCode);
        using var inviteJson = JsonDocument.Parse(await invite.Content.ReadAsStringAsync());
        var code = inviteJson.RootElement.GetProperty("code").GetString()
            ?? throw new InvalidOperationException("Invite code was missing.");
        var accepted = await adult.PostAsJsonAsync(
            $"/api/invites/{Uri.EscapeDataString(code)}/accept",
            new { displayName = "Young Adult" });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        using var acceptedJson = JsonDocument.Parse(await accepted.Content.ReadAsStringAsync());
        var memberId = acceptedJson.RootElement.GetProperty("id").GetGuid();

        var missingDate = await owner.PostAsJsonAsync(
            $"/api/family/members/{memberId:D}/change-role",
            new { role = "Teen" });
        Assert.Equal(HttpStatusCode.BadRequest, missingDate.StatusCode);

        var setDate = await owner.PutAsJsonAsync(
            $"/api/family/members/{memberId:D}/date-of-birth",
            new { dateOfBirth = "2010-04-12" });
        Assert.Equal(HttpStatusCode.NoContent, setDate.StatusCode);

        var wrongRole = await owner.PostAsJsonAsync(
            $"/api/family/members/{memberId:D}/change-role",
            new { role = "Child" });
        Assert.Equal(HttpStatusCode.BadRequest, wrongRole.StatusCode);

        var matchingRole = await owner.PostAsJsonAsync(
            $"/api/family/members/{memberId:D}/change-role",
            new { role = "Teen" });
        Assert.Equal(HttpStatusCode.OK, matchingRole.StatusCode);
    }

    private static int CountOccurrences(string value, string search)
    {
        var count = 0;
        var index = 0;
        while ((index = value.IndexOf(search, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += search.Length;
        }
        return count;
    }
}
