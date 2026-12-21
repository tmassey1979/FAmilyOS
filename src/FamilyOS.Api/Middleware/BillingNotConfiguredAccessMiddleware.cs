using Microsoft.Extensions.Configuration;
using FamilyOS.Api.Security;
using FamilyOS.Application.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace FamilyOS.Api.Middleware;

/// <summary>
/// Enforces the server-owned full-access FamilyOS membership in non-Development
/// environments. Identity bootstrap, household-shell creation and purchase
/// verification remain available so a new owner can complete onboarding.
/// </summary>
public sealed class BillingNotConfiguredAccessMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IHostEnvironment _environment;
    private readonly bool _subscriptionBypass;

    public BillingNotConfiguredAccessMiddleware(RequestDelegate next, IHostEnvironment environment, IConfiguration? configuration = null)
    {
        _next = next;
        _environment = environment;
        _subscriptionBypass = configuration is not null
            && HouseholdCreationBillingPolicy.IsSubscriptionBypassEnabled(configuration);
    }

    public async Task InvokeAsync(
        HttpContext context,
        ICurrentUserService currentUser,
        IFamilyOsDbContext db)
    {
        if (_subscriptionBypass
            || HouseholdCreationBillingPolicy.CanAccessPaidHouseholdWithoutVerifiedEntitlement(_environment.EnvironmentName))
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
        var isHouseholdCreation = HttpMethods.IsPost(context.Request.Method)
            && path.Equals("/api/family", StringComparison.OrdinalIgnoreCase);
        var isOwnerConfirmedFamilyReset = HttpMethods.IsPost(context.Request.Method)
            && path.Equals("/api/family/reset", StringComparison.OrdinalIgnoreCase);
        var isPurchaseVerification = HttpMethods.IsPost(context.Request.Method)
            && path.Equals("/api/billing/google-play/verify", StringComparison.OrdinalIgnoreCase);
        var isReferralRedemption = HttpMethods.IsPost(context.Request.Method)
            && path.Equals("/api/billing/referrals/redeem", StringComparison.OrdinalIgnoreCase);
        var isBillingCatalogRead = HttpMethods.IsGet(context.Request.Method)
            && path.Equals("/api/billing/google-play/catalog", StringComparison.OrdinalIgnoreCase);
        var isLegalAcceptance = (HttpMethods.IsPost(context.Request.Method)
                || HttpMethods.IsGet(context.Request.Method))
            && path.Equals("/api/legal/acceptance", StringComparison.OrdinalIgnoreCase);
        var isClientLogIngestion = HttpMethods.IsPost(context.Request.Method)
            && path.Equals("/api/client-logs", StringComparison.OrdinalIgnoreCase);
        // Google Play RTDN is server-to-server (Pub/Sub OIDC), not a household request.
        var isGooglePlayNotification = HttpMethods.IsPost(context.Request.Method)
            && path.Equals("/api/billing/google-play/notifications", StringComparison.OrdinalIgnoreCase);
        var isGoogleCalendarOAuthCallback = HttpMethods.IsGet(context.Request.Method)
            && path.Equals("/api/integrations/google/callback", StringComparison.OrdinalIgnoreCase);
        var isInvitePreview = HttpMethods.IsGet(context.Request.Method)
            && path.StartsWithSegments("/api/invites", out var inviteRemainder)
            && !string.IsNullOrWhiteSpace(inviteRemainder.Value)
            && !inviteRemainder.Value.Trim('/').Contains("/", StringComparison.Ordinal);
        var inviteAcceptanceCode = HttpMethods.IsPost(context.Request.Method)
            ? GetInviteAcceptanceCode(path)
            : null;
        var isInviteAcceptance = inviteAcceptanceCode is not null;

        // Invite acceptance happens before the invitee has household membership.
        // Validate the target household's FamilyOS membership here rather than requiring
        // the invitee's current user context to already contain a FamilyId.
        if (isInviteAcceptance)
        {
            if (context.User.Identity?.IsAuthenticated != true)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new { code = "authentication_required" }, context.RequestAborted);
                return;
            }

            var normalizedInviteCode = inviteAcceptanceCode!.Trim().ToUpperInvariant().Replace(" ", "");
            var invite = await db.FamilyInvites
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Code == normalizedInviteCode, context.RequestAborted);
            if (invite is not null && invite.IsOpen)
            {
                var inviteCheckNow = DateTime.UtcNow;
                var targetHouseholdHasCore = await db.FamilyEntitlements
                    .AsNoTracking()
                    .AnyAsync(x => x.FamilyId == invite.FamilyId
                        && x.EntitlementKey == "core"
                        && x.Status == "Active"
                        && (!x.ValidFromUtc.HasValue || x.ValidFromUtc <= inviteCheckNow)
                        && (!x.ValidUntilUtc.HasValue || x.ValidUntilUtc > inviteCheckNow), context.RequestAborted);

                if (!targetHouseholdHasCore)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsJsonAsync(new
                    {
                        code = "core_subscription_required",
                        detail = "This household needs an active, server-verified FamilyOS membership before new members can join."
                    }, context.RequestAborted);
                    return;
                }
            }

            await _next(context);
            return;
        }

        // These endpoints are required to create the household shell and complete
        // the purchase that unlocks it. Their own endpoint authorization remains active.
        if (isIdentityBootstrap || isHouseholdCreation || isOwnerConfirmedFamilyReset
            || isPurchaseVerification || isBillingCatalogRead || isReferralRedemption || isLegalAcceptance
            || isClientLogIngestion || isGoogleCalendarOAuthCallback || isInvitePreview
            || isGooglePlayNotification)
        {
            await _next(context);
            return;
        }

        if (!isApiRequest && !isRealtimeRequest && !isAvatarRequest)
        {
            await _next(context);
            return;
        }

        if (context.User.Identity?.IsAuthenticated != true)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { code = "authentication_required" }, context.RequestAborted);
            return;
        }

        await currentUser.EnsureLoadedAsync(context.RequestAborted);
        if (!currentUser.IsAuthenticated || !currentUser.FamilyId.HasValue)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { code = "household_membership_required" }, context.RequestAborted);
            return;
        }

        var now = DateTime.UtcNow;
        var hasCoreEntitlement = await db.FamilyEntitlements
            .AsNoTracking()
            .AnyAsync(x => x.FamilyId == currentUser.FamilyId.Value
                && x.EntitlementKey == "core"
                && x.Status == "Active"
                && (!x.ValidFromUtc.HasValue || x.ValidFromUtc <= now)
                && (!x.ValidUntilUtc.HasValue || x.ValidUntilUtc > now), context.RequestAborted);

        if (!hasCoreEntitlement)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new
            {
                code = "core_subscription_required",
                detail = "This household needs an active, server-verified Core subscription."
            }, context.RequestAborted);
            return;
        }

        var requiredModule = GetRequiredModuleEntitlement(path);
        if (requiredModule is not null)
        {
            var hasModuleEntitlement = await db.FamilyEntitlements
                .AsNoTracking()
                .AnyAsync(x => x.FamilyId == currentUser.FamilyId.Value
                    && x.EntitlementKey == requiredModule
                    && x.Status == "Active"
                    && (!x.ValidFromUtc.HasValue || x.ValidFromUtc <= now)
                    && (!x.ValidUntilUtc.HasValue || x.ValidUntilUtc > now), context.RequestAborted);

            if (!hasModuleEntitlement)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new
                {
                    code = $"{requiredModule}_subscription_required",
                    detail = $"This household needs an active, server-verified {requiredModule} entitlement."
                }, context.RequestAborted);
                return;
            }
        }

        await _next(context);
    }

    private static string? GetInviteAcceptanceCode(PathString path)
    {
        if (!path.StartsWithSegments("/api/invites", out var remainder))
            return null;

        var segments = remainder.Value?.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments is { Length: 2 }
            && string.Equals(segments[1], "accept", StringComparison.OrdinalIgnoreCase)
                ? segments[0]
                : null;
    }

    private static string? GetRequiredModuleEntitlement(PathString path)
    {
        if (path.StartsWithSegments("/api/finance", StringComparison.OrdinalIgnoreCase))
            return "finance";

        if (path.StartsWithSegments("/api/location", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/checkins", StringComparison.OrdinalIgnoreCase))
            return "location";

        return null;
    }
}
