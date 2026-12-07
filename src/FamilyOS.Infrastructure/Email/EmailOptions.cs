namespace FamilyOS.Infrastructure.Email;

/// <summary>
/// Email:Provider = Resend | Ses | Null
/// </summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>Resend | Ses | Null. Default Resend for free-tier start.</summary>
    public string Provider { get; set; } = "Resend";

    /// <summary>Default From address (must be verified on the provider).</summary>
    public string FromAddress { get; set; } = "noreply@familyos.app";

    public string FromName { get; set; } = "FamilyOS";

    public ResendEmailOptions Resend { get; set; } = new();
    public SesEmailOptions Ses { get; set; } = new();
}

public sealed class ResendEmailOptions
{
    /// <summary>Resend API key (re_...).</summary>
    public string ApiKey { get; set; } = "";

    /// <summary>API base. Default https://api.resend.com</summary>
    public string BaseUrl { get; set; } = "https://api.resend.com";
}

public sealed class SesEmailOptions
{
    /// <summary>AWS region, e.g. us-east-1.</summary>
    public string Region { get; set; } = "us-east-1";

    /// <summary>
    /// Optional. If empty, uses default AWS credential chain
    /// (env, instance profile, shared credentials).
    /// </summary>
    public string? AccessKeyId { get; set; }

    public string? SecretAccessKey { get; set; }

    /// <summary>
    /// When true, use SES SMTP instead of the HTTP API
    /// (useful for local tools / Keycloak parity testing).
    /// </summary>
    public bool UseSmtp { get; set; }

    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 587;
    public string? SmtpUsername { get; set; }
    public string? SmtpPassword { get; set; }
}
