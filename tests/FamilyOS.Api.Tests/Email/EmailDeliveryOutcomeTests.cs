using System.Net;
using System.Net.Mail;
using FamilyOS.Application.Interfaces;
using FamilyOS.Infrastructure.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FamilyOS.Api.Tests.Email;

public sealed class EmailDeliveryOutcomeTests
{
    private const string ApiKey = "re_secret_test_key";

    [Fact]
    public async Task Resend_without_api_key_reports_not_configured_and_sends_nothing()
    {
        var handler = new StubHandler(HttpStatusCode.OK);
        var sender = CreateResend(handler, apiKey: "");

        var ex = await Assert.ThrowsAsync<EmailDeliveryException>(() => sender.SendAsync(Message()));

        Assert.Equal(EmailDeliveryOutcome.NotConfigured, ex.Outcome);
        Assert.Equal(0, handler.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, EmailDeliveryOutcome.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, EmailDeliveryOutcome.Unauthorized)]
    [InlineData(HttpStatusCode.UnprocessableEntity, EmailDeliveryOutcome.Rejected)]
    [InlineData(HttpStatusCode.BadRequest, EmailDeliveryOutcome.Rejected)]
    [InlineData(HttpStatusCode.TooManyRequests, EmailDeliveryOutcome.RateLimited)]
    [InlineData(HttpStatusCode.InternalServerError, EmailDeliveryOutcome.ProviderUnavailable)]
    public async Task Resend_errors_are_classified_without_leaking_secrets_or_recipients(HttpStatusCode status, EmailDeliveryOutcome expected)
    {
        var logger = new CapturingLogger<ResendEmailSender>();
        var sender = CreateResend(new StubHandler(status, "{\"message\":\"owner@example.test is on the suppression list\"}"), logger: logger);

        var ex = await Assert.ThrowsAsync<EmailDeliveryException>(() => sender.SendAsync(Message()));

        Assert.Equal(expected, ex.Outcome);
        Assert.DoesNotContain(ApiKey, ex.Message);
        Assert.DoesNotContain("owner@example.test", ex.Message);
        Assert.All(logger.Messages, m =>
        {
            Assert.DoesNotContain(ApiKey, m);
            Assert.DoesNotContain("owner@example.test", m);
        });
    }

    [Fact]
    public async Task Resend_network_failure_is_provider_unavailable()
    {
        var sender = CreateResend(new StubHandler(new HttpRequestException("connection refused")));

        var ex = await Assert.ThrowsAsync<EmailDeliveryException>(() => sender.SendAsync(Message()));

        Assert.Equal(EmailDeliveryOutcome.ProviderUnavailable, ex.Outcome);
    }

    [Fact]
    public async Task Resend_accepts_success_and_sends_bearer_key()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "{\"id\":\"abc\"}");

        await CreateResend(handler).SendAsync(Message());

        Assert.Equal(1, handler.Calls);
        Assert.Equal($"Bearer {ApiKey}", handler.LastAuthorization);
    }

    [Fact]
    public async Task Ses_without_smtp_credentials_reports_not_configured()
    {
        var sender = new SesEmailSender(
            Options.Create(new EmailOptions { Provider = "Ses", Ses = new SesEmailOptions { SmtpHost = "email-smtp.us-east-1.amazonaws.com" } }),
            NullLogger<SesEmailSender>.Instance);

        var ex = await Assert.ThrowsAsync<EmailDeliveryException>(() => sender.SendAsync(Message()));

        Assert.Equal(EmailDeliveryOutcome.NotConfigured, ex.Outcome);
    }

    [Theory]
    [InlineData(SmtpStatusCode.ServiceNotAvailable, "454 Throttling failure: Maximum sending rate exceeded.", EmailDeliveryOutcome.RateLimited)]
    [InlineData((SmtpStatusCode)535, "Authentication Credentials Invalid", EmailDeliveryOutcome.Unauthorized)]
    [InlineData(SmtpStatusCode.TransactionFailed, "Message rejected: Email address is not verified.", EmailDeliveryOutcome.Unauthorized)]
    [InlineData(SmtpStatusCode.MailboxUnavailable, "Address on suppression list", EmailDeliveryOutcome.Rejected)]
    [InlineData(SmtpStatusCode.ServiceNotAvailable, "Service unavailable", EmailDeliveryOutcome.ProviderUnavailable)]
    public void Ses_smtp_replies_are_classified(SmtpStatusCode status, string message, EmailDeliveryOutcome expected)
        => Assert.Equal(expected, SesEmailSender.ClassifySmtp(status, message));

    private static EmailMessage Message() => new()
    {
        To = ["owner@example.test"],
        Subject = "Test",
        TextBody = "Body"
    };

    private static ResendEmailSender CreateResend(StubHandler handler, string apiKey = ApiKey, ILogger<ResendEmailSender>? logger = null)
        => new(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.resend.test/") },
            Options.Create(new EmailOptions { Provider = "Resend", Resend = new ResendEmailOptions { ApiKey = apiKey } }),
            logger ?? NullLogger<ResendEmailSender>.Instance);

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;
        private readonly Exception? _failure;

        public StubHandler(HttpStatusCode status, string body = "{}") { _status = status; _body = body; }
        public StubHandler(Exception failure) { _failure = failure; _body = ""; }

        public int Calls { get; private set; }
        public string? LastAuthorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            LastAuthorization = request.Headers.Authorization?.ToString();
            if (_failure is not null) return Task.FromException<HttpResponseMessage>(_failure);
            return Task.FromResult(new HttpResponseMessage(_status) { Content = new StringContent(_body) });
        }
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Add(formatter(state, exception) + (exception?.ToString() ?? string.Empty));
    }
}
