using FamilyOS.Infrastructure.Persistence;
using FamilyOS.Infrastructure.Email;
using FamilyOS.Infrastructure.Notifications;
using System.Net.Mail;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

internal record UpdateQuietHoursBody(bool Enabled, int? StartMinutes, int? EndMinutes);
internal record RegisterDeviceBody(string Token, string Platform, string? DeviceName);

internal sealed class KeycloakSigningKeysHealthCheck : IHealthCheck
{
    private readonly IOptionsMonitor<JwtBearerOptions> _jwtOptions;
    private readonly string _expectedIssuer;
    private readonly ILogger<KeycloakSigningKeysHealthCheck> _logger;

    public KeycloakSigningKeysHealthCheck(
        IOptionsMonitor<JwtBearerOptions> jwtOptions,
        IConfiguration configuration,
        ILogger<KeycloakSigningKeysHealthCheck> logger)
    {
        _jwtOptions = jwtOptions;
        _expectedIssuer = configuration["Keycloak:Authority"]
            ?? "http://localhost:8080/realms/familyos";
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var manager = _jwtOptions.Get(JwtBearerDefaults.AuthenticationScheme).ConfigurationManager;
            if (manager is null)
                return HealthCheckResult.Unhealthy("OIDC configuration manager is not initialized");

            var metadata = await manager.GetConfigurationAsync(cancellationToken);
            var signingKeyCount = metadata.SigningKeys?.Count() ?? 0;

            if (!string.Equals(metadata.Issuer, _expectedIssuer, StringComparison.Ordinal))
            {
                _logger.LogError(
                    "OIDC issuer mismatch. ExpectedIssuer={ExpectedIssuer} MetadataIssuer={MetadataIssuer} SigningKeyCount={SigningKeyCount}",
                    _expectedIssuer, metadata.Issuer, signingKeyCount);
                return HealthCheckResult.Unhealthy(
                    "OIDC metadata issuer does not match the configured authority",
                    data: new Dictionary<string, object>
                    {
                        ["expectedIssuer"] = _expectedIssuer,
                        ["metadataIssuer"] = metadata.Issuer ?? string.Empty,
                        ["signingKeyCount"] = signingKeyCount
                    });
            }

            if (signingKeyCount == 0)
            {
                _logger.LogError(
                    "OIDC metadata loaded but contains no signing keys. Issuer={Issuer}",
                    metadata.Issuer);
                return HealthCheckResult.Unhealthy(
                    "OIDC metadata contains no signing keys",
                    data: new Dictionary<string, object>
                    {
                        ["issuer"] = metadata.Issuer,
                        ["signingKeyCount"] = signingKeyCount
                    });
            }

            _logger.LogDebug(
                "OIDC signing keys are ready. Issuer={Issuer} SigningKeyCount={SigningKeyCount}",
                metadata.Issuer, signingKeyCount);
            return HealthCheckResult.Healthy(
                "OIDC discovery and signing keys are available",
                data: new Dictionary<string, object>
                {
                    ["issuer"] = metadata.Issuer,
                    ["signingKeyCount"] = signingKeyCount
                });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Unable to load OIDC discovery metadata or signing keys. ExpectedIssuer={ExpectedIssuer}",
                _expectedIssuer);
            return HealthCheckResult.Unhealthy(
                "Unable to retrieve OIDC discovery metadata or signing keys", ex);
        }
    }
}

internal sealed class PostgresHealthCheck : IHealthCheck
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PostgresHealthCheck(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
            var canConnect = await db.Database.CanConnectAsync(cancellationToken);
            return canConnect
                ? HealthCheckResult.Healthy("Postgres reachable")
                : HealthCheckResult.Unhealthy("Postgres not reachable");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Postgres check failed", ex);
        }
    }
}


public sealed class EmailConfigurationHealthCheck : IHealthCheck
{
    private readonly IOptions<EmailOptions> _options;

    public EmailConfigurationHealthCheck(IOptions<EmailOptions> options) => _options = options;

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var options = _options.Value;
        var provider = options.Provider?.Trim();
        var issues = new List<string>();

        if (string.IsNullOrWhiteSpace(options.FromAddress)
            || !MailAddress.TryCreate(options.FromAddress, out _))
        {
            issues.Add("A valid sender address is not configured");
        }

        if (string.Equals(provider, "Resend", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(options.Resend.ApiKey))
                issues.Add("Resend API credentials are missing");
        }
        else if (string.Equals(provider, "Ses", StringComparison.OrdinalIgnoreCase)
                 || string.Equals(provider, "SES", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(options.Ses.Region))
                issues.Add("The SES region is not configured");

            if (options.Ses.UseSmtp
                && (string.IsNullOrWhiteSpace(options.Ses.SmtpHost)
                    || string.IsNullOrWhiteSpace(options.Ses.SmtpUsername)
                    || string.IsNullOrWhiteSpace(options.Ses.SmtpPassword)))
            {
                issues.Add("SES SMTP connection settings are incomplete");
            }

            if (!options.Ses.UseSmtp
                && (string.IsNullOrWhiteSpace(options.Ses.AccessKeyId)
                    != string.IsNullOrWhiteSpace(options.Ses.SecretAccessKey)))
            {
                issues.Add("SES access key configuration is incomplete");
            }
        }
        else if (!string.Equals(provider, "Null", StringComparison.OrdinalIgnoreCase)
                 && !string.Equals(provider, "None", StringComparison.OrdinalIgnoreCase))
        {
            issues.Add("The configured email provider is not supported");
        }
        else
        {
            issues.Add("Transactional email delivery is explicitly disabled");
        }

        var data = new Dictionary<string, object>
        {
            ["provider"] = string.IsNullOrWhiteSpace(provider) ? "unspecified" : provider,
            ["configured"] = issues.Count == 0
        };

        return Task.FromResult(issues.Count == 0
            ? HealthCheckResult.Healthy("Transactional email configuration is present", data)
            : HealthCheckResult.Degraded(
                string.Join("; ", issues),
                data: data));
    }
}


/// <summary>
/// Reports whether native push can be delivered. Without a Firebase service account the
/// API uses the unavailable sender, so push silently never arrives; surface that as Degraded.
/// Never includes credential material.
/// </summary>
public sealed class PushConfigurationHealthCheck : IHealthCheck
{
    private readonly IConfiguration _configuration;

    public PushConfigurationHealthCheck(IConfiguration configuration) => _configuration = configuration;

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        FirebasePushOptions? options;
        try
        {
            options = FirebasePushOptions.FromConfiguration(_configuration);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Text.Json.JsonException)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy(
                "Firebase service-account configuration is malformed",
                data: new Dictionary<string, object> { ["provider"] = "firebase", ["configured"] = false }));
        }

        if (options is null)
        {
            return Task.FromResult(HealthCheckResult.Degraded(
                "Native push is unavailable: Firebase service-account credentials are not configured",
                data: new Dictionary<string, object> { ["provider"] = "none", ["configured"] = false }));
        }

        return Task.FromResult(HealthCheckResult.Healthy(
            "Firebase Cloud Messaging is configured",
            new Dictionary<string, object> { ["provider"] = "firebase", ["projectId"] = options.ProjectId, ["configured"] = true }));
    }
}
