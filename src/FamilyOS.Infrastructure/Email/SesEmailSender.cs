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
            throw new InvalidOperationException("SES email delivery is not configured.");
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
                "SES SMTP sent: to={To} subject={Subject}",
                string.Join(",", message.To), message.Subject);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "SES SMTP send failed: to={To}", string.Join(",", message.To));
            throw;
        }
    }
}
