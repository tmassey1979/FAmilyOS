using FamilyOS.Application.Common;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Family;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Application.Family;

public record ProfileDto(
    Guid MemberId,
    Guid UserId,
    string DisplayName,
    FamilyRole Role,
    string? AvatarUrl,
    bool IsActive);

public record GetMyProfileQuery() : IRequest<ProfileDto>;

public record UpdateMyDisplayNameCommand(string DisplayName) : IRequest<ProfileDto>;

public record SetMyAvatarCommand(string AvatarUrl) : IRequest<ProfileDto>;

public record ClearMyAvatarCommand() : IRequest<ProfileDto>;

public record UpdateMemberDateOfBirthCommand(Guid MemberId, DateOnly? DateOfBirth, bool? ShareBirthday = null) : IRequest<bool>;

public record MemberDateOfBirthDto(DateOnly? DateOfBirth, bool ShareBirthday, FamilyRole? SuggestedRole);

public record GetMemberDateOfBirthQuery(Guid MemberId) : IRequest<MemberDateOfBirthDto>;

/// <summary>Owner (or self) can update another member's display name.</summary>
public record UpdateMemberDisplayNameCommand(Guid MemberId, string DisplayName) : IRequest<MemberDto>;

public class ProfileCommandHandlers :
    IRequestHandler<GetMyProfileQuery, ProfileDto>,
    IRequestHandler<UpdateMyDisplayNameCommand, ProfileDto>,
    IRequestHandler<SetMyAvatarCommand, ProfileDto>,
    IRequestHandler<ClearMyAvatarCommand, ProfileDto>,
    IRequestHandler<UpdateMemberDisplayNameCommand, MemberDto>,
    IRequestHandler<UpdateMemberDateOfBirthCommand, bool>,
    IRequestHandler<GetMemberDateOfBirthQuery, MemberDateOfBirthDto>
{
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserService _current;

    public ProfileCommandHandlers(IFamilyOsDbContext db, ICurrentUserService current)
    {
        _db = db;
        _current = current;
    }

    public async Task<ProfileDto> Handle(GetMyProfileQuery query, CancellationToken ct)
    {
        var member = await LoadSelfAsync(ct);
        return ToProfile(member);
    }

    public async Task<ProfileDto> Handle(UpdateMyDisplayNameCommand cmd, CancellationToken ct)
    {
        var member = await LoadSelfAsync(ct);
        member.UpdateDisplayName(cmd.DisplayName);
        await _db.SaveChangesAsync(ct);
        return ToProfile(member);
    }

    public async Task<ProfileDto> Handle(SetMyAvatarCommand cmd, CancellationToken ct)
    {
        var member = await LoadSelfAsync(ct);
        member.SetAvatarUrl(cmd.AvatarUrl);
        await _db.SaveChangesAsync(ct);
        return ToProfile(member);
    }

    public async Task<ProfileDto> Handle(ClearMyAvatarCommand cmd, CancellationToken ct)
    {
        var member = await LoadSelfAsync(ct);
        member.ClearAvatar();
        await _db.SaveChangesAsync(ct);
        return ToProfile(member);
    }

    public async Task<MemberDto> Handle(UpdateMemberDisplayNameCommand cmd, CancellationToken ct)
    {
        var (familyId, actorMemberId, role) = await _current.RequireFamilyAsync(ct);
        var member = await _db.FamilyMembers
            .FirstOrDefaultAsync(m => m.Id == cmd.MemberId && m.FamilyId == familyId && m.IsActive, ct)
            ?? throw new NotFoundException("Member", cmd.MemberId);

        var isSelf = member.Id == actorMemberId;
        if (!isSelf && role != FamilyRole.Owner)
            throw new ForbiddenException("Only the Owner can rename other members.");

        member.UpdateDisplayName(cmd.DisplayName);
        await _db.SaveChangesAsync(ct);
        return new MemberDto(member.Id, member.UserId, member.DisplayName, member.Role, member.IsActive, member.AvatarUrl);
    }

    public async Task<MemberDateOfBirthDto> Handle(GetMemberDateOfBirthQuery query, CancellationToken ct)
    {
        var (familyId, actorMemberId, actorRole) = await _current.RequireFamilyAsync(ct);
        if (actorRole is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only an Owner or Adult can view family birth dates.");

        var member = await _db.FamilyMembers.AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == query.MemberId && m.FamilyId == familyId && m.IsActive, ct)
            ?? throw new NotFoundException("Member", query.MemberId);
        if (actorRole == FamilyRole.Adult && member.Id != actorMemberId
            && member.Role is not (FamilyRole.Child or FamilyRole.Teen))
            throw new ForbiddenException("Adults can view their own birth date and dependent Child/Teen birth dates only.");
        var family = await _db.Families.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == familyId, ct)
            ?? throw new NotFoundException("Family", familyId);
        var localDate = GetFamilyLocalDate(family.TimeZone, DateTimeOffset.UtcNow);
        var suggestedRole = member.DateOfBirth is DateOnly birthDate && birthDate <= localDate
            ? AgeBasedExperiencePolicy.GetSuggestedRole(birthDate, localDate)
            : null;
        return new MemberDateOfBirthDto(member.DateOfBirth, member.ShareBirthday, suggestedRole);
    }

    public async Task<bool> Handle(UpdateMemberDateOfBirthCommand cmd, CancellationToken ct)
    {
        var (familyId, actorMemberId, actorRole) = await _current.RequireFamilyAsync(ct);
        if (actorRole is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only an Owner or Adult can manage family birth dates.");

        var member = await _db.FamilyMembers
            .FirstOrDefaultAsync(m => m.Id == cmd.MemberId && m.FamilyId == familyId && m.IsActive, ct)
            ?? throw new NotFoundException("Member", cmd.MemberId);

        if (actorRole == FamilyRole.Adult && member.Id != actorMemberId
            && member.Role is not (FamilyRole.Child or FamilyRole.Teen))
            throw new ForbiddenException("Adults can update their own birth date and dependent Child/Teen birth dates only.");

        if (cmd.ShareBirthday.HasValue)
        {
            if (member.Role is FamilyRole.Owner or FamilyRole.Adult)
            {
                if (member.Id != actorMemberId)
                    throw new ForbiddenException("Adults control whether their own birthday is shared.");
                member.SetBirthdaySharing(cmd.ShareBirthday.Value);
            }
            else if (!cmd.ShareBirthday.Value)
            {
                throw new DomainException("Child and Teen birthdays are shared with the family calendar.");
            }
        }

        if (cmd.DateOfBirth is null && (member.Role is FamilyRole.Child or FamilyRole.Teen))
            throw new DomainException("A Child or Teen must have a date of birth.");

        if (cmd.DateOfBirth is DateOnly dateOfBirth)
        {
            var family = await _db.Families.AsNoTracking()
                .FirstOrDefaultAsync(f => f.Id == familyId, ct)
                ?? throw new NotFoundException("Family", familyId);
            var localDate = GetFamilyLocalDate(family.TimeZone, DateTimeOffset.UtcNow);
            if (dateOfBirth > localDate)
                throw new ValidationException("DateOfBirth", "Birth date cannot be in the future.");
            _ = AgeBasedExperiencePolicy.GetSuggestedRole(dateOfBirth, localDate);
        }

        // A DOB only suggests the age-appropriate experience. It never changes
        // the authoritative role or grants permissions.
        member.SetDateOfBirth(cmd.DateOfBirth);
        await _db.SaveChangesAsync(ct);
        return true;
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

    private async Task<FamilyMember> LoadSelfAsync(CancellationToken ct)
    {
        var (familyId, memberId, _) = await _current.RequireFamilyAsync(ct);
        return await _db.FamilyMembers
            .FirstOrDefaultAsync(m => m.Id == memberId && m.FamilyId == familyId && m.IsActive, ct)
            ?? throw new NotFoundException("Member", memberId);
    }

    private static ProfileDto ToProfile(FamilyMember m) =>
        new(m.Id, m.UserId, m.DisplayName, m.Role, m.AvatarUrl, m.IsActive);
}
