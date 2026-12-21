using System.Net;
using System.Net.Mail;
using System.Text;
using FamilyOS.Application.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FamilyOS.Infrastructure.Email;

/// <summary>
/// Amazon SES via SMTP (works without AWSSDK package) or ready for SES API later.
/// Configure Email:Ses:UseSmtp=true with SMTP credentials from the SES console.
/// Same SMTP endpoint can be given to Keycloak.
/// </summary>
public sealed class SesEmailSender : IEmailSender
{
    private readonly EmailOptions _options;
    private readonly ILogger<SesEmailSender> _logger;

    public SesEmailSender(IOptions<EmailOptions> options, ILogger<SesEmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        if (message.To is null || message.To.Count == 0)
            throw new ArgumentException("EmailMessage.To requires at least one recipient.", nameof(message));

        var ses = _options.Ses;
        if (string.IsNullOrWhiteSpace(ses.SmtpHost)
            || string.IsNullOrWhiteSpace(ses.SmtpUsername)
            || string.IsNullOrWhiteSpace(ses.SmtpPassword))
        {
            _logger.LogWarning(
                "SES SMTP settings are incomplete; email delivery is unavailable. " +
                "Set Email:Ses:SmtpHost/Username/Password or switch Provider to Resend.");
            throw new EmailDeliveryException(EmailDeliveryOutcome.NotConfigured, "SES email delivery is not configured.");
        }

        using var mail = new MailMessage
        {
            From = new MailAddress(_options.FromAddress, _options.FromName),
            Subject = message.Subject,
            Body = message.HtmlBody ?? message.TextBody ?? "",
            IsBodyHtml = !string.IsNullOrWhiteSpace(message.HtmlBody),
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8
        };

        foreach (var to in message.To)
            mail.To.Add(to);
        if (message.Cc is not null)
            foreach (var cc in message.Cc) mail.CC.Add(cc);
        if (message.Bcc is not null)
            foreach (var bcc in message.Bcc) mail.Bcc.Add(bcc);
        if (!string.IsNullOrWhiteSpace(message.ReplyTo))
            mail.ReplyToList.Add(message.ReplyTo);

        if (!string.IsNullOrWhiteSpace(message.HtmlBody) && !string.IsNullOrWhiteSpace(message.TextBody))
        {
            mail.Body = message.TextBody;
            mail.IsBodyHtml = false;
            var htmlView = AlternateView.CreateAlternateViewFromString(
                message.HtmlBody, Encoding.UTF8, "text/html");
            mail.AlternateViews.Add(htmlView);
        }

        using var client = new SmtpClient(ses.SmtpHost, ses.SmtpPort)
        {
            EnableSsl = true,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Credentials = new NetworkCredential(ses.SmtpUsername, ses.SmtpPassword)
        };

        try
        {
            ct.ThrowIfCancellationRequested();
            await client.SendMailAsync(mail);
            _logger.LogInformation(
                "SES SMTP accepted transactional email.");
        }
        catch (SmtpException ex)
        {
            var outcome = ClassifySmtp(ex.StatusCode, ex.Message);
            _logger.LogError(
                "SES SMTP did not accept transactional email: SMTP status {StatusCode}; outcome {Outcome}.",
                (int)ex.StatusCode, outcome);
            throw new EmailDeliveryException(outcome, $"SES did not accept the email ({outcome}).", ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not EmailDeliveryException)
        {
            _logger.LogError("SES SMTP transactional email request failed: {ErrorType}.", ex.GetType().Name);
            throw new EmailDeliveryException(EmailDeliveryOutcome.ProviderUnavailable, "SES could not be reached.", ex);
        }
    }

    /// <summary>
    /// Maps SES SMTP replies to a secret-safe outcome. SES reports throttling as
    /// 454 "Throttling failure" and credential problems as 535 authentication failures.
    /// </summary>
    public static EmailDeliveryOutcome ClassifySmtp(SmtpStatusCode status, string? message)
    {
        if (message?.Contains("Throttling", StringComparison.OrdinalIgnoreCase) == true
            || message?.Contains("rate exceeded", StringComparison.OrdinalIgnoreCase) == true)
            return EmailDeliveryOutcome.RateLimited;
        if ((int)status == 535 || status == SmtpStatusCode.ClientNotPermitted
            || message?.Contains("not verified", StringComparison.OrdinalIgnoreCase) == true)
            return EmailDeliveryOutcome.Unauthorized;
        return status switch
        {
            SmtpStatusCode.MailboxUnavailable or SmtpStatusCode.MailboxNameNotAllowed
                or SmtpStatusCode.TransactionFailed or SmtpStatusCode.ExceededStorageAllocation
                or SmtpStatusCode.UserNotLocalTryAlternatePath => EmailDeliveryOutcome.Rejected,
            _ => EmailDeliveryOutcome.ProviderUnavailable
        };
    }
}
