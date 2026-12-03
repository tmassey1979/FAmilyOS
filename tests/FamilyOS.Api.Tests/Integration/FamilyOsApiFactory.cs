using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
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

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.Sources.Clear();
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = _postgres.GetConnectionString(),
                ["Keycloak:Authority"] = "https://identity.test/realms/familyos",
                ["Auth:UseDevBypass"] = "false",
                ["Database:MigrateOnStartup"] = "true",
                ["Swagger:Enabled"] = "false",
                ["Seed:Enabled"] = "false",
                ["RabbitMQ:Enabled"] = "false"
            });
        });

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
