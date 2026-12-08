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
            throw new InvalidOperationException("Resend email delivery is not configured.");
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

        try
        {
            using var res = await _http.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode)
            {
                var body = await res.Content.ReadAsStringAsync(ct);
                _logger.LogError(
                    "Resend send failed: status={Status} body={Body}",
                    (int)res.StatusCode, body);
                res.EnsureSuccessStatusCode();
            }
            else
            {
                _logger.LogInformation(
                    "Resend sent: to={To} subject={Subject}",
                    string.Join(",", message.To), message.Subject);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Resend send exception: to={To}", string.Join(",", message.To));
            throw;
        }
    }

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
