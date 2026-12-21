namespace FamilyOS.Application.Interfaces;

/// <summary>Secret-safe classification of a transactional email send attempt.</summary>
public enum EmailDeliveryOutcome
{
    Accepted,
    /// <summary>The provider or its credentials are not configured.</summary>
    NotConfigured,
    /// <summary>The provider rejected the credentials or sender (for example an unverified domain).</summary>
    Unauthorized,
    /// <summary>The provider refused this message or recipient (validation, suppression, bounce list).</summary>
    Rejected,
    /// <summary>The provider throttled the request; retry later.</summary>
    RateLimited,
    /// <summary>The provider could not be reached or failed transiently.</summary>
    ProviderUnavailable
}

/// <summary>
/// Raised by <see cref="IEmailSender"/> implementations when a message was not accepted.
/// The message never contains credentials, recipients or message content.
/// </summary>
public sealed class EmailDeliveryException : InvalidOperationException
{
    public EmailDeliveryException(EmailDeliveryOutcome outcome, string message, Exception? inner = null)
        : base(message, inner)
    {
        Outcome = outcome;
    }

    public EmailDeliveryOutcome Outcome { get; }

    public static EmailDeliveryOutcome Classify(Exception exception) => exception switch
    {
        EmailDeliveryException delivery => delivery.Outcome,
        _ => EmailDeliveryOutcome.ProviderUnavailable
    };
}
