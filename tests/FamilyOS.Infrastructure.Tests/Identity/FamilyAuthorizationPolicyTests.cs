using System.Security.Claims;
using FamilyOS.Application.Common;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FamilyOS.Infrastructure.Tests.Identity;

public sealed class FamilyAuthorizationPolicyTests
{
    [Fact]
    public void Fallback_policy_requires_authentication_for_unannotated_endpoints()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddFamilyAuthorization();

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value;

        Assert.NotNull(options.FallbackPolicy);
        Assert.Contains(
            options.FallbackPolicy!.Requirements,
            requirement => requirement is DenyAnonymousAuthorizationRequirement);
    }

    [Fact]
    public void Explicit_family_policies_remain_available()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddFamilyAuthorization();

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value;

        Assert.NotNull(options.GetPolicy(FamilyAuthPolicies.FamilyMember));
        Assert.NotNull(options.GetPolicy(FamilyAuthPolicies.AdultOrOwner));
        Assert.NotNull(options.GetPolicy(FamilyAuthPolicies.OwnerOnly));
    }
    [Theory]
    [InlineData(FamilyRole.Owner, FamilyRole.Owner, true)]
    [InlineData(FamilyRole.Adult, FamilyRole.Adult, true)]
    [InlineData(FamilyRole.Teen, FamilyRole.Adult, false)]
    [InlineData(FamilyRole.Child, FamilyRole.Adult, false)]
    [InlineData(FamilyRole.Owner, FamilyRole.Adult, true)]
    public async Task Minimum_role_policy_uses_explicit_role_hierarchy(
        FamilyRole actualRole,
        FamilyRole minimumRole,
        bool expected)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<ICurrentUserService>(_ => new FakeCurrentUserService(actualRole));
        using var provider = services.BuildServiceProvider();
        var handler = new MinRoleHandler(provider.GetRequiredService<IServiceScopeFactory>());
        var requirement = new MinRoleRequirement(minimumRole);
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, "role-test") }, "test"));
        var context = new AuthorizationHandlerContext(new[] { requirement }, principal, null);

        await handler.HandleAsync(context);

        Assert.Equal(expected, context.HasSucceeded);
    }

    [Fact]
    public async Task Minimum_role_policy_rejects_anonymous_principals()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<ICurrentUserService>(_ => new FakeCurrentUserService(FamilyRole.Owner));
        using var provider = services.BuildServiceProvider();
        var handler = new MinRoleHandler(provider.GetRequiredService<IServiceScopeFactory>());
        var requirement = new MinRoleRequirement(FamilyRole.Child);
        var context = new AuthorizationHandlerContext(
            new[] { requirement }, new ClaimsPrincipal(new ClaimsIdentity()), null);

        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    private sealed class FakeCurrentUserService(FamilyRole role) : ICurrentUserService
    {
        public string? ExternalIdentityId => "role-test";
        public Guid? UserId => Guid.NewGuid();
        public Guid? FamilyId => Guid.NewGuid();
        public Guid? MemberId => Guid.NewGuid();
        public FamilyRole? Role => role;
        public bool IsAuthenticated => true;
        public Task EnsureLoadedAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<(Guid FamilyId, Guid MemberId, FamilyRole Role)> RequireFamilyAsync(CancellationToken ct = default)
            => Task.FromResult((FamilyId!.Value, MemberId!.Value, role));
    }

}
