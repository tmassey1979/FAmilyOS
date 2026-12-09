using System.Security.Claims;
using System.Text.Encodings.Web;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Family;
using FamilyOS.Domain.Notifications;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Testcontainers.PostgreSql;

namespace FamilyOS.Api.Tests.Integration;

public sealed class FamilyOsApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly Dictionary<string, string?> _previousEnvironment = new();

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("familyos_integration")
        .WithUsername("familyos_test")
        .WithPassword("familyos_test_password")
        .Build();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Testing");
        SetEnvironmentVariable("DOTNET_ENVIRONMENT", "Testing");
        SetEnvironmentVariable("ConnectionStrings__DefaultConnection", _postgres.GetConnectionString());
        SetEnvironmentVariable("Keycloak__Authority", "https://identity.test/realms/familyos");
        SetEnvironmentVariable("Auth__UseDevBypass", "false");
        SetEnvironmentVariable("Database__MigrateOnStartup", "true");
        SetEnvironmentVariable("Swagger__Enabled", "false");
        SetEnvironmentVariable("Seed__Enabled", "false");
        SetEnvironmentVariable("RabbitMQ__Enabled", "false");
    }

    private void SetEnvironmentVariable(string name, string value)
    {
        _previousEnvironment[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }

    public HttpClient CreateAuthenticatedClient(string externalIdentityId)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.IdentityHeader, externalIdentityId);
        return client;
    }

    public async Task<Guid> CreateFamilyMemberAsync(
        string ownerExternalIdentityId,
        string memberExternalIdentityId,
        string memberEmail,
        string displayName,
        FamilyRole role = FamilyRole.Teen,
        DateOnly? dateOfBirth = null)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();

        var owner = await db.Users.SingleAsync(
            user => user.ExternalIdentityId == ownerExternalIdentityId);
        var familyId = owner.FamilyId
            ?? throw new InvalidOperationException("The owner must create a family before adding a test member.");

        var memberUser = User.Create(memberExternalIdentityId, memberEmail, displayName, "Test");
        var member = FamilyMember.Create(familyId, memberUser.Id, role, displayName);
        member.SetDateOfBirth(dateOfBirth);
        memberUser.AssignToFamily(familyId, member.Id);

        db.Users.Add(memberUser);
        db.FamilyMembers.Add(member);
        await db.SaveChangesAsync();

        return member.Id;
    }

    public async Task<Guid> CreateNotificationAsync(
        string ownerExternalIdentityId,
        Guid recipientMemberId,
        string title)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();

        var owner = await db.Users.SingleAsync(
            user => user.ExternalIdentityId == ownerExternalIdentityId);
        var familyId = owner.FamilyId
            ?? throw new InvalidOperationException("The owner must create a family before adding a notification.");
        var recipientExists = await db.FamilyMembers.AnyAsync(member =>
            member.Id == recipientMemberId && member.FamilyId == familyId && member.IsActive);
        if (!recipientExists)
            throw new InvalidOperationException("The notification recipient must be an active member of the owner's family.");

        var notification = Notification.Create(
            familyId,
            recipientMemberId,
            NotificationType.Info,
            title,
            "Private integration-test notification.");
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();
        return notification.Id;
    }

    public async Task<int> GetActiveDeviceCountAsync(Guid memberId)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyOsDbContext>();
        return await db.DeviceRegistrations.CountAsync(
            device => device.MemberId == memberId && device.IsActive);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = TestAuthenticationHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthenticationHandler.SchemeName;
            }).AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(
                TestAuthenticationHandler.SchemeName,
                _ => { });
        });
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
        foreach (var (name, value) in _previousEnvironment)
            Environment.SetEnvironmentVariable(name, value);
    }
}

public sealed class TestAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "FamilyOS.IntegrationTest";
    public const string IdentityHeader = "X-Test-User";

    public TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder) { }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var externalIdentityId = Request.Headers[IdentityHeader].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(externalIdentityId))
            return Task.FromResult(AuthenticateResult.NoResult());

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, externalIdentityId),
            new Claim("sub", externalIdentityId),
            new Claim(ClaimTypes.Email, $"{externalIdentityId}@integration.test"),
            new Claim(ClaimTypes.GivenName, externalIdentityId)
        };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
        var ticket = new AuthenticationTicket(principal, Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
