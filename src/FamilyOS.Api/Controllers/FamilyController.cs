using FamilyOS.Application.Family;
using FamilyOS.Domain.Common;
using FamilyOS.Infrastructure.Identity;
using FamilyOS.Infrastructure.Persistence;
using FamilyOS.Application.Interfaces;
using FamilyOS.Api.Security;
using Microsoft.EntityFrameworkCore;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyOS.Api.Controllers;

[ApiController]
[Route("api/family")]
public class FamilyController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly FamilyOsDbContext _db;
    private readonly ICurrentUserService _current;
    private readonly ILogger<FamilyController> _logger;
    private readonly IWebHostEnvironment _environment;
    private readonly IConfiguration _configuration;

    public FamilyController(
        IMediator mediator,
        FamilyOsDbContext db,
        ICurrentUserService current,
        ILogger<FamilyController> logger,
        IWebHostEnvironment environment,
        IConfiguration configuration)
    {
        _mediator = mediator;
        _db = db;
        _current = current;
        _logger = logger;
        _environment = environment;
        _configuration = configuration;
    }

    /// <summary>Onboarding: create a new household. Requires auth but not existing family membership.</summary>
    [HttpPost]
    [Authorize]
    public async Task<ActionResult<FamilyDto>> Create([FromBody] CreateFamilyBody body, CancellationToken ct)
    {
        // Household creation precedes subscription signup. This endpoint only creates
        // the household shell; paid features remain locked until server verification.
        var dto = await _mediator.Send(new CreateFamilyCommand(
            body.Name,
            body.TimeZone,
            body.Currency,
            body.OwnerDisplayName ?? "Owner",
            body.OwnerEmail ?? "owner@familyos.local",
            body.OwnerFirstName,
            body.OwnerLastName), ct);
        return Ok(dto);
    }

    /// <summary>Owner-confirmed permanent removal of all household data; sign-in identities are retained.</summary>
    [HttpPost("reset")]
    [Authorize(Policy = FamilyAuthPolicies.OwnerOnly)]
    public async Task<IActionResult> Reset([FromBody] ResetFamilyBody body, CancellationToken ct)
    {
        // Production never exposes the reset; other environments follow Family:Reset:Enabled.
        if (!FamilyResetPolicy.IsEnabled(_environment.EnvironmentName, _configuration))
            return NotFound();

        if (!string.Equals(body.Confirmation, "RESET FAMILY", StringComparison.Ordinal))
            return BadRequest(new { detail = "Type RESET FAMILY exactly to confirm." });

        await _current.EnsureLoadedAsync(ct);
        if (!_current.FamilyId.HasValue || !_current.UserId.HasValue || _current.Role != FamilyRole.Owner)
            return Forbid();

        var familyId = _current.FamilyId.Value;
        var resetOperationId = Guid.NewGuid();
        _logger.LogWarning("Family reset {ResetOperationId} started. FamilyId={FamilyId}, OwnerUserId={UserId}", resetOperationId, familyId, _current.UserId);
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var users = await _db.Users.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ToListAsync(ct);
        foreach (var user in users) user.ClearFamilyAssociation();

        await _db.ChatMessages.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.TaskHistory.IgnoreQueryFilters().Where(x => _db.Tasks.IgnoreQueryFilters().Any(t => t.Id == x.TaskId && t.FamilyId == familyId)).ExecuteDeleteAsync(ct);
        await _db.TaskTimeSegments.IgnoreQueryFilters().Where(x => _db.Tasks.IgnoreQueryFilters().Any(t => t.Id == x.TaskId && t.FamilyId == familyId)).ExecuteDeleteAsync(ct);
        await _db.RequestHistory.IgnoreQueryFilters().Where(x => _db.Requests.IgnoreQueryFilters().Any(r => r.Id == x.RequestId && r.FamilyId == familyId)).ExecuteDeleteAsync(ct);
        await _db.RequestQuestions.IgnoreQueryFilters().Where(x => _db.Requests.IgnoreQueryFilters().Any(r => r.Id == x.RequestId && r.FamilyId == familyId)).ExecuteDeleteAsync(ct);
        await _db.ExecutionItems.IgnoreQueryFilters().Where(x => _db.ExecutionPlans.IgnoreQueryFilters().Any(p => p.Id == x.ExecutionPlanId && _db.Requests.IgnoreQueryFilters().Any(r => r.Id == p.RequestId && r.FamilyId == familyId))).ExecuteDeleteAsync(ct);

        await _db.MemberLocationViewerGrants.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.MemberPlacePresences.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.MemberLocationHistory.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.MemberLocations.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.CheckInRequests.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.SavedPlaces.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.FamilyInvites.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.DeclineReasons.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.TaskTimingRecords.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);

        // Finance data is household-owned and must be physically removed before
        // its parent records. Billing ownership/audit records are deliberately retained.
        await _db.Bills.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.EnvelopeLedgerEntries.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.Allowances.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.BudgetEnvelopes.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.PhysicalAccounts.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);

        // Remove meal-voting and normalized recipe children before their parents.
        await _db.MealNominationVotes.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.MealNominations.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.RecipeIngredients.IgnoreQueryFilters().Where(x =>
            _db.Recipes.IgnoreQueryFilters().Any(recipe => recipe.Id == x.RecipeId && recipe.FamilyId == familyId))
            .ExecuteDeleteAsync(ct);
        await _db.RecipeInstructionSteps.IgnoreQueryFilters().Where(x =>
            _db.Recipes.IgnoreQueryFilters().Any(recipe => recipe.Id == x.RecipeId && recipe.FamilyId == familyId))
            .ExecuteDeleteAsync(ct);
        await _db.RecipeTagLinks.IgnoreQueryFilters().Where(x =>
            _db.Recipes.IgnoreQueryFilters().Any(recipe => recipe.Id == x.RecipeId && recipe.FamilyId == familyId))
            .ExecuteDeleteAsync(ct);
        await _db.RecipeTags.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.IngredientCatalog.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.RecurrenceDefinitions.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.CalendarEvents.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.GoogleCalendarConnections.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.ChatChannels.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.RequestTypeDefinitions.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.PolicyOverrides.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.ExecutionPlans.IgnoreQueryFilters().Where(x => _db.Requests.IgnoreQueryFilters().Any(r => r.Id == x.RequestId && r.FamilyId == familyId)).ExecuteDeleteAsync(ct);
        await _db.Conditions.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.ApprovalPolicies.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.ProcurementItems.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.Products.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.Carts.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.Notifications.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.DeviceRegistrations.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        var mealEntryCount = await _db.MealEntries.IgnoreQueryFilters().CountAsync(x => x.FamilyId == familyId, ct);
        _logger.LogWarning("Family reset {ResetOperationId}: deleting {MealEntryCount} MealEntry rows for FamilyId={FamilyId}", resetOperationId, mealEntryCount, familyId);
        var deletedMealEntries = await _db.MealEntries.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        _logger.LogWarning("Family reset {ResetOperationId}: physically deleted {DeletedMealEntryCount} MealEntry rows", resetOperationId, deletedMealEntries);
        var mealPlanCount = await _db.MealPlans.IgnoreQueryFilters().CountAsync(x => x.FamilyId == familyId, ct);
        var deletedMealPlans = await _db.MealPlans.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        _logger.LogWarning("Family reset {ResetOperationId}: physically deleted {DeletedMealPlanCount}/{MealPlanCount} MealPlan rows", resetOperationId, deletedMealPlans, mealPlanCount);
        await _db.RecipeMemberPreferences.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.Recipes.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.Tasks.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.Requests.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);
        await _db.FamilyMembers.IgnoreQueryFilters().Where(x => x.FamilyId == familyId).ExecuteDeleteAsync(ct);

        // Keep the family row as the immutable ownership anchor for verified
        // Google Play purchase and entitlement records. Hard-deleting it would
        // violate their restrictive foreign keys and discard subscription history.
        var archivedFamily = await _db.Families.IgnoreQueryFilters()
            .SingleAsync(x => x.Id == familyId, ct);
        archivedFamily.SoftDelete();

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        _logger.LogWarning("Family reset {ResetOperationId} committed successfully for FamilyId={FamilyId}", resetOperationId, familyId);
        return NoContent();
    }

    [HttpPut]
    [Authorize(Policy = FamilyAuthPolicies.OwnerOnly)]
    public async Task<ActionResult<FamilyDto>> Update([FromBody] UpdateFamilyBody body, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        if (!_current.FamilyId.HasValue || _current.Role != FamilyRole.Owner)
            return Forbid();
        if (string.IsNullOrWhiteSpace(body.Name))
            return BadRequest(new { detail = "Household name is required." });

        var family = await _db.Families.FirstOrDefaultAsync(x => x.Id == _current.FamilyId.Value, ct);
        if (family is null)
            return NotFound();

        family.UpdateDetails(body.Name, body.TimeZone, body.Currency);
        if (body.StarValueInUsd.HasValue)
        {
            try { family.SetStarValueInUsd(body.StarValueInUsd.Value); }
            catch (ArgumentOutOfRangeException ex) { return BadRequest(new { detail = ex.Message }); }
        }
        await _db.SaveChangesAsync(ct);
        return Ok(await _mediator.Send(new GetMyFamilyQuery(), ct));
    }

    [HttpGet]
    [Authorize(Policy = FamilyAuthPolicies.FamilyMember)]
    public async Task<ActionResult<FamilyDto>> Get(CancellationToken ct)
        => Ok(await _mediator.Send(new GetMyFamilyQuery(), ct));

    [HttpGet("members")]
    [Authorize(Policy = FamilyAuthPolicies.FamilyMember)]
    public async Task<ActionResult<List<MemberDto>>> Members(CancellationToken ct)
        => Ok(await _mediator.Send(new GetMembersQuery(), ct));

    [HttpPost("members")]
    [Authorize(Policy = FamilyAuthPolicies.AdultOrOwner)]
    public async Task<ActionResult<MemberDto>> AddMember([FromBody] AddMemberBody body, CancellationToken ct)
    {
        var dto = await _mediator.Send(new AddFamilyMemberCommand(
            body.Email,
            body.DisplayName,
            body.Role,
            body.ExternalIdentityId,
            body.FirstName,
            body.LastName,
            body.DateOfBirth), ct);
        return Ok(dto);
    }


    [HttpPost("members/{id:guid}/change-role")]
    [Authorize(Policy = FamilyAuthPolicies.OwnerOnly)]
    public async Task<ActionResult<MemberDto>> ChangeRole(Guid id, [FromBody] ChangeRoleBody body, CancellationToken ct)
        => Ok(await _mediator.Send(new ChangeMemberRoleCommand(id, body.Role), ct));

    [HttpPost("members/{id:guid}/deactivate")]
    [Authorize(Policy = FamilyAuthPolicies.OwnerOnly)]
    public async Task<ActionResult<MemberDto>> Deactivate(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new DeactivateMemberCommand(id), ct));

    /// <summary>Self or Owner can update a member's display name.</summary>
    [HttpPut("members/{id:guid}/display-name")]
    [Authorize(Policy = FamilyAuthPolicies.FamilyMember)]
    public async Task<ActionResult<MemberDto>> UpdateDisplayName(Guid id, [FromBody] DisplayNameBody body, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.DisplayName))
            return BadRequest(new { detail = "Display name is required." });
        return Ok(await _mediator.Send(new UpdateMemberDisplayNameCommand(id, body.DisplayName.Trim()), ct));
    }

    [HttpGet("members/{id:guid}/date-of-birth")]
    [Authorize(Policy = FamilyAuthPolicies.AdultOrOwner)]
    public async Task<ActionResult<DateOfBirthResponse>> GetDateOfBirth(Guid id, CancellationToken ct)
    {
        var dateOfBirth = await _mediator.Send(new GetMemberDateOfBirthQuery(id), ct);
        return Ok(new DateOfBirthResponse(dateOfBirth.DateOfBirth, dateOfBirth.ShareBirthday, dateOfBirth.SuggestedRole?.ToString()));
    }

    [HttpPut("members/{id:guid}/date-of-birth")]
    [Authorize(Policy = FamilyAuthPolicies.AdultOrOwner)]
    public async Task<IActionResult> UpdateDateOfBirth(Guid id, [FromBody] DateOfBirthBody body, CancellationToken ct)
    {
        await _mediator.Send(new UpdateMemberDateOfBirthCommand(id, body.DateOfBirth, body.ShareBirthday), ct);
        return NoContent();
    }

    [HttpGet("decline-reasons")]
    [Authorize(Policy = FamilyAuthPolicies.FamilyMember)]
    public async Task<ActionResult<List<DeclineReasonDto>>> DeclineReasons(CancellationToken ct)
        => Ok(await _mediator.Send(new GetDeclineReasonsQuery(), ct));

    public record ResetFamilyBody(string Confirmation);
    public record UpdateFamilyBody(string Name, string? TimeZone, string? Currency, decimal? StarValueInUsd = null);

    public record CreateFamilyBody(
        string Name,
        string? TimeZone,
        string? Currency,
        string? OwnerDisplayName,
        string? OwnerEmail,
        string? OwnerFirstName,
        string? OwnerLastName);

    public record AddMemberBody(
        string Email,
        string DisplayName,
        FamilyRole Role,
        string? ExternalIdentityId,
        string? FirstName,
        string? LastName,
        DateOnly? DateOfBirth = null);

    public record ChangeRoleBody(FamilyRole Role);

    public record DisplayNameBody(string DisplayName);

    public record DateOfBirthBody(DateOnly? DateOfBirth, bool? ShareBirthday = null);

    public record DateOfBirthResponse(DateOnly? DateOfBirth, bool ShareBirthday, string? SuggestedRole);
}
