using Microsoft.Extensions.Logging;
using System.Diagnostics;
using FamilyOS.Application.Common;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Family;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Application.Family;

public record CreateFamilyCommand(
    string Name,
    string? TimeZone,
    string? Currency,
    string OwnerDisplayName,
    string OwnerEmail,
    string? OwnerFirstName,
    string? OwnerLastName) : IRequest<FamilyDto>;

public record AddFamilyMemberCommand(
    string Email,
    string DisplayName,
    FamilyRole Role,
    string? ExternalIdentityId,
    string? FirstName,
    string? LastName,
    DateOnly? DateOfBirth = null) : IRequest<MemberDto>;

public record ChangeMemberRoleCommand(Guid MemberId, FamilyRole Role) : IRequest<MemberDto>;
public record DeactivateMemberCommand(Guid MemberId) : IRequest<MemberDto>;

public record QuietHoursDto(bool Enabled, int? StartMinutes, int? EndMinutes, string? StartLabel, string? EndLabel);
public record GetQuietHoursQuery() : IRequest<QuietHoursDto>;
public record UpdateQuietHoursCommand(bool Enabled, int? StartMinutes, int? EndMinutes) : IRequest<QuietHoursDto>;

public class FamilyCommandHandlers :
    IRequestHandler<CreateFamilyCommand, FamilyDto>,
    IRequestHandler<AddFamilyMemberCommand, MemberDto>,
    IRequestHandler<ChangeMemberRoleCommand, MemberDto>,
    IRequestHandler<DeactivateMemberCommand, MemberDto>,
    IRequestHandler<GetQuietHoursQuery, QuietHoursDto>,
    IRequestHandler<UpdateQuietHoursCommand, QuietHoursDto>
{
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserService _current;
    private readonly ILogger<FamilyCommandHandlers> _logger;

    public FamilyCommandHandlers(IFamilyOsDbContext db, ICurrentUserService current, ILogger<FamilyCommandHandlers> logger)
    {
        _db = db;
        _current = current;
        _logger = logger;
    }

    public async Task<FamilyDto> Handle(CreateFamilyCommand cmd, CancellationToken ct)
    {
        var total = Stopwatch.StartNew();
        _logger.LogInformation("Create-family handler entered.");
        var currentLoad = Stopwatch.StartNew();
        await _current.EnsureLoadedAsync(ct);
        _logger.LogInformation("Create-family current-user check completed in {ElapsedMs}ms.", currentLoad.Elapsed.TotalMilliseconds);

        if (_current.FamilyId.HasValue)
            throw new DomainException("You already belong to a family. Leave it before creating another.");

        var externalId = _current.ExternalIdentityId
            ?? throw new ForbiddenException("Sign in before creating a family.");

        var userLookup = Stopwatch.StartNew();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.ExternalIdentityId == externalId, ct);
        _logger.LogInformation("Create-family user lookup completed in {ElapsedMs}ms. Found={Found}.",
            userLookup.Elapsed.TotalMilliseconds, user is not null);
        if (user == null)
        {
            user = User.Create(
                externalId,
                string.IsNullOrWhiteSpace(cmd.OwnerEmail) ? $"{externalId}@familyos.local" : cmd.OwnerEmail,
                cmd.OwnerFirstName ?? "Owner",
                cmd.OwnerLastName ?? "");
            _db.Users.Add(user);
            var userSave = Stopwatch.StartNew();
            _logger.LogInformation("Create-family user save started.");
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Create-family user save completed in {ElapsedMs}ms.", userSave.Elapsed.TotalMilliseconds);
        }
        else if (user.FamilyId.HasValue)
        {
            throw new DomainException("This account is already linked to a family.");
        }

        // Build the family, owner membership, and user-family link in one unit of work.
        // A single SaveChanges call lets EF Core/PostgreSQL commit all inserts and updates
        // atomically; the previous two-save sequence could leave an orphaned family behind.
        var family = FamilyOS.Domain.Family.Family.Create(cmd.Name, cmd.TimeZone ?? "America/Chicago", cmd.Currency ?? "USD");
        _db.Families.Add(family);

        var displayName = string.IsNullOrWhiteSpace(cmd.OwnerDisplayName)
            ? user.DisplayName
            : cmd.OwnerDisplayName.Trim();

        var owner = family.AddMember(user, FamilyRole.Owner, displayName);
        user.AssignToFamily(family.Id, owner.Id);

        var save = Stopwatch.StartNew();
        _logger.LogInformation("Create-family atomic save started.");
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // EF's exception identifies the entity entries whose UPDATE/DELETE affected
            // zero rows. Log only entity types and states, never user data or token claims.
            var failedEntries = ex.Entries
                .Select(entry => new
                {
                    Entity = entry.Metadata.ClrType.Name,
                    State = entry.State.ToString()
                })
                .ToArray();
            _logger.LogError(ex,
                "Create-family concurrency conflict. FailedEntries={@FailedEntries}",
                failedEntries);
            throw;
        }

        _logger.LogInformation("Create-family atomic save completed in {ElapsedMs}ms.",
            save.Elapsed.TotalMilliseconds);

        _logger.LogInformation("Create-family handler completed in {ElapsedMs}ms.", total.Elapsed.TotalMilliseconds);
        return new FamilyDto(
            family.Id, family.Name, family.TimeZone, family.Currency,
            new List<MemberDto>
            {
                new(owner.Id, user.Id, owner.DisplayName, owner.Role, owner.IsActive)
            }, owner.Id);
    }

    public async Task<MemberDto> Handle(AddFamilyMemberCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        if (role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only Owner or Adult can add members.");
        if (cmd.Role is FamilyRole.Child or FamilyRole.Teen)
            throw new ValidationException("Role", "Child and Teen members must accept a family invitation so their date of birth and age-based experience can be verified.");

        var family = await _db.Families
            .Include(f => f.Members)
            .FirstOrDefaultAsync(f => f.Id == familyId, ct)
            ?? throw new NotFoundException("Family", familyId);

        if (cmd.Role is FamilyRole.Child or FamilyRole.Teen)
        {
            if (cmd.DateOfBirth is null)
                throw new ValidationException("DateOfBirth", "A date of birth is required for Child and Teen accounts.");
        }

        if (cmd.DateOfBirth is DateOnly birthDate)
        {
            var localDate = GetFamilyLocalDate(family.TimeZone, DateTimeOffset.UtcNow);
            if (birthDate > localDate)
                throw new ValidationException("DateOfBirth", "Birth date cannot be in the future.");
            var suggestedRole = AgeBasedExperiencePolicy.GetSuggestedRole(birthDate, localDate);
            if (cmd.Role != FamilyRole.Owner && suggestedRole != cmd.Role)
                throw new ValidationException("DateOfBirth", $"This birth date suggests the {suggestedRole} experience. Select the matching member role.");
        }

        var externalId = string.IsNullOrWhiteSpace(cmd.ExternalIdentityId)
            ? cmd.Email.Trim().ToLowerInvariant()
            : cmd.ExternalIdentityId.Trim();

        var existingUser = await _db.Users.FirstOrDefaultAsync(
            u => u.ExternalIdentityId == externalId || u.Email == cmd.Email.Trim().ToLowerInvariant(), ct);

        User user;
        if (existingUser != null)
        {
            if (existingUser.FamilyId.HasValue && existingUser.FamilyId != familyId)
                throw new DomainException("User already belongs to a different family.");
            user = existingUser;
        }
        else
        {
            user = User.Create(
                externalId,
                cmd.Email,
                cmd.FirstName ?? cmd.DisplayName.Split(' ').FirstOrDefault() ?? "Member",
                cmd.LastName ?? "");
            _db.Users.Add(user);
            await _db.SaveChangesAsync(ct);
        }

        if (family.Members.Any(m => m.UserId == user.Id && m.IsActive))
            throw new DomainException("User is already an active member of this family.");

        var member = family.AddMember(user, cmd.Role, cmd.DisplayName);
        if (cmd.DateOfBirth is DateOnly dateOfBirth)
            member.SetDateOfBirth(dateOfBirth);
        user.AssignToFamily(family.Id, member.Id);
        await _db.SaveChangesAsync(ct);

        return new MemberDto(member.Id, user.Id, member.DisplayName, member.Role, member.IsActive);
    }

    public async Task<MemberDto> Handle(ChangeMemberRoleCommand cmd, CancellationToken ct)
    {
        var (familyId, actorMemberId, role) = await _current.RequireFamilyAsync(ct);
        if (role != FamilyRole.Owner)
            throw new ForbiddenException("Only the Owner can change roles.");

        var member = await _db.FamilyMembers
            .FirstOrDefaultAsync(m => m.Id == cmd.MemberId && m.FamilyId == familyId, ct)
            ?? throw new NotFoundException("Member", cmd.MemberId);

        if (member.Id == actorMemberId && cmd.Role != FamilyRole.Owner)
            throw new DomainException("Owner cannot demote themselves. Transfer ownership first.");

        if ((cmd.Role is FamilyRole.Child or FamilyRole.Teen) && member.DateOfBirth is null)
            throw new ValidationException("DateOfBirth", "A date of birth is required before assigning a Child or Teen role.");

        if (member.DateOfBirth is DateOnly dateOfBirth)
        {
            var family = await _db.Families.AsNoTracking()
                .FirstOrDefaultAsync(f => f.Id == familyId, ct)
                ?? throw new NotFoundException("Family", familyId);
            var localDate = GetFamilyLocalDate(family.TimeZone, DateTimeOffset.UtcNow);
            if (dateOfBirth > localDate)
                throw new ValidationException("DateOfBirth", "Birth date cannot be in the future.");
            var suggestedRole = AgeBasedExperiencePolicy.GetSuggestedRole(dateOfBirth, localDate);
            if (cmd.Role != FamilyRole.Owner && suggestedRole != cmd.Role)
                throw new ValidationException("Role", $"This birth date suggests the {suggestedRole} experience.");
        }

        if (cmd.Role == FamilyRole.Owner && member.Role != FamilyRole.Owner)
        {
            var owners = await _db.FamilyMembers
                .Where(m => m.FamilyId == familyId && m.Role == FamilyRole.Owner && m.IsActive)
                .ToListAsync(ct);
            foreach (var o in owners)
                o.ChangeRole(FamilyRole.Adult);
        }

        member.ChangeRole(cmd.Role);
        await _db.SaveChangesAsync(ct);
        return new MemberDto(member.Id, member.UserId, member.DisplayName, member.Role, member.IsActive);
    }

    public async Task<MemberDto> Handle(DeactivateMemberCommand cmd, CancellationToken ct)
    {
        var (familyId, actorMemberId, role) = await _current.RequireFamilyAsync(ct);
        if (role != FamilyRole.Owner)
            throw new ForbiddenException("Only the Owner can deactivate members.");

        var member = await _db.FamilyMembers
            .FirstOrDefaultAsync(m => m.Id == cmd.MemberId && m.FamilyId == familyId, ct)
            ?? throw new NotFoundException("Member", cmd.MemberId);

        if (member.Id == actorMemberId)
            throw new DomainException("Cannot deactivate yourself.");

        if (member.Role == FamilyRole.Owner)
            throw new DomainException("Cannot deactivate the Owner.");

        member.Deactivate();

        // Revoke device tokens immediately so an inactive member cannot continue
        // receiving household notifications on a previously registered device.
        var activeDevices = await _db.DeviceRegistrations
            .Where(device => device.FamilyId == familyId
                && device.MemberId == member.Id
                && device.IsActive)
            .ToListAsync(ct);
        foreach (var device in activeDevices)
            device.Deactivate();

        // Stop background calendar synchronization and erase the member's OAuth
        // credentials as soon as their household membership is revoked.
        var activeCalendarConnections = await _db.GoogleCalendarConnections
            .Where(connection => connection.FamilyId == familyId
                && connection.MemberId == member.Id
                && connection.IsActive)
            .ToListAsync(ct);
        foreach (var connection in activeCalendarConnections)
            connection.Disconnect();

        // A deactivated member must be able to accept a future invitation.
        // Clear only the association that points at this exact membership.
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == member.UserId, ct);
        if (user?.FamilyId == familyId && user.FamilyMemberId == member.Id)
            user.ClearFamilyAssociation();

        await _db.SaveChangesAsync(ct);
        return new MemberDto(member.Id, member.UserId, member.DisplayName, member.Role, member.IsActive);
    }

    public async Task<QuietHoursDto> Handle(GetQuietHoursQuery query, CancellationToken ct)
    {
        var (familyId, memberId, _) = await _current.RequireFamilyAsync(ct);
        var member = await _db.FamilyMembers
            .FirstOrDefaultAsync(m => m.Id == memberId && m.FamilyId == familyId, ct)
            ?? throw new NotFoundException("Member", memberId);
        return ToQuietHoursDto(member);
    }

    public async Task<QuietHoursDto> Handle(UpdateQuietHoursCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, _) = await _current.RequireFamilyAsync(ct);
        var member = await _db.FamilyMembers
            .FirstOrDefaultAsync(m => m.Id == memberId && m.FamilyId == familyId, ct)
            ?? throw new NotFoundException("Member", memberId);
        member.SetQuietHours(cmd.Enabled, cmd.StartMinutes, cmd.EndMinutes);
        await _db.SaveChangesAsync(ct);
        return ToQuietHoursDto(member);
    }

    private static DateOnly GetFamilyLocalDate(string? timeZoneId, DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
            return DateOnly.FromDateTime(utcNow.UtcDateTime);

        try
        {
            var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, timeZone).DateTime);
        }
        catch (TimeZoneNotFoundException)
        {
            return DateOnly.FromDateTime(utcNow.UtcDateTime);
        }
        catch (InvalidTimeZoneException)
        {
            return DateOnly.FromDateTime(utcNow.UtcDateTime);
        }
    }

    private static QuietHoursDto ToQuietHoursDto(FamilyMember member)
    {
        static string? Label(int? mins)
        {
            if (mins is null) return null;
            var h = mins.Value / 60;
            var m = mins.Value % 60;
            return $"{h:D2}:{m:D2}";
        }
        return new QuietHoursDto(
            member.QuietHoursEnabled,
            member.QuietHoursStartMinutes,
            member.QuietHoursEndMinutes,
            Label(member.QuietHoursStartMinutes),
            Label(member.QuietHoursEndMinutes));
    }
}
