using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FamilyOS.Api.Tests.Configuration;

public sealed class PushConfigurationHealthCheckTests
{
    private const string ServiceAccount = """
        {
          "type": "service_account",
          "project_id": "familyos-test",
          "private_key": "not-a-real-private-key",
          "client_email": "firebase-adminsdk@example.iam.gserviceaccount.com"
        }
        """;

    [Fact]
    public async Task Missing_firebase_credentials_are_degraded_not_healthy()
    {
        var result = await Check(new Dictionary<string, string?>());

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("not configured", result.Description);
    }

    [Fact]
    public async Task Malformed_firebase_credentials_are_unhealthy_without_echoing_them()
    {
        var result = await Check(new Dictionary<string, string?>
        {
            ["Firebase:ServiceAccountJson"] = """{"type":"service_account","project_id":"p","private_key":"leaked-key"}"""
        });

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.DoesNotContain("leaked-key", result.Description);
        Assert.Null(result.Exception);
    }

    [Fact]
    public async Task Valid_service_account_is_healthy_and_reports_only_the_project()
    {
        var result = await Check(new Dictionary<string, string?> { ["Firebase:ServiceAccountJson"] = ServiceAccount });

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Equal("familyos-test", result.Data["projectId"]);
        Assert.DoesNotContain(result.Data.Values, v => v.ToString()!.Contains("private-key"));
    }

    private static Task<HealthCheckResult> Check(Dictionary<string, string?> settings)
        => new global::PushConfigurationHealthCheck(new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
            .CheckHealthAsync(new HealthCheckContext());
}
