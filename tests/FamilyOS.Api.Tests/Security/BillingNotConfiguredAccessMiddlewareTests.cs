using FamilyOS.Api.Middleware;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.FileProviders;

namespace FamilyOS.Api.Tests.Security;

public sealed class BillingNotConfiguredAccessMiddlewareTests
{
    [Theory]
    [InlineData("Staging", "/api/tasks", "GET")]
    [InlineData("Testing", "/hubs/chat", "GET")]
    [InlineData("Production", "/avatars/profile.png", "GET")]
    [InlineData("Production", "/api/me", "POST")]
    public async Task Non_development_paid_access_routes_fail_closed(
        string environmentName,
        string path,
        string method)
    {
        var (context, nextCalled) = await InvokeAsync(environmentName, path, method);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        var body = await reader.ReadToEndAsync();
        Assert.Contains("billing_not_configured", body);
    }

    [Theory]
    [InlineData("GET", "/api/family")]
    [InlineData("PUT", "/api/family")]
    [InlineData("DELETE", "/api/family")]
    [InlineData("POST", "/api/family/members")]
    [InlineData("POST", "/api/family/reset")]
    [InlineData("POST", "/api/me")]
    [InlineData("GET", "/api/me/devices")]
    [InlineData("GET", "/api/me/quiet-hours")]
    [InlineData("POST", "/api/family/")]
    [InlineData("GET", "/api/billing/google-play/verify")]
    [InlineData("POST", "/api/billing/google-play/verify/")]
    public async Task Only_exact_household_shell_creation_route_bypasses_the_release_gate(
        string method,
        string path)
    {
        var (context, nextCalled) = await InvokeAsync("Production", path, method);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
    }

    [Fact]
    public async Task Exact_purchase_verification_route_is_available_through_the_release_gate()
    {
        var (context, nextCalled) = await InvokeAsync("Production", "/api/billing/google-play/verify", "POST");

        Assert.True(nextCalled);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task Household_creation_remains_available_before_subscription_in_production()
    {
        var (context, nextCalled) = await InvokeAsync("Production", "/api/family", "POST");

        Assert.True(nextCalled);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task Authenticated_identity_bootstrap_remains_available_in_production()
    {
        var (context, nextCalled) = await InvokeAsync("Production", "/api/me", "GET");

        Assert.True(nextCalled);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task Development_keeps_local_api_workflows_available()
    {
        var (context, nextCalled) = await InvokeAsync("Development", "/api/family", "POST");

        Assert.True(nextCalled);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    private static async Task<(DefaultHttpContext Context, bool NextCalled)> InvokeAsync(
        string environmentName,
        string path,
        string method)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.Method = method;
        context.Response.Body = new MemoryStream();
        var nextCalled = false;
        var middleware = new BillingNotConfiguredAccessMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            new TestHostEnvironment(environmentName));

        await middleware.InvokeAsync(context);
        return (context, nextCalled);
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public TestHostEnvironment(string environmentName)
        {
            EnvironmentName = environmentName;
        }

        public string EnvironmentName { get; set; }
        public string ApplicationName { get; set; } = "FamilyOS.Api.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
