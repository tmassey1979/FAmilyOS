using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;

namespace FamilyOS.Api.Security;

/// <summary>
/// Applies a per-user limit to authenticated requests and a per-IP limit to
/// unauthenticated requests. Operational probes are excluded from user traffic quotas.
/// </summary>
public static class ApiRateLimitPolicy
{
    public const int AuthenticatedRequestsPerWindow = 120;
    public const int AnonymousRequestsPerWindow = 60;
    public const int ClientLogRequestsPerWindow = 10;
    public const int EmailDiagnosticsPerHour = 3;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static void Configure(RateLimiterOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.AddPolicy("account-registration", context =>
        {
            var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            return RateLimitPartition.GetFixedWindowLimiter($"account-registration:{ip}", _ =>
                new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 5,
                    Window = TimeSpan.FromHours(1),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
        });

        options.AddPolicy("client-logs", context =>
        {
            var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            return RateLimitPartition.GetFixedWindowLimiter($"client-logs:{ip}", _ =>
                new FixedWindowRateLimiterOptions
                {
                    PermitLimit = ClientLogRequestsPerWindow,
                    Window = Window,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
        });

        // Each owner delivery test sends a real email; keep it rare.
        options.AddPolicy("email-diagnostics", context =>
        {
            var subject = context.User.FindFirst("sub")?.Value
                ?? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? context.Connection.RemoteIpAddress?.ToString()
                ?? "unknown";
            return RateLimitPartition.GetFixedWindowLimiter($"email-diagnostics:{subject}", _ =>
                new FixedWindowRateLimiterOptions
                {
                    PermitLimit = EmailDiagnosticsPerHour,
                    Window = TimeSpan.FromHours(1),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
        });

        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        {
            if (IsOperationalProbe(context.Request.Path))
                return RateLimitPartition.GetNoLimiter("operational-probe");

            var authenticated = context.User.Identity?.IsAuthenticated == true;
            var subject = context.User.FindFirst("sub")?.Value
                ?? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var hasAuthenticatedSubject = authenticated && !string.IsNullOrWhiteSpace(subject);
            var partitionKey = hasAuthenticatedSubject
                ? $"user:{subject}"
                : $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
            var permitLimit = hasAuthenticatedSubject
                ? AuthenticatedRequestsPerWindow
                : AnonymousRequestsPerWindow;

            return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ =>
                new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = Window,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
        });
    }

    private static bool IsOperationalProbe(PathString path)
        => path.StartsWithSegments("/health")
            || string.Equals(path.Value, "/metrics", StringComparison.OrdinalIgnoreCase);
}
