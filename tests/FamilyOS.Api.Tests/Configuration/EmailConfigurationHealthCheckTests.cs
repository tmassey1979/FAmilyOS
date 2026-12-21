using FamilyOS.Infrastructure.Email;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace FamilyOS.Api.Tests.Configuration;

public sealed class EmailConfigurationHealthCheckTests
{
    [Fact]
    public async Task Resend_without_api_key_is_degraded_without_exposing_secrets()
    {
        var check = Create(new EmailOptions
        {
            Provider = "Resend",
            FromAddress = "noreply@familyos.app"
        });

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("Resend API credentials are missing", result.Description);
        Assert.DoesNotContain("apiKey", result.Data.Keys);
    }

    [Fact]
    public async Task Resend_with_sender_and_api_key_is_healthy()
    {
        var check = Create(new EmailOptions
        {
            Provider = "Resend",
            FromAddress = "noreply@familyos.app",
            Resend = new ResendEmailOptions { ApiKey = "configured-test-key" }
        });

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task Null_provider_is_degraded_to_make_disabled_delivery_visible()
    {
        var check = Create(new EmailOptions
        {
            Provider = "Null",
            FromAddress = "noreply@familyos.app"
        });

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("explicitly disabled", result.Description);
    }

    [Fact]
    public async Task Ses_smtp_requires_independent_smtp_credentials()
    {
        var check = Create(new EmailOptions
        {
            Provider = "Ses",
            FromAddress = "noreply@familyos.app",
            Ses = new SesEmailOptions { UseSmtp = true, Region = "us-east-1" }
        });

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("SES SMTP connection settings are incomplete", result.Description);
    }

    [Fact]
    public async Task Ses_with_access_keys_but_no_smtp_credentials_is_degraded()
    {
        var check = Create(new EmailOptions
        {
            Provider = "Ses",
            FromAddress = "noreply@familyos.app",
            Ses = new SesEmailOptions { Region = "us-east-1", AccessKeyId = "AKIA_TEST", SecretAccessKey = "secret" }
        });

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("SES SMTP connection settings are incomplete", result.Description);
        Assert.DoesNotContain("secret", result.Description);
    }

    [Fact]
    public async Task Ses_with_smtp_credentials_is_healthy()
    {
        var check = Create(new EmailOptions
        {
            Provider = "Ses",
            FromAddress = "noreply@familyos.app",
            Ses = new SesEmailOptions
            {
                Region = "us-east-1",
                SmtpHost = "email-smtp.us-east-1.amazonaws.com",
                SmtpUsername = "smtp-user",
                SmtpPassword = "smtp-pass"
            }
        });

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task Invalid_sender_address_is_degraded()
    {
        var check = Create(new EmailOptions
        {
            Provider = "Resend",
            FromAddress = "not-an-email",
            Resend = new ResendEmailOptions { ApiKey = "configured-test-key" }
        });

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("valid sender address", result.Description);
    }

    private static global::EmailConfigurationHealthCheck Create(EmailOptions options) =>
        new(Options.Create(options));
}
