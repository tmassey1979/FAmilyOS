using FamilyOS.Application.Interfaces;
using FamilyOS.Application.Notifications;
using FamilyOS.Domain.Notifications;
using FamilyOS.Infrastructure.Identity;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Api.Controllers;

[ApiController]
[Route("api/notifications")]
[Authorize(Policy = FamilyAuthPolicies.FamilyMember)]
public class NotificationsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserService _currentUser;

    public NotificationsController(
        IMediator mediator,
        IFamilyOsDbContext db,
        ICurrentUserService currentUser)
    {
        _mediator = mediator;
        _db = db;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<ActionResult<List<NotificationDto>>> Mine([FromQuery] bool unreadOnly = false, CancellationToken ct = default)
        => Ok(await _mediator.Send(new GetMyNotificationsQuery(unreadOnly), ct));

    [HttpPost("{id:guid}/read")]
    public async Task<ActionResult<NotificationDto>> MarkRead(Guid id, CancellationToken ct)
        => Ok(await _mediator.Send(new MarkNotificationReadCommand(id), ct));

    [HttpPost("read-all")]
    public async Task<ActionResult<object>> MarkAllRead(CancellationToken ct)
    {
        var count = await _mediator.Send(new MarkAllNotificationsReadCommand(), ct);
        return Ok(new { marked = count });
    }

    [HttpPut("devices")]
    public async Task<IActionResult> RegisterDevice(
        [FromBody] RegisterNotificationDeviceRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Token) || request.Token.Length > 4096)
            return BadRequest(new { error = "A valid device token is required." });

        if (!string.Equals(request.Platform, "android", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(request.Platform, "ios", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Platform must be android or ios." });

        var (familyId, memberId, _) = await _currentUser.RequireFamilyAsync(ct);
        var token = request.Token.Trim();
        var registration = await _db.DeviceRegistrations
            .FirstOrDefaultAsync(device => device.Token == token, ct);

        if (registration is not null)
        {
            if (registration.MemberId == memberId && registration.FamilyId == familyId)
            {
                registration.Touch(request.Platform, request.DeviceName);
            }
            else
            {
                // A token can belong to only one member. Deactivate the previous
                // owner before assigning it to the currently authenticated member.
                registration.Deactivate();
                _db.DeviceRegistrations.Add(DeviceRegistration.Create(
                    familyId, memberId, token, request.Platform, request.DeviceName));
            }
        }
        else
        {
            _db.DeviceRegistrations.Add(DeviceRegistration.Create(
                familyId, memberId, token, request.Platform, request.DeviceName));
        }

        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("devices")]
    public async Task<IActionResult> UnregisterDevice([FromQuery] string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
            return BadRequest(new { error = "A device token is required." });

        var (familyId, memberId, _) = await _currentUser.RequireFamilyAsync(ct);
        var registration = await _db.DeviceRegistrations.FirstOrDefaultAsync(
            device => device.Token == token
                && device.MemberId == memberId
                && device.FamilyId == familyId
                && device.IsActive,
            ct);

        if (registration is null)
            return NoContent();

        registration.Deactivate();
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }
}

public sealed record RegisterNotificationDeviceRequest(
    string Token,
    string Platform,
    string? DeviceName = null);
