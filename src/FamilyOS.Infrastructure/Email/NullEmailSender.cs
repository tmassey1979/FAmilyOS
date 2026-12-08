using FamilyOS.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace FamilyOS.Infrastructure.Email;

/// <summary>Dev / CI no-op. Logs the message instead of sending.</summary>
public sealed class NullEmailSender : IEmailSender
{
    private readonly ILogger<NullEmailSender> _logger;

    public NullEmailSender(ILogger<NullEmailSender> logger) => _logger = logger;

    public Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        _logger.LogWarning(
            "Email delivery is disabled; message was not sent (subject={Subject}).",
            message.Subject);
        throw new InvalidOperationException("Email delivery is not configured.");
    }
}
