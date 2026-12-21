using Microsoft.Extensions.Configuration;
using System.Security.Claims;
using FamilyOS.Api.Middleware;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Billing;
using FamilyOS.Domain.Family;
using FamilyOS.Domain.Common;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace FamilyOS.Api.Tests.Security;

public sealed class BillingNotConfiguredAccessMiddlewareTests
{
    private static readonly Guid HouseholdId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [Theory]
    [InlineData("Staging", "/api/tasks", "GET")]
    [InlineData("Testing", "/hubs/chat", "GET")]
    [InlineData("Production", "/avatars/profile.png", "GET")]
    [InlineData("Production", "/api/me", "POST")]
    public async Task Paid_access_without_active_core_entitlement_is_denied(
        string environmentName,
        string path,
        string method)
    {
        var (context, nextCalled) = await InvokeAsync(environmentName, path, method);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        var body = await reader.ReadToEndAsync();
        Assert.Contains("core_subscription_required", body);
    }

    [Theory]
    [InlineData("GET", "/api/family")]
    [InlineData("PUT", "/api/family")]
    [InlineData("DELETE", "/api/family")]
    [InlineData("POST", "/api/family/members")]
    [InlineData("POST", "/api/me")]
    [InlineData("GET", "/api/me/devices")]
    [InlineData("GET", "/api/me/quiet-hours")]
    [InlineData("POST", "/api/family/")]
    [InlineData("GET", "/api/billing/google-play/verify")]
    [InlineData("POST", "/api/billing/google-play/verify/")]
    public async Task Only_exact_bootstrap_routes_bypass_the_entitlement_gate(
        string method,
        string path)
    {
        var (context, nextCalled) = await InvokeAsync("Production", path, method);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/me")]
    [InlineData("POST", "/api/family")]
    [InlineData("POST", "/api/family/reset")]
    [InlineData("POST", "/api/billing/google-play/verify")]
    [InlineData("POST", "/api/billing/referrals/redeem")]
    [InlineData("GET", "/api/billing/google-play/catalog")]
    [InlineData("POST", "/api/legal/acceptance")]
    [InlineData("GET", "/api/legal/acceptance")]
    public async Task Explicit_nonpaid_household_lifecycle_endpoints_remain_available(
        string method,
        string path)
    {
        var (context, nextCalled) = await InvokeAsync("Production", path, method);

        Assert.True(nextCalled);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/invites/invite-code")]
    [InlineData("POST", "/api/client-logs")]
    [InlineData("GET", "/api/integrations/google/callback")]
    public async Task Explicit_public_endpoints_remain_available_without_a_subscription(
        string method,
        string path)
    {
        var (context, nextCalled) = await InvokeAsync(
            "Production", path, method, isAuthenticated: false);

        Assert.True(nextCalled);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task Active_current_core_entitlement_allows_household_access()
    {
        var entitlement = new FamilyEntitlement
        {
            FamilyId = HouseholdId,
            EntitlementKey = "core",
            Status = "Active",
            ValidFromUtc = DateTime.UtcNow.AddDays(-1),
            ValidUntilUtc = DateTime.UtcNow.AddDays(1)
        };

        var (_, nextCalled) = await InvokeAsync(
            "Production", "/api/tasks", "GET", entitlements: [entitlement]);

        Assert.True(nextCalled);
    }

    [Fact]
    public async Task Invitee_without_membership_can_accept_invite_to_paid_household()
    {
        var invite = FamilyInvite.Create(
            HouseholdId,
            Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"),
            FamilyRole.Teen);

        var (_, nextCalled) = await InvokeAsync(
            "Production",
            $"/api/invites/{invite.Code}/accept",
            "POST",
            entitlements: [ActiveEntitlement("core")],
            hasHousehold: false,
            invite: invite);

        Assert.True(nextCalled);
    }

    [Fact]
    public async Task Invitee_cannot_join_household_without_active_core_entitlement()
    {
        var invite = FamilyInvite.Create(
            HouseholdId,
            Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"),
            FamilyRole.Teen);

        var (context, nextCalled) = await InvokeAsync(
            "Production",
            $"/api/invites/{invite.Code}/accept",
            "POST",
            hasHousehold: false,
            invite: invite);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        Assert.Contains("core_subscription_required", await reader.ReadToEndAsync());
    }

    [Fact]
    public async Task Unknown_invite_code_reaches_handler_for_normal_not_found_response()
    {
        var (_, nextCalled) = await InvokeAsync(
            "Production",
            "/api/invites/UNKNOWNCODE23456/accept",
            "POST",
            hasHousehold: false);

        Assert.True(nextCalled);
    }

    [Fact]
    public async Task Core_without_finance_addon_does_not_allow_finance_routes()
    {
        var core = ActiveEntitlement("core");
        var (context, nextCalled) = await InvokeAsync(
            "Production", "/api/finance/envelopes", "GET", entitlements: [core]);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        Assert.Contains("finance_subscription_required", await reader.ReadToEndAsync());
    }

    [Theory]
    [InlineData("/api/location/consent")]
    [InlineData("/api/checkins")]
    public async Task Core_without_location_addon_does_not_allow_location_routes(string path)
    {
        var (context, nextCalled) = await InvokeAsync(
            "Production", path, "GET", entitlements: [ActiveEntitlement("core")]);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        Assert.Contains("location_subscription_required", await reader.ReadToEndAsync());
    }

    [Fact]
    public async Task Core_and_finance_entitlements_allow_finance_routes()
    {
        var (_, nextCalled) = await InvokeAsync(
            "Production",
            "/api/finance/envelopes",
            "GET",
            entitlements: [ActiveEntitlement("core"), ActiveEntitlement("finance")]);

        Assert.True(nextCalled);
    }

    [Fact]
    public async Task Core_and_location_entitlements_allow_location_routes()
    {
        var (_, nextCalled) = await InvokeAsync(
            "Production",
            "/api/location/consent",
            "GET",
            entitlements: [ActiveEntitlement("core"), ActiveEntitlement("location")]);

        Assert.True(nextCalled);
    }

    [Fact]
    public async Task Location_finance_bundle_entitlements_allow_both_modules()
    {
        var entitlements = new[] { ActiveEntitlement("core"), ActiveEntitlement("location"), ActiveEntitlement("finance") };
        var (_, financeNextCalled) = await InvokeAsync(
            "Production", "/api/finance/envelopes", "GET", entitlements: entitlements);
        var (_, locationNextCalled) = await InvokeAsync(
            "Production", "/api/location/consent", "GET", entitlements: entitlements);

        Assert.True(financeNextCalled);
        Assert.True(locationNextCalled);
    }

    private static FamilyEntitlement ActiveEntitlement(string key) => new()
    {
        FamilyId = HouseholdId,
        EntitlementKey = key,
        Status = "Active",
        ValidFromUtc = DateTime.UtcNow.AddDays(-1),
        ValidUntilUtc = DateTime.UtcNow.AddDays(1)
    };

    [Theory]
    [InlineData("Inactive", -1, 1)]
    [InlineData("Active", 1, 2)]
    [InlineData("Active", -2, -1)]
    public async Task Inactive_or_out_of_window_entitlement_does_not_grant_access(
        string status,
        int validFromOffsetDays,
        int validUntilOffsetDays)
    {
        var entitlement = new FamilyEntitlement
        {
            FamilyId = HouseholdId,
            EntitlementKey = "core",
            Status = status,
            ValidFromUtc = DateTime.UtcNow.AddDays(validFromOffsetDays),
            ValidUntilUtc = DateTime.UtcNow.AddDays(validUntilOffsetDays)
        };

        var (context, nextCalled) = await InvokeAsync(
            "Production", "/api/tasks", "GET", entitlements: [entitlement]);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Entitlement_for_another_household_does_not_grant_access()
    {
        var entitlement = new FamilyEntitlement
        {
            FamilyId = Guid.NewGuid(),
            EntitlementKey = "core",
            Status = "Active",
            ValidFromUtc = DateTime.UtcNow.AddDays(-1),
            ValidUntilUtc = DateTime.UtcNow.AddDays(1)
        };

        var (context, nextCalled) = await InvokeAsync(
            "Production", "/api/tasks", "GET", entitlements: [entitlement]);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Unauthenticated_requests_cannot_use_paid_household_routes()
    {
        var (context, nextCalled) = await InvokeAsync(
            "Production", "/api/tasks", "GET", isAuthenticated: false);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
    }

    [Fact]
    public async Task Authenticated_user_without_household_membership_cannot_use_paid_routes()
    {
        var (context, nextCalled) = await InvokeAsync(
            "Production", "/api/tasks", "GET", hasHousehold: false);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Non_household_health_routes_are_not_subject_to_billing()
    {
        var (_, nextCalled) = await InvokeAsync("Production", "/health", "GET");

        Assert.True(nextCalled);
    }

    [Fact]
    public async Task Explicit_production_subscription_bypass_opens_paid_routes()
    {
        var (_, nextCalled) = await InvokeAsync("Production", "/api/tasks", "GET",
            settings: new() { ["Billing:SubscriptionBypass:Enabled"] = "true" });

        Assert.True(nextCalled);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("false")]
    public async Task Production_stays_fail_closed_unless_bypass_is_explicitly_true(string? value)
    {
        var (context, nextCalled) = await InvokeAsync("Production", "/api/tasks", "GET",
            settings: new() { ["Billing:SubscriptionBypass:Enabled"] = value });

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Development_keeps_local_api_workflows_available()
    {
        var (_, nextCalled) = await InvokeAsync("Development", "/api/tasks", "GET");

        Assert.True(nextCalled);
    }

    private static async Task<(DefaultHttpContext Context, bool NextCalled)> InvokeAsync(
        string environmentName,
        string path,
        string method,
        IReadOnlyCollection<FamilyEntitlement>? entitlements = null,
        Guid? familyId = null,
        bool isAuthenticated = true,
        bool hasHousehold = true,
        FamilyInvite? invite = null,
        Dictionary<string, string?>? settings = null)
    {
        var options = new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        await using var db = new TestFamilyOsDbContext(options);
        if (entitlements is not null)
            db.FamilyEntitlements.AddRange(entitlements);
        if (invite is not null)
            db.FamilyInvites.Add(invite);
        if (entitlements is not null || invite is not null)
            await db.SaveChangesAsync();

        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.Method = method;
        context.Response.Body = new MemoryStream();
        if (isAuthenticated)
            context.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("sub", "familyos-test-user")], "test"));

        var currentUser = new TestCurrentUserService(hasHousehold ? familyId ?? HouseholdId : null, isAuthenticated);
        var nextCalled = false;
        var middleware = new BillingNotConfiguredAccessMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            new TestHostEnvironment(environmentName),
            new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                .AddInMemoryCollection(settings ?? new Dictionary<string, string?>())
                .Build());

        await middleware.InvokeAsync(context, currentUser, db);
        return (context, nextCalled);
    }

    private sealed class TestCurrentUserService(Guid? familyId, bool isAuthenticated) : ICurrentUserService
    {
        public string? ExternalIdentityId => "familyos-test-user";
        public Guid? UserId => Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        public Guid? FamilyId => familyId;
        public Guid? MemberId => familyId.HasValue ? Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc") : null;
        public FamilyRole? Role => familyId.HasValue ? FamilyRole.Owner : null;
        public bool IsAuthenticated => isAuthenticated;
        public Task EnsureLoadedAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<(Guid FamilyId, Guid MemberId, FamilyRole Role)> RequireFamilyAsync(CancellationToken ct = default)
            => throw new NotImplementedException();
    }

    private sealed class TestFamilyOsDbContext(DbContextOptions<FamilyOsDbContext> options)
        : FamilyOsDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<FamilyEntitlement>(entity =>
            {
                entity.HasKey(x => x.Id);
                entity.HasIndex(x => new { x.FamilyId, x.EntitlementKey }).IsUnique();
            });
            modelBuilder.Entity<FamilyInvite>(entity =>
            {
                entity.HasKey(x => x.Id);
                entity.HasIndex(x => x.Code).IsUnique();
                entity.Property(x => x.Code).HasMaxLength(16).IsRequired();
            });
        }
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "FamilyOS.Api.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
