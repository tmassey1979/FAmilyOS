using FamilyOS.Application.Interfaces;
using FamilyOS.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Api.Hubs;

/// <summary>
/// Realtime family chat. Connections are grouped by member rather than family so
/// inactive members are excluded from subsequent broadcasts without relying on
/// a long-lived SignalR connection to reauthorize itself.
/// </summary>
[Authorize(Policy = FamilyAuthPolicies.FamilyMember)]
public class FamilyChatHub : Hub
{
    private readonly ICurrentUserService _current;

    public FamilyChatHub(ICurrentUserService current) => _current = current;

    public override async Task OnConnectedAsync()
    {
        var (familyId, memberId, _) = await _current.RequireFamilyAsync(Context.ConnectionAborted);
        await Groups.AddToGroupAsync(Context.ConnectionId, MemberGroupName(familyId, memberId));
        await base.OnConnectedAsync();
    }

    public async Task JoinFamily()
    {
        var (familyId, memberId, _) = await _current.RequireFamilyAsync(Context.ConnectionAborted);
        await Groups.AddToGroupAsync(Context.ConnectionId, MemberGroupName(familyId, memberId));
    }

    public static string MemberGroupName(Guid familyId, Guid memberId) =>
        $"family:{familyId:N}:member:{memberId:N}";
}

public sealed class SignalRFamilyChatNotifier : IFamilyChatNotifier
{
    private readonly IHubContext<FamilyChatHub> _hub;
    private readonly IFamilyOsDbContext _db;

    public SignalRFamilyChatNotifier(
        IHubContext<FamilyChatHub> hub,
        IFamilyOsDbContext db)
    {
        _hub = hub;
        _db = db;
    }

    public async Task MessageSentAsync(
        Guid familyId,
        ChatMessageRealtimeDto message,
        CancellationToken ct = default)
    {
        // Resolve recipients at send time. A member deactivated after connecting
        // is omitted even though their old SignalR connection may still exist.
        var activeMemberIds = await (
            from member in _db.FamilyMembers.AsNoTracking()
            join user in _db.Users.AsNoTracking() on member.UserId equals user.Id
            where member.FamilyId == familyId
                && member.IsActive
                && user.FamilyId == familyId
                && user.FamilyMemberId == member.Id
            select member.Id)
            .ToListAsync(ct);

        if (activeMemberIds.Count == 0)
            return;

        var groups = activeMemberIds
            .Select(memberId => FamilyChatHub.MemberGroupName(familyId, memberId))
            .ToArray();

        await _hub.Clients.Groups(groups)
            .SendAsync("messageReceived", message, ct);
    }
}
