using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.CheckIns;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Family;
using FamilyOS.Infrastructure.Identity;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Api.Controllers;

[ApiController]
[Route("api/toddler-routines")]
[Authorize(Policy = FamilyAuthPolicies.FamilyMember)]
public sealed class ToddlerRoutinesController : ControllerBase
{
    private readonly FamilyOsDbContext _db;
    private readonly ICurrentUserService _current;

    public ToddlerRoutinesController(FamilyOsDbContext db, ICurrentUserService current)
    {
        _db = db;
        _current = current;
    }

    [HttpGet("potty-chart")]
    public async Task<ActionResult<PottyChartDto>> GetPottyChart(
        [FromQuery] Guid? memberId = null,
        CancellationToken ct = default)
    {
        var (familyId, currentMemberId, currentRole) = await _current.RequireFamilyAsync(ct);
        var targetId = memberId ?? currentMemberId;
        var target = await GetToddlerMemberAsync(familyId, targetId, ct);
        if (target is null || !CanAccessTarget(currentMemberId, currentRole, target))
            return NotFound();

        var timeZone = GetTimeZone(target.TimeZoneId);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone).DateTime);
        var firstDay = today.AddDays(-6);
        var startUtc = ToUtc(firstDay, timeZone);
        var endUtc = ToUtc(today.AddDays(1), timeZone);

        var attempts = await _db.PottyAttempts.AsNoTracking()
            .Where(item => item.FamilyId == familyId
                && item.MemberId == targetId
                && !item.IsDeleted
                && item.RecordedAtUtc >= startUtc
                && item.RecordedAtUtc < endUtc)
            .OrderByDescending(item => item.RecordedAtUtc)
            .ToListAsync(ct);

        var days = Enumerable.Range(0, 7)
            .Select(offset =>
            {
                var date = firstDay.AddDays(offset);
                var dayAttempts = attempts.Where(item =>
                    DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(
                        new DateTimeOffset(DateTime.SpecifyKind(item.RecordedAtUtc, DateTimeKind.Utc)), timeZone).DateTime) == date).ToList();
                return new PottyChartDayDto(date,
                    dayAttempts.Count(item => item.Kind == PottyAttemptKind.Tried),
                    dayAttempts.Count(item => item.Kind == PottyAttemptKind.UsedPotty));
            }).ToList();

        return Ok(new PottyChartDto(
            target.Id,
            target.DisplayName,
            today,
            days.Sum(day => day.Tries),
            days.Sum(day => day.UsedPotty),
            days,
            attempts.Take(20).Select(ToDto).ToList()));
    }

    [HttpPost("potty-chart")]
    public async Task<ActionResult<PottyAttemptDto>> RecordPottyAttempt(
        [FromBody] RecordPottyAttemptBody body,
        CancellationToken ct)
    {
        var (familyId, currentMemberId, currentRole) = await _current.RequireFamilyAsync(ct);
        var targetId = body.MemberId ?? currentMemberId;
        var target = await GetToddlerMemberAsync(familyId, targetId, ct);
        if (target is null || !CanAccessTarget(currentMemberId, currentRole, target))
            return NotFound();

        if (!Enum.TryParse<PottyAttemptKind>(body.Kind, true, out var kind) || !Enum.IsDefined(kind))
            return BadRequest(new { error = "Choose a positive potty-learning event." });

        var attempt = PottyAttempt.Create(familyId, targetId, kind, DateTime.UtcNow);
        _db.PottyAttempts.Add(attempt);
        await _db.SaveChangesAsync(ct);
        return Ok(ToDto(attempt));
    }

    private async Task<ToddlerMemberContext?> GetToddlerMemberAsync(
        Guid familyId,
        Guid memberId,
        CancellationToken ct)
    {
        var member = await _db.FamilyMembers.AsNoTracking()
            .Where(item => item.Id == memberId && item.FamilyId == familyId && item.IsActive && !item.IsDeleted)
            .Select(item => new { item.Id, item.DisplayName, item.Role, item.DateOfBirth })
            .SingleOrDefaultAsync(ct);
        if (member is null || member.Role != FamilyRole.Child || member.DateOfBirth is null)
            return null;

        var timeZoneId = await _db.Families.AsNoTracking()
            .Where(family => family.Id == familyId)
            .Select(family => family.TimeZone)
            .SingleOrDefaultAsync(ct);
        var timeZone = GetTimeZone(timeZoneId);
        var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone).DateTime);
        var band = AgeBasedExperiencePolicy.GetExperienceBand(member.DateOfBirth, localDate);
        return string.Equals(band, "Toddler", StringComparison.Ordinal)
            ? new ToddlerMemberContext(member.Id, member.DisplayName, timeZoneId)
            : null;
    }

    private static bool CanAccessTarget(Guid currentMemberId, FamilyRole currentRole, ToddlerMemberContext target)
        => currentRole is FamilyRole.Owner or FamilyRole.Adult
            || currentRole == FamilyRole.Child && currentMemberId == target.Id;

    private static TimeZoneInfo GetTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
            return TimeZoneInfo.Utc;
        try { return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Utc; }
        catch (InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }

    private static DateTime ToUtc(DateOnly date, TimeZoneInfo timeZone)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(local, timeZone);
    }

    private static PottyAttemptDto ToDto(PottyAttempt item)
        => new(item.Id, item.MemberId, item.Kind.ToString(), item.RecordedAtUtc);

    private sealed record ToddlerMemberContext(Guid Id, string DisplayName, string? TimeZoneId);
}

public sealed record RecordPottyAttemptBody(string Kind, Guid? MemberId = null);
public sealed record PottyAttemptDto(Guid Id, Guid MemberId, string Kind, DateTime RecordedAtUtc);
public sealed record PottyChartDayDto(DateOnly Date, int Tries, int UsedPotty);
public sealed record PottyChartDto(
    Guid MemberId,
    string MemberName,
    DateOnly LocalDate,
    int TriesThisWeek,
    int UsedPottyThisWeek,
    List<PottyChartDayDto> Days,
    List<PottyAttemptDto> RecentAttempts);
