using FamilyOS.Api.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyOS.Api.Controllers;

/// <summary>
/// Cloud Pub/Sub push endpoint for Google Play Real-time Developer Notifications.
/// 2xx acknowledges the message; 5xx makes Pub/Sub redeliver with backoff.
/// </summary>
[ApiController]
[Route("api/billing/google-play/notifications")]
[Authorize(Policy = GooglePlayNotificationAuthentication.PolicyName)]
public sealed class GooglePlayNotificationsController : ControllerBase
{
    private readonly IGooglePlayNotificationProcessor _processor;

    public GooglePlayNotificationsController(IGooglePlayNotificationProcessor processor) => _processor = processor;

    [HttpPost]
    [RequestSizeLimit(GooglePlayNotificationParser.MaximumEnvelopeBytes)]
    public async Task<IActionResult> Receive(CancellationToken ct)
    {
        string envelope;
        using (var reader = new StreamReader(Request.Body))
            envelope = await reader.ReadToEndAsync(ct);

        if (!GooglePlayNotificationParser.TryParse(envelope, out var notification) || notification is null)
            return NoContent(); // Redelivery cannot repair a malformed message.

        var result = await _processor.ProcessAsync(notification, ct);
        return result.Outcome == GooglePlayNotificationOutcome.RetryLater
            ? StatusCode(StatusCodes.Status503ServiceUnavailable)
            : NoContent();
    }
}
