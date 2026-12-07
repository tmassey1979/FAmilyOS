using FamilyOS.Api.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace FamilyOS.Api.Middleware;

/// <summary>
/// Temporary release gate while verified Google Play entitlements are not yet
/// implemented. In non-Development environments, authenticated identity bootstrap
/// and household-shell creation remain available; paid household APIs, realtime and
/// avatars fail closed without a verified Core entitlement.
/// </summary>
public sealed class BillingNotConfiguredAccessMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IHostEnvironment _environment;

    public BillingNotConfiguredAccessMiddleware(RequestDelegate next, IHostEnvironment environment)
    {
        _next = next;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (HouseholdCreationBillingPolicy.CanAccessPaidHouseholdWithoutVerifiedEntitlement(_environment.EnvironmentName))
        {
            await _next(context);
            return;
        }

        var path = context.Request.Path;
        var isApiRequest = path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase);
        var isRealtimeRequest = path.StartsWithSegments("/hubs", StringComparison.OrdinalIgnoreCase);
        var isAvatarRequest = path.StartsWithSegments("/avatars", StringComparison.OrdinalIgnoreCase);
        var isIdentityBootstrap = HttpMethods.IsGet(context.Request.Method)
            && path.Equals("/api/me", StringComparison.OrdinalIgnoreCase);
        // Onboarding creates the household shell first. The endpoint itself requires
        // authentication; every paid household feature remains gated until billing verifies.
        var isHouseholdCreation = HttpMethods.IsPost(context.Request.Method)
            && path.Equals("/api/family", StringComparison.OrdinalIgnoreCase);
        // The authenticated owner-only verifier is the single billing operation
        // allowed through the temporary gate; all household data remains blocked.
        var isPurchaseVerification = HttpMethods.IsPost(context.Request.Method)
            && path.Equals("/api/billing/google-play/verify", StringComparison.OrdinalIgnoreCase);

        if ((isApiRequest && !isIdentityBootstrap && !isHouseholdCreation && !isPurchaseVerification) || isRealtimeRequest || isAvatarRequest)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new
            {
                code = "billing_not_configured",
                detail = "FamilyOS household access is temporarily unavailable until verified Google Play billing is configured."
            }, context.RequestAborted);
            return;
        }

        await _next(context);
    }
}
