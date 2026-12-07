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
        var to = string.Join(", ", message.To);
        _logger.LogInformation(
            "NullEmailSender: to={To} subject={Subject} htmlLen={HtmlLen}",
            to, message.Subject, message.HtmlBody?.Length ?? 0);
        return Task.CompletedTask;
    }
}
