using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace FamilyOS.Api.Billing;

/// <summary>
/// Authenticates Google Play Real-time Developer Notifications delivered by a Cloud Pub/Sub
/// push subscription with an OIDC token. Google signs the token; FamilyOS checks the issuer,
/// the configured audience and the configured push service-account email. The endpoint is
/// disabled (every request rejected) until both settings are present.
/// </summary>
public static class GooglePlayNotificationAuthentication
{
    public const string SchemeName = "GooglePubSubPush";
    public const string PolicyName = "GooglePlayNotifications";
    public const string AudienceSetting = "Billing:GooglePlay:Notifications:Audience";
    public const string ServiceAccountEmailSetting = "Billing:GooglePlay:Notifications:ServiceAccountEmail";
    public const string GoogleAuthority = "https://accounts.google.com";

    public static readonly string[] GoogleIssuers = ["https://accounts.google.com", "accounts.google.com"];

    /// <summary>Unconfigured deployments use an audience no real token can carry.</summary>
    public const string DisabledAudience = "familyos:google-play-notifications:disabled";

    public static bool IsConfigured(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration[AudienceSetting])
        && !string.IsNullOrWhiteSpace(configuration[ServiceAccountEmailSetting]);

    public static void ConfigureJwtBearer(JwtBearerOptions options, IConfiguration configuration)
    {
        options.MapInboundClaims = false;
        options.Authority = GoogleAuthority;
        options.RequireHttpsMetadata = true;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuers = GoogleIssuers,
            ValidateAudience = true,
            ValidAudience = IsConfigured(configuration) ? configuration[AudienceSetting] : DisabledAudience,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true
        };
    }

    public static void ConfigurePolicy(AuthorizationPolicyBuilder policy, IConfiguration configuration)
    {
        policy.AddAuthenticationSchemes(SchemeName);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("email_verified", "true", "True");
        var email = configuration[ServiceAccountEmailSetting];
        if (string.IsNullOrWhiteSpace(email))
            policy.RequireAssertion(_ => false);
        else
            policy.RequireAssertion(context => context.User.HasClaim(claim =>
                claim.Type == "email" && string.Equals(claim.Value, email.Trim(), StringComparison.OrdinalIgnoreCase)));
    }
}
