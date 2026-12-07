namespace FamilyOS.Application.Interfaces;

/// <summary>
/// Transactional email (invites, resets, notifications). Provider-agnostic.
/// Implementations: Resend (default free tier), Amazon SES, Null (dev).
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);

    Task SendAsync(
        string to,
        string subject,
        string htmlBody,
        string? textBody = null,
        CancellationToken ct = default) =>
        SendAsync(new EmailMessage
        {
            To = new[] { to },
            Subject = subject,
            HtmlBody = htmlBody,
            TextBody = textBody
        }, ct);
}

public sealed class EmailMessage
{
    /// <summary>Primary recipients (required, at least one).</summary>
    public required IReadOnlyList<string> To { get; init; }

    public IReadOnlyList<string>? Cc { get; init; }
    public IReadOnlyList<string>? Bcc { get; init; }

    public required string Subject { get; init; }

    /// <summary>HTML body. Prefer HTML for invites / product email.</summary>
    public string? HtmlBody { get; init; }

    /// <summary>Plain-text fallback.</summary>
    public string? TextBody { get; init; }

    /// <summary>Optional reply-to override.</summary>
    public string? ReplyTo { get; init; }

    /// <summary>Optional tags for provider analytics (e.g. invite, password-reset).</summary>
    public IReadOnlyDictionary<string, string>? Tags { get; init; }
}
