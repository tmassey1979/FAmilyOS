using FamilyOS.Application.Interfaces;
using FamilyOS.Infrastructure.Email;
using FamilyOS.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FamilyOS.Api.Controllers;

/// <summary>
/// Owner-only deployment verification for transactional email. Sends one controlled
/// message to the signed-in owner's own account address and reports whether the
/// configured provider accepted it. The response never contains the recipient address,
/// credentials or provider error bodies.
/// </summary>
[ApiController]
[Route("api/email-diagnostics")]
[Authorize(Policy = FamilyAuthPolicies.OwnerOnly)]
public sealed class EmailDiagnosticsController : ControllerBase
{
    private readonly IEmailSender _email;
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserService _current;
    private readonly IOptions<EmailOptions> _options;
    private readonly ILogger<EmailDiagnosticsController> _logger;

    public EmailDiagnosticsController(
        IEmailSender email,
        IFamilyOsDbContext db,
        ICurrentUserService current,
        IOptions<EmailOptions> options,
        ILogger<EmailDiagnosticsController> logger)
    {
        _email = email;
        _db = db;
        _current = current;
        _options = options;
        _logger = logger;
    }

    [HttpPost("test")]
    [EnableRateLimiting("email-diagnostics")]
    public async Task<ActionResult<EmailDiagnosticResult>> SendTest(CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        if (_current.UserId is not Guid userId)
            return Forbid();

        var recipient = await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.Email)
            .FirstOrDefaultAsync(ct);
        var provider = string.IsNullOrWhiteSpace(_options.Value.Provider) ? "unspecified" : _options.Value.Provider.Trim();
        if (string.IsNullOrWhiteSpace(recipient))
            return Ok(new EmailDiagnosticResult(provider, false, "no_account_email", DateTime.UtcNow));

        EmailDeliveryOutcome outcome;
        try
        {
            await _email.SendAsync(new EmailMessage
            {
                To = [recipient],
                Subject = "FamilyOS email delivery test",
                TextBody = "This is a FamilyOS delivery test requested by your household owner account. No action is needed.",
                HtmlBody = "<p>This is a FamilyOS delivery test requested by your household owner account.</p><p>No action is needed.</p>",
                Tags = new Dictionary<string, string> { ["category"] = "delivery-test" }
            }, ct);
            outcome = EmailDeliveryOutcome.Accepted;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            outcome = EmailDeliveryException.Classify(ex);
        }

        _logger.LogInformation(
            "Owner email delivery test for family {FamilyId}: provider {Provider}; outcome {Outcome}.",
            _current.FamilyId, provider, outcome);
        return Ok(new EmailDiagnosticResult(
            provider,
            outcome == EmailDeliveryOutcome.Accepted,
            ToCode(outcome),
            DateTime.UtcNow));
    }

    private static string ToCode(EmailDeliveryOutcome outcome) => outcome switch
    {
        EmailDeliveryOutcome.Accepted => "accepted",
        EmailDeliveryOutcome.NotConfigured => "not_configured",
        EmailDeliveryOutcome.Unauthorized => "provider_unauthorized",
        EmailDeliveryOutcome.Rejected => "rejected",
        EmailDeliveryOutcome.RateLimited => "rate_limited",
        _ => "provider_unavailable"
    };
}

public sealed record EmailDiagnosticResult(string Provider, bool Accepted, string Outcome, DateTime CheckedAtUtc);
