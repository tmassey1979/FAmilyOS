using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using FamilyOS.Application.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FamilyOS.Infrastructure.Email;

/// <summary>
/// Resend HTTP API (https://resend.com/docs/api-reference/emails/send-email).
/// Free tier: 3,000 emails/month, 100/day — good launch provider.
/// </summary>
public sealed class ResendEmailSender : IEmailSender
{
    private readonly HttpClient _http;
    private readonly EmailOptions _options;
    private readonly ILogger<ResendEmailSender> _logger;

    public ResendEmailSender(
        HttpClient http,
        IOptions<EmailOptions> options,
        ILogger<ResendEmailSender> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        if (message.To is null || message.To.Count == 0)
            throw new ArgumentException("EmailMessage.To requires at least one recipient.", nameof(message));

        if (string.IsNullOrWhiteSpace(_options.Resend.ApiKey))
        {
            _logger.LogWarning("Resend API key is missing; email delivery is unavailable.");
            throw new EmailDeliveryException(EmailDeliveryOutcome.NotConfigured, "Resend email delivery is not configured.");
        }

        var from = $"{_options.FromName} <{_options.FromAddress}>";
        var payload = new ResendSendRequest
        {
            From = from,
            To = message.To.ToList(),
            Cc = message.Cc?.ToList(),
            Bcc = message.Bcc?.ToList(),
            Subject = message.Subject,
            Html = message.HtmlBody,
            Text = message.TextBody,
            ReplyTo = message.ReplyTo is null ? null : new List<string> { message.ReplyTo },
            Tags = message.Tags?
                .Select(kv => new ResendTag { Name = kv.Key, Value = kv.Value })
                .ToList()
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, "emails");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.Resend.ApiKey);
        req.Content = JsonContent.Create(payload);

        HttpResponseMessage res;
        try
        {
            res = await _http.SendAsync(req, ct);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError("Resend transactional email request failed: {ErrorType}.", ex.GetType().Name);
            throw new EmailDeliveryException(EmailDeliveryOutcome.ProviderUnavailable, "Resend could not be reached.", ex);
        }

        using (res)
        {
            var outcome = ClassifyStatus(res.StatusCode);
            if (outcome == EmailDeliveryOutcome.Accepted)
            {
                _logger.LogInformation(
                    "Resend accepted transactional email (HTTP status {StatusCode}).",
                    (int)res.StatusCode);
                return;
            }

            // Log only the status and outcome: provider error bodies can echo recipients.
            _logger.LogError(
                "Resend did not accept transactional email: HTTP status {StatusCode}; outcome {Outcome}.",
                (int)res.StatusCode, outcome);
            throw new EmailDeliveryException(outcome, $"Resend did not accept the email ({outcome}).");
        }
    }

    /// <summary>Maps Resend API status codes to a secret-safe delivery outcome.</summary>
    public static EmailDeliveryOutcome ClassifyStatus(System.Net.HttpStatusCode status) => (int)status switch
    {
        >= 200 and < 300 => EmailDeliveryOutcome.Accepted,
        401 or 403 => EmailDeliveryOutcome.Unauthorized,
        429 => EmailDeliveryOutcome.RateLimited,
        >= 400 and < 500 => EmailDeliveryOutcome.Rejected,
        _ => EmailDeliveryOutcome.ProviderUnavailable
    };

    private sealed class ResendSendRequest
    {
        [JsonPropertyName("from")] public string From { get; set; } = "";
        [JsonPropertyName("to")] public List<string> To { get; set; } = new();
        [JsonPropertyName("cc")] public List<string>? Cc { get; set; }
        [JsonPropertyName("bcc")] public List<string>? Bcc { get; set; }
        [JsonPropertyName("subject")] public string Subject { get; set; } = "";
        [JsonPropertyName("html")] public string? Html { get; set; }
        [JsonPropertyName("text")] public string? Text { get; set; }
        [JsonPropertyName("reply_to")] public List<string>? ReplyTo { get; set; }
        [JsonPropertyName("tags")] public List<ResendTag>? Tags { get; set; }
    }

    private sealed class ResendTag
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("value")] public string Value { get; set; } = "";
    }
}
