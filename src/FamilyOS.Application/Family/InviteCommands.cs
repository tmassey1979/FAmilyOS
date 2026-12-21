using System.Net;
using FamilyOS.Application.Common;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Family;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FamilyOS.Application.Family;

public record InviteDto(
    Guid Id,
    string Code,
    string Role,
    string? EmailHint,
    DateTime ExpiresAtUtc,
    bool IsOpen,
    DateTime? AcceptedAtUtc,
    bool EmailSent = false);

public record InvitePreviewDto(
    string Code,
    string FamilyName,
    string Role,
    DateTime ExpiresAtUtc,
    bool IsOpen);

public record CreateInviteCommand(
    FamilyRole Role = FamilyRole.Adult,
    string? EmailHint = null,
    int ValidDays = 14) : IRequest<InviteDto>;

public record ListInvitesQuery() : IRequest<List<InviteDto>>;
public record RevokeInviteCommand(Guid InviteId) : IRequest;
public record GetInvitePreviewQuery(string Code) : IRequest<InvitePreviewDto>;
public record AcceptInviteCommand(string Code, string? DisplayName = null, DateOnly? DateOfBirth = null) : IRequest<MemberDto>;

public class InviteCommandHandlers :
    IRequestHandler<CreateInviteCommand, InviteDto>,
    IRequestHandler<ListInvitesQuery, List<InviteDto>>,
    IRequestHandler<RevokeInviteCommand>,
    IRequestHandler<GetInvitePreviewQuery, InvitePreviewDto>,
    IRequestHandler<AcceptInviteCommand, MemberDto>
{
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserService _current;
    private readonly IEmailSender _emailSender;
    private readonly ILogger<InviteCommandHandlers> _logger;

    public InviteCommandHandlers(
        IFamilyOsDbContext db,
        ICurrentUserService current,
        IEmailSender emailSender,
        ILogger<InviteCommandHandlers> logger)
    {
        _db = db;
        _current = current;
        _emailSender = emailSender;
        _logger = logger;
    }

    public async Task<InviteDto> Handle(CreateInviteCommand cmd, CancellationToken ct)
    {
        var (familyId, memberId, role) = await _current.RequireFamilyAsync(ct);
        if (role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only Owner or Adult can create invites.");

        if (cmd.Role == FamilyRole.Owner)
            throw new ValidationException("Role", "Cannot invite as Owner.");

        if (!string.IsNullOrWhiteSpace(cmd.EmailHint)
            && (!System.Net.Mail.MailAddress.TryCreate(cmd.EmailHint.Trim(), out var recipient)
                || !string.Equals(recipient.Address, cmd.EmailHint.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            throw new ValidationException("EmailHint", "Enter a valid recipient email address.");
        }

        var invite = FamilyInvite.Create(familyId, memberId, cmd.Role, cmd.EmailHint, cmd.ValidDays);
        _db.FamilyInvites.Add(invite);
        await _db.SaveChangesAsync(ct);

        var emailSent = false;
        if (!string.IsNullOrWhiteSpace(invite.EmailHint))
        {
            var family = await _db.Families.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == familyId, ct);
            var familyName = family?.Name ?? "your household";
            var safeFamilyName = WebUtility.HtmlEncode(familyName);
            var safeCode = WebUtility.HtmlEncode(invite.Code);
            var deepLink = $"familyos://invite/{Uri.EscapeDataString(invite.Code)}";
            var safeDeepLink = WebUtility.HtmlEncode(deepLink);
            var expires = invite.ExpiresAtUtc.ToUniversalTime().ToString("MMMM d, yyyy 'at' h:mm tt 'UTC'");
            var html = $"<p>You have been invited to join <strong>{safeFamilyName}</strong> on FamilyOS.</p>" +
                $"<p>Open the invitation in the FamilyOS app: <a href=\"{safeDeepLink}\">Accept your invitation</a></p>" +
                $"<p>If the app does not open, enter this invite code: <strong>{safeCode}</strong></p>" +
                $"<p>This invitation expires {WebUtility.HtmlEncode(expires)}.</p>";
            var text = $"You have been invited to join {familyName} on FamilyOS.\n\n" +
                $"Open in FamilyOS: {deepLink}\n\nInvite code: {invite.Code}\n\nExpires: {expires}.";
            try
            {
                await _emailSender.SendAsync(invite.EmailHint, $"You're invited to join {familyName} on FamilyOS", html, text, ct);
                emailSent = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The invite is already committed. Preserve it and report the delivery
                // outcome so the caller can retry or share the code without duplicating it.
                _logger.LogError(
                    "Family invite email delivery failed for invite {InviteId}: outcome {Outcome}.",
                    invite.Id, EmailDeliveryException.Classify(ex));
            }
        }

        return ToDto(invite) with { EmailSent = emailSent };
    }

    public async Task<List<InviteDto>> Handle(ListInvitesQuery query, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        if (role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only Owner or Adult can list invites.");

        var list = await _db.FamilyInvites.AsNoTracking()
            .Where(i => i.FamilyId == familyId)
            .OrderByDescending(i => i.CreatedAtUtc)
            .Take(50)
            .ToListAsync(ct);
        return list.Select(ToDto).ToList();
    }

    public async Task Handle(RevokeInviteCommand cmd, CancellationToken ct)
    {
        var (familyId, _, role) = await _current.RequireFamilyAsync(ct);
        if (role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only Owner or Adult can revoke invites.");

        var invite = await _db.FamilyInvites
            .FirstOrDefaultAsync(i => i.Id == cmd.InviteId && i.FamilyId == familyId, ct)
            ?? throw new NotFoundException("FamilyInvite", cmd.InviteId);
        invite.Revoke();
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new DomainException("This invitation was accepted before it could be revoked. Deactivate the member instead if needed.");
        }
    }

    public async Task<InvitePreviewDto> Handle(GetInvitePreviewQuery query, CancellationToken ct)
    {
        var code = NormalizeCode(query.Code);
        var invite = await _db.FamilyInvites.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Code == code, ct)
            ?? throw new NotFoundException("This invite code was not found. Check the code or ask for a new invite."); // never echo the code: exceptions are logged

        var family = await _db.Families.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == invite.FamilyId, ct)
            ?? throw new NotFoundException("Family", invite.FamilyId);

        return new InvitePreviewDto(
            invite.Code,
            family.Name,
            invite.Role.ToString(),
            invite.ExpiresAtUtc,
            invite.IsOpen);
    }

    public async Task<MemberDto> Handle(AcceptInviteCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);

        var externalId = _current.ExternalIdentityId
            ?? throw new ForbiddenException("Sign in before accepting an invite.");

        var code = NormalizeCode(cmd.Code);
        var invite = await _db.FamilyInvites
            .FirstOrDefaultAsync(i => i.Code == code, ct)
            ?? throw new NotFoundException("This invite code was not found. Check the code or ask for a new invite."); // never echo the code: exceptions are logged

        // Give the caller one clear reason instead of collapsing every closed
        // invite into the same generic conflict.
        if (invite.IsRevoked)
            throw new DomainException("This invitation was revoked by the family. Ask a family administrator for a new invite.");
        if (invite.AcceptedAtUtc.HasValue)
            throw new DomainException("This invitation has already been used. Ask a family administrator for a new invite.");
        if (invite.ExpiresAtUtc <= DateTime.UtcNow)
            throw new DomainException("This invitation has expired. Ask a family administrator for a new invite.");

        // Load the family independently from its membership collection. The aggregate
        // navigation can contain stale membership state in long-lived contexts; invite
        // acceptance must reconcile against the membership table itself.
        var family = await _db.Families
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == invite.FamilyId, ct)
            ?? throw new NotFoundException("Family", invite.FamilyId);

        var user = await _db.Users.FirstOrDefaultAsync(u => u.ExternalIdentityId == externalId, ct);
        if (user is not null && user.FamilyId.HasValue && user.FamilyId != invite.FamilyId)
        {
            throw new DomainException(
                "This account is linked to another family. Sign in with the intended account, or leave the other family before accepting this invitation.");
        }

        if (user is null)
        {
            // Do not persist a partial user before membership and invite acceptance succeed.
            user = User.Create(
                externalId,
                invite.EmailHint ?? $"{externalId}@familyos.local",
                cmd.DisplayName?.Split(' ').FirstOrDefault() ?? "Member",
                "");
            _db.Users.Add(user);
        }

        var display = string.IsNullOrWhiteSpace(cmd.DisplayName)
            ? user.DisplayName
            : cmd.DisplayName.Trim();

        // Do not make membership decisions from Family.Members. Query the table directly,
        // including soft-deleted rows, because the unique (FamilyId, UserId) index also
        // includes soft-deleted memberships. Reusing that row avoids both duplicate-key
        // failures and stale aggregate tracking during reactivation.
        var member = await _db.FamilyMembers
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(m => m.FamilyId == family.Id && m.UserId == user.Id, ct);

        if (member is not null && member.IsActive && !member.IsDeleted)
        {
            throw new DomainException(
                "This account is already an active member of this family. Return to the family instead of accepting the invite again.");
        }

        if (invite.Role is FamilyRole.Child or FamilyRole.Teen)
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
            if (suggestedRole != invite.Role)
                throw new ValidationException("DateOfBirth", $"This birth date suggests the {suggestedRole} experience. Ask the family administrator for a matching invitation.");
        }

        if (member is null)
        {
            member = FamilyMember.Create(family.Id, user.Id, invite.Role, display);
            _db.FamilyMembers.Add(member);
        }
        else
        {
            // Restore soft-deleted memberships as well as reactivating inactive ones.
            member.Restore();
            member.Reactivate(invite.Role, display);
        }

        if (cmd.DateOfBirth is DateOnly dateOfBirth)
            member.SetDateOfBirth(dateOfBirth);

        user.AssignToFamily(family.Id, member.Id);
        invite.Accept(member.Id);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another device accepted (or the family revoked) this invite between our read and write.
            throw new DomainException("This invitation was just used or revoked. Ask a family administrator for a new invite.");
        }
        return new MemberDto(member.Id, user.Id, member.DisplayName, member.Role, member.IsActive);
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

    private static string NormalizeCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ValidationException("Code", "Invite code is required.");
        return code.Trim().ToUpperInvariant().Replace(" ", "");
    }

    private static InviteDto ToDto(FamilyInvite i) => new(
        i.Id, i.Code, i.Role.ToString(), i.EmailHint, i.ExpiresAtUtc, i.IsOpen, i.AcceptedAtUtc);
}
