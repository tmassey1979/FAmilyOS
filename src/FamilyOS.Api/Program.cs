using System.Text;
using System.Security.Claims;
using SecurityClaim = System.Security.Claims.Claim;
using System.IdentityModel.Tokens.Jwt;
using JsonWebToken = Microsoft.IdentityModel.JsonWebTokens.JsonWebToken;
using JwtRegisteredClaimNames = System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FamilyOS.Api.Hubs;
using FamilyOS.Api.Configuration;
using FamilyOS.Api.Billing;
using FamilyOS.Api.Middleware;
using FamilyOS.Api.Observability;
using FamilyOS.Api.Security;
using FamilyOS.Application.Calendar;
using FamilyOS.Application.Family;
using FamilyOS.Application.Interfaces;
using FamilyOS.Application.Notifications;
using FamilyOS.Application.Tasks;
using FamilyOS.Domain.Billing;
using FamilyOS.Infrastructure;
using FamilyOS.Infrastructure.Identity;
using FamilyOS.Infrastructure.Persistence;
using FamilyOS.Infrastructure.Seed;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi.Models;
using Prometheus;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((ctx, services, cfg) => cfg
        .ReadFrom.Configuration(ctx.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.With<RedactRequestPathEnricher>()
        .WriteTo.Console());

    builder.Services.AddInfrastructure(builder.Configuration);
    // Avoid HttpClientFactory request logging here: the Android Publisher API places
    // purchase tokens in its request path, and those tokens must never enter logs.
    builder.Services.AddSingleton<IGooglePlayDeveloperApiClient>(sp =>
        new GooglePlayDeveloperApiClient(
            new HttpClient(new SocketsHttpHandler()),
            sp.GetRequiredService<IConfiguration>()));
    builder.Services.AddScoped<IGooglePlayEntitlementReconciler>(sp =>
        new GooglePlayEntitlementReconciler(
            sp.GetRequiredService<IFamilyOsDbContext>(),
            sp.GetRequiredService<IGooglePlayDeveloperApiClient>(),
            sp.GetRequiredService<IConfiguration>(),
            sp.GetRequiredService<ILogger<GooglePlayEntitlementReconciler>>(),
            sp.GetService<IGooglePlayPurchaseTokenProtector>()));
    builder.Services.AddScoped<IGooglePlayNotificationProcessor>(sp =>
        new GooglePlayNotificationProcessor(
            sp.GetRequiredService<IFamilyOsDbContext>(),
            sp.GetRequiredService<IGooglePlayEntitlementReconciler>(),
            sp.GetRequiredService<IConfiguration>(),
            sp.GetRequiredService<ILogger<GooglePlayNotificationProcessor>>(),
            sp.GetService<IGooglePlayPurchaseTokenProtector>()));
    builder.Services.AddMediatR(cfg =>
        cfg.RegisterServicesFromAssembly(typeof(TaskCommandHandlers).Assembly));
    builder.Services.AddControllers()
        .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(c =>
    {
        c.SwaggerDoc("v1", new OpenApiInfo { Title = "FamilyOS API", Version = "v1" });
        c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Description = "JWT Authorization header using the Bearer scheme.",
            Name = "Authorization",
            In = ParameterLocation.Header,
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT"
        });
        c.AddSecurityDefinition("DevBypass", new OpenApiSecurityScheme
        {
            Description = "Dev bypass header X-Dev-User",
            Name = "X-Dev-User",
            In = ParameterLocation.Header,
            Type = SecuritySchemeType.ApiKey
        });
        c.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme
                {
                    Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
                },
                Array.Empty<string>()
            }
        });
    });

    var keycloakAuthority = KeycloakConfiguration.ResolveAuthority(builder.Environment, builder.Configuration);
    var keycloakClientId = KeycloakConfiguration.ResolveAudience(builder.Environment, builder.Configuration);

    var useDevBypass = DevelopmentAuthenticationPolicy.IsEnabled(builder.Environment, builder.Configuration);

    var authBuilder = builder.Services.AddAuthentication(options =>
    {
        if (useDevBypass)
        {
            options.DefaultAuthenticateScheme = "Smart";
            options.DefaultChallengeScheme = "Smart";
        }
        else
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        }
    });

    authBuilder.AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = SignalRJwtBearerEvents.HandleMessageReceived,
            OnTokenValidated = context =>
            {
                if (!KeycloakAuthorizedPartyPolicy.IsAllowed(context.Principal, keycloakClientId))
                    context.Fail("Access token was not issued to the configured FamilyOS client.");

                return Task.CompletedTask;
            }
        };
        options.Authority = keycloakAuthority;
        options.RequireHttpsMetadata = KeycloakConfiguration.RequiresHttpsMetadata(builder.Environment);
        var metadata = KeycloakConfiguration.ResolveMetadataAddress(builder.Environment, builder.Configuration);
        if (metadata is not null)
            options.MetadataAddress = metadata;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = keycloakAuthority,
            ValidateAudience = false,
            ValidateLifetime = true,
            NameClaimType = "preferred_username",
            RoleClaimType = ClaimTypes.Role
        };
    });

    // Google Play RTDN arrives from Cloud Pub/Sub push with a Google-signed OIDC token.
    authBuilder.AddJwtBearer(GooglePlayNotificationAuthentication.SchemeName,
        options => GooglePlayNotificationAuthentication.ConfigureJwtBearer(options, builder.Configuration));
    builder.Services.AddAuthorization(options => options.AddPolicy(
        GooglePlayNotificationAuthentication.PolicyName,
        policy => GooglePlayNotificationAuthentication.ConfigurePolicy(policy, builder.Configuration)));

    if (useDevBypass)
    {
        authBuilder.AddScheme<AuthenticationSchemeOptions, DevAuthenticationHandler>(DevAuthenticationHandler.SchemeName, _ => { });
        authBuilder.AddPolicyScheme("Smart", "JWT or DevBypass", options =>
        {
            options.ForwardDefaultSelector = context =>
            {
                if (context.Request.Headers.ContainsKey(DevAuthenticationHandler.HeaderName))
                    return DevAuthenticationHandler.SchemeName;
                return JwtBearerDefaults.AuthenticationScheme;
            };
        });
    }

    builder.Services.AddFamilyAuthorization();

    builder.Services.AddCors(options => options.AddDefaultPolicy(
        FamilyOsCorsPolicy.Configure(builder.Configuration, builder.Environment.EnvironmentName)));
    builder.Services.AddRateLimiter(ApiRateLimitPolicy.Configure);
    builder.Services.AddSignalR();
    builder.Services.AddScoped<IFamilyChatNotifier, SignalRFamilyChatNotifier>();

    builder.Services.AddHealthChecks()
        .AddCheck("self", () => HealthCheckResult.Healthy("API process is running"))
        .AddCheck<PostgresHealthCheck>("postgres")
        .AddCheck<KeycloakSigningKeysHealthCheck>("keycloak-signing-keys")
        .AddCheck<EmailConfigurationHealthCheck>("email-configuration")
        .AddCheck<PushConfigurationHealthCheck>("push-configuration");

    builder.Services.AddHttpClient("posthog");
    // Server-only Keycloak service-account transport for native account registration.
    builder.Services.AddHttpClient("keycloak-registration");
    builder.Services.AddSingleton<IPostHogErrorReporter, PostHogErrorReporter>();

    var app = builder.Build();

    // Validate the operator subscription bypass at startup and make it visible in logs.
    if (HouseholdCreationBillingPolicy.IsSubscriptionBypassEnabled(app.Configuration)
        && !app.Environment.IsDevelopment())
    {
        Log.Warning(
            "SUBSCRIPTION BYPASS ENABLED ({Setting}=true): households can use FamilyOS without a membership. " +
            "Disable before public launch.", HouseholdCreationBillingPolicy.SubscriptionBypassSetting);
    }

    using (var migrationScope = app.Services.CreateScope())
    {
        var migrationDb = migrationScope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var migrationLogger = migrationScope.ServiceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger("DatabaseStartup");
        var applyMigrations = app.Configuration.GetValue("Database:MigrateOnStartup", true);
        await DatabaseStartup.RunAsync(migrationDb, migrationLogger, applyMigrations);
    }

    var swaggerEnabled = SwaggerPolicy.IsEnabled(
        app.Configuration.GetValue<bool?>("Swagger:Enabled"),
        app.Environment.EnvironmentName);
    if (swaggerEnabled)
    {
        app.UseSwagger();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/swagger/v1/swagger.json", "FamilyOS API v1");
            options.RoutePrefix = "swagger";
        });
    }

    app.UseForwardedHeaders(ForwardedHeadersPolicy.Create(app.Configuration));

    // Catch application exceptions and emit structured diagnostics before request logging.
    // Keep this outermost so the request logger records the mapped HTTP status.
    app.UseMiddleware<ExceptionHandlingMiddleware>();
    app.UseSerilogRequestLogging(options =>
    {
        // Invite codes travel in the path; log route literals and placeholders only.
        options.GetMessageTemplateProperties = (httpContext, _, elapsed, statusCode) =>
        [
            new Serilog.Events.LogEventProperty("RequestMethod", new Serilog.Events.ScalarValue(httpContext.Request.Method)),
            new Serilog.Events.LogEventProperty("RequestPath", new Serilog.Events.ScalarValue(TelemetryRedactor.RedactPath(httpContext.Request.Path.Value))),
            new Serilog.Events.LogEventProperty("StatusCode", new Serilog.Events.ScalarValue(statusCode)),
            new Serilog.Events.LogEventProperty("Elapsed", new Serilog.Events.ScalarValue(elapsed)),
        ];
    });
    app.UseCors();
    app.UseAuthentication();
    app.UseRateLimiter();
    app.UseAuthorization();
    app.UseMiddleware<BillingNotConfiguredAccessMiddleware>();
    app.UseMiddleware<OfflineIdempotencyMiddleware>();
    app.UseHttpMetrics();

    app.MapControllers();
    app.MapHub<FamilyChatHub>("/hubs/chat");
    app.MapMetrics().AllowAnonymous();

    app.MapHealthChecks("/health", new HealthCheckOptions
    {
        ResponseWriter = WriteMinimalHealth
    }).AllowAnonymous();
    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        ResponseWriter = WriteDetailedHealth
    }).AllowAnonymous();

    app.MapGet("/api/me", async (ICurrentUserService current, IFamilyOsDbContext db, IGooglePlayEntitlementReconciler reconciler, IHostEnvironment environment, IConfiguration configuration, CancellationToken ct) =>
    {
        await current.EnsureLoadedAsync(ct);
        var householdAccessAvailable = HouseholdCreationBillingPolicy.CanAccessPaidHouseholdWithoutVerifiedEntitlement(environment.EnvironmentName, configuration);
        // Refresh a lapsed stored entitlement from Google Play before deciding access, so
        // renewed subscribers are not routed back to checkout. Fails closed on any doubt.
        var entitlementDecision = current.FamilyId.HasValue
            ? await reconciler.ReconcileAsync(current.FamilyId.Value, ct)
            : new EntitlementReconciliationResult(false, EntitlementDecisionReasons.NoHousehold);
        var now = DateTime.UtcNow;
        var activeEntitlements = current.FamilyId.HasValue
            ? await db.FamilyEntitlements
                .AsNoTracking()
                .Where(x => x.FamilyId == current.FamilyId.Value
                    && x.Status == "Active"
                    && (!x.ValidFromUtc.HasValue || x.ValidFromUtc <= now)
                    && (!x.ValidUntilUtc.HasValue || x.ValidUntilUtc > now))
                .ToListAsync(ct)
            : new List<FamilyEntitlement>();
        var coreEntitlement = activeEntitlements.FirstOrDefault(x => x.EntitlementKey == "core");
        var hasCoreEntitlement = coreEntitlement is not null;
        var hasLocationEntitlement = hasCoreEntitlement
            && activeEntitlements.Any(x => x.EntitlementKey == "location");
        var hasFinanceEntitlement = hasCoreEntitlement
            && activeEntitlements.Any(x => x.EntitlementKey == "finance");
        string? coreBasePlanId = null;
        if (coreEntitlement?.SourcePurchaseId is Guid sourcePurchaseId)
        {
            coreBasePlanId = await db.GooglePlayPurchaseRecords
                .AsNoTracking()
                .Where(x => x.Id == sourcePurchaseId)
                .Select(x => x.BasePlanId)
                .FirstOrDefaultAsync(ct);
        }

        // Production household scope is exposed only after the server has
        // confirmed the full core entitlement. Development remains permissive.
        var hasHouseholdAccess = householdAccessAvailable || hasCoreEntitlement;

        return Results.Ok(new
        {
            current.ExternalIdentityId,
            current.UserId,
            // Expose only whether a household exists so onboarding can resume
            // subscription setup after process death. Do not expose identifiers or
            // membership scope until verified paid access is available.
            HasHousehold = current.FamilyId.HasValue,
            // Development access is a local bypass, never a server-owned entitlement.
            HasCoreEntitlement = hasCoreEntitlement,
            HasLocationEntitlement = hasLocationEntitlement,
            HasFinanceEntitlement = hasFinanceEntitlement,
            CoreBasePlanId = coreBasePlanId,
            // Non-sensitive reason code for client diagnostics; never contains billing identifiers.
            CoreEntitlementReason = hasCoreEntitlement
                ? EntitlementDecisionReasons.ActiveEntitlement
                : entitlementDecision.Reason,
            FamilyId = hasHouseholdAccess ? current.FamilyId : null,
            MemberId = hasHouseholdAccess ? current.MemberId : null,
            Role = hasHouseholdAccess ? current.Role?.ToString() : null
        });
    }).RequireAuthorization();

    app.MapGet("/api/me/quiet-hours", async (IMediator mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetQuietHoursQuery(), ct)))
        .RequireAuthorization(FamilyAuthPolicies.FamilyMember);

    app.MapPut("/api/me/quiet-hours", async (UpdateQuietHoursBody body, IMediator mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new UpdateQuietHoursCommand(body.Enabled, body.StartMinutes, body.EndMinutes), ct)))
        .RequireAuthorization(FamilyAuthPolicies.FamilyMember);

    app.MapPost("/api/me/devices", async (RegisterDeviceBody body, IMediator mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new RegisterDeviceCommand(body.Token, body.Platform, body.DeviceName), ct)))
        .RequireAuthorization(FamilyAuthPolicies.FamilyMember);

    app.MapGet("/api/me/devices", async (IMediator mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetMyDevicesQuery(), ct)))
        .RequireAuthorization(FamilyAuthPolicies.FamilyMember);

    app.MapDelete("/api/me/devices", async (string token, IMediator mediator, CancellationToken ct) =>
    {
        await mediator.Send(new UnregisterDeviceCommand(token), ct);
        return Results.NoContent();
    }).RequireAuthorization(FamilyAuthPolicies.FamilyMember);

    app.MapGet("/api/me/google-calendar", async (IMediator mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetGoogleCalendarStatusQuery(), ct)))
        .RequireAuthorization(FamilyAuthPolicies.FamilyMember);

    app.MapGet("/api/me/google-calendar/auth-url", async (IMediator mediator, CancellationToken ct) =>
        Results.Ok(new { url = await mediator.Send(new GetGoogleCalendarAuthUrlQuery(), ct) }))
        .RequireAuthorization(FamilyAuthPolicies.FamilyMember);

    app.MapDelete("/api/me/google-calendar", async (IMediator mediator, CancellationToken ct) =>
    {
        await mediator.Send(new DisconnectGoogleCalendarCommand(), ct);
        return Results.NoContent();
    }).RequireAuthorization(FamilyAuthPolicies.FamilyMember);

    app.MapPost("/api/me/google-calendar/sync", async (IMediator mediator, CancellationToken ct) =>
        Results.Ok(new { changed = await mediator.Send(new TriggerGoogleCalendarSyncCommand(), ct) }))
        .RequireAuthorization(FamilyAuthPolicies.FamilyMember);

    app.MapGet("/api/integrations/google/callback", async (
        string? code,
        string? state,
        string? error,
        IMediator mediator,
        IConfiguration configuration,
        CancellationToken ct) =>
    {
        if (!string.IsNullOrWhiteSpace(error))
            return Results.BadRequest(new { error });
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state))
            return Results.BadRequest(new { error = "missing code or state" });

        Guid memberId;
        Guid familyId;
            var secret = configuration["Google:ClientSecret"] ?? string.Empty;
            if (!GoogleCalendarOAuthState.TryUnprotect(state, secret, out var payload))
                return Results.BadRequest(new { error = "invalid OAuth state" });
            var parts = payload.Split('|');
        if (parts.Length != 4
            || !Guid.TryParseExact(parts[0], "N", out memberId)
            || !Guid.TryParseExact(parts[1], "N", out familyId)
            || !long.TryParse(parts[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var issuedAt)
            || !Guid.TryParseExact(parts[3], "N", out _))
                return Results.BadRequest(new { error = "invalid OAuth state" });

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (issuedAt > now + 60 || now - issuedAt > 600)
            return Results.BadRequest(new { error = "OAuth state expired" });

        var status = await mediator.Send(new CompleteGoogleCalendarOAuthCommand(code, memberId, familyId), ct);
        return Results.Ok(new { ok = true, status });
    }).AllowAnonymous();

    // Apply compatibility schema checks before any optional seed data writes.
    using (var schemaScope = app.Services.CreateScope())
    {
        var db = schemaScope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        var schemaLog = schemaScope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("SchemaEnsure");
        await EnsureFamilyInvitesSchema.RunAsync(db, schemaLog);
        await EnsureMealSchema.RunAsync(db, schemaLog);
        await EnsureRecipeSchema.RunAsync(db, schemaLog);
        await EnsureRecipeCatalogSchema.RunAsync(db, schemaLog);
        await EnsureRecipePreferenceSchema.RunAsync(db, schemaLog);
        await EnsureMealNominationSchema.RunAsync(db, schemaLog);
        await EnsureLocationSchema.RunAsync(db, schemaLog);
        await EnsureAvatarSchema.RunAsync(db, schemaLog);
        await EnsureQuietHoursSchema.RunAsync(db, schemaLog);
        await EnsureTaskSchema.RunAsync(db, schemaLog);
        await EnsureCalendarSchema.RunAsync(db, schemaLog);
        await EnsureChatSchema.RunAsync(db, schemaLog);
        await EnsureDeviceRegistrationSchema.RunAsync(db, schemaLog);
        await EnsureFinanceSchema.RunAsync(db, schemaLog);
        await EnsureOfflineIdempotencySchema.RunAsync(db, schemaLog);
    }

    var seedEnabled = DevelopmentSeedPolicy.IsEnabled(app.Environment, app.Configuration);
    if (seedEnabled)
        await SeedData.InitializeAsync(app.Services);

    var avatarsRoot = Path.Combine(app.Environment.ContentRootPath, "avatars");
    Directory.CreateDirectory(avatarsRoot);
    app.MapGet("/avatars/{fileName}", async (string fileName, ICurrentUserService current, IFamilyOsDbContext db, CancellationToken ct) =>
    {
        // Household-private: a photo is served only to members of the same household.
        // Unknown, foreign and malformed names all return 404 so membership is not revealed.
        if (!AvatarAccessPolicy.TryParse(fileName, out var memberId, out var contentType))
            return Results.NotFound();
        var (familyId, _, _) = await current.RequireFamilyAsync(ct);
        var sameHousehold = await db.FamilyMembers.AnyAsync(m => m.Id == memberId && m.FamilyId == familyId, ct);
        if (!sameHousehold)
            return Results.NotFound();
        var path = Path.Combine(avatarsRoot, fileName);
        if (!System.IO.File.Exists(path))
            return Results.NotFound();
        return Results.File(path, contentType);
    }).RequireAuthorization(FamilyAuthPolicies.FamilyMember);

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
    Console.Error.WriteLine(ex);
    throw;
}
finally
{
    Log.CloseAndFlush();
}

static Task WriteMinimalHealth(HttpContext ctx, HealthReport report)
{
    ctx.Response.ContentType = "text/plain";
    return ctx.Response.WriteAsync(report.Status == HealthStatus.Healthy ? "Healthy" : report.Status.ToString());
}

static async Task WriteDetailedHealth(HttpContext ctx, HealthReport report)
{
    ctx.Response.ContentType = "application/json";
    var payload = new
    {
        status = report.Status.ToString(),
        totalDurationMs = report.TotalDuration.TotalMilliseconds,
        entries = report.Entries.ToDictionary(
            e => e.Key,
            e => new
            {
                status = e.Value.Status.ToString(),
                description = e.Value.Description,
                durationMs = e.Value.Duration.TotalMilliseconds
            })
    };
    await ctx.Response.WriteAsJsonAsync(payload);
}

public partial class Program { }
