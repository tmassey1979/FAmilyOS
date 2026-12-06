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
    private readonly IPushNotificationSender _pushSender;

    public NotificationsController(
        IMediator mediator,
        IFamilyOsDbContext db,
        ICurrentUserService currentUser,
        IPushNotificationSender pushSender)
    {
        _mediator = mediator;
        _db = db;
        _currentUser = currentUser;
        _pushSender = pushSender;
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

    [HttpPost("test")]
    public async Task<IActionResult> SendTestNotification(CancellationToken ct)
    {
        if (!_pushSender.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "Push notifications are not configured on this server." });

        var (familyId, memberId, _) = await _currentUser.RequireFamilyAsync(ct);
        var hasActiveDevice = await _db.DeviceRegistrations.AnyAsync(
            device => device.FamilyId == familyId && device.MemberId == memberId && device.IsActive,
            ct);
        if (!hasActiveDevice)
            return Conflict(new { error = "This account has no registered notification device. Open FamilyOS on your phone and allow notifications first." });

        await _pushSender.SendToMemberAsync(
            memberId,
            "FamilyOS test notification",
            "Your FamilyOS push notifications are working.",
            new Dictionary<string, string> { ["type"] = "notification_test" },
            ct);

        return Ok(new { sent = true });
    }

    [HttpPut("devices")]
    public async Task<IActionResult> RegisterDevice(
        [FromBody] RegisterNotificationDeviceRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Token) || request.Token.Length > 512)
            return BadRequest(new { error = "A valid device token is required." });

        if (request.DeviceName?.Length > 120)
            return BadRequest(new { error = "Device name must be 120 characters or fewer." });

        if (!string.Equals(request.Platform, "android", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(request.Platform, "ios", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Platform must be android or ios." });

        var (familyId, memberId, _) = await _currentUser.RequireFamilyAsync(ct);
        var token = request.Token.Trim();
        var registration = await _db.DeviceRegistrations
            .FirstOrDefaultAsync(device => device.Token == token, ct);

        if (registration is not null)
        {
            if (registration.MemberId != memberId || registration.FamilyId != familyId)
                return Conflict(new { error = "This device token is already registered to another family member." });

            registration.Touch(request.Platform, request.DeviceName);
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
