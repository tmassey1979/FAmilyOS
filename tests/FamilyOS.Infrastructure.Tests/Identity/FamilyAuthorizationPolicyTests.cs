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
    [InlineData(FamilyRole.Owner, FamilyRole.Teen, true)]
    [InlineData(FamilyRole.Owner, FamilyRole.Child, true)]
    [InlineData(FamilyRole.Adult, FamilyRole.Owner, false)]
    [InlineData(FamilyRole.Adult, FamilyRole.Teen, true)]
    [InlineData(FamilyRole.Adult, FamilyRole.Child, true)]
    [InlineData(FamilyRole.Teen, FamilyRole.Owner, false)]
    [InlineData(FamilyRole.Teen, FamilyRole.Teen, true)]
    [InlineData(FamilyRole.Teen, FamilyRole.Child, true)]
    [InlineData(FamilyRole.Child, FamilyRole.Owner, false)]
    [InlineData(FamilyRole.Child, FamilyRole.Teen, false)]
    [InlineData(FamilyRole.Child, FamilyRole.Child, true)]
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

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task Minimum_role_policy_rejects_users_without_active_family_membership(
        bool hasFamily,
        bool hasMember)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<ICurrentUserService>(
            _ => new FakeCurrentUserService(FamilyRole.Owner, hasFamily, hasMember));
        using var provider = services.BuildServiceProvider();
        var handler = new MinRoleHandler(provider.GetRequiredService<IServiceScopeFactory>());
        var requirement = new MinRoleRequirement(FamilyRole.Child);
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, "role-test") }, "test"));
        var context = new AuthorizationHandlerContext(new[] { requirement }, principal, null);

        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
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

    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    [InlineData(false, true, true, false)]
    public async Task Family_member_policy_requires_authentication_and_both_family_identifiers(
        bool authenticated,
        bool hasFamily,
        bool hasMember,
        bool expected)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<ICurrentUserService>(
            _ => new FakeCurrentUserService(FamilyRole.Owner, hasFamily, hasMember));
        using var provider = services.BuildServiceProvider();
        var handler = new FamilyMemberHandler(provider.GetRequiredService<IServiceScopeFactory>());
        var requirement = new FamilyMemberRequirement();
        var identity = authenticated
            ? new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "role-test") }, "test")
            : new ClaimsIdentity();
        var context = new AuthorizationHandlerContext(
            new[] { requirement }, new ClaimsPrincipal(identity), null);

        await handler.HandleAsync(context);

        Assert.Equal(expected, context.HasSucceeded);
    }

    private sealed class FakeCurrentUserService(
        FamilyRole role,
        bool hasFamily = true,
        bool hasMember = true) : ICurrentUserService
    {
        private readonly Guid _userId = Guid.NewGuid();
        private readonly Guid _familyId = Guid.NewGuid();
        private readonly Guid _memberId = Guid.NewGuid();

        public string? ExternalIdentityId => "role-test";
        public Guid? UserId => _userId;
        public Guid? FamilyId => hasFamily ? _familyId : null;
        public Guid? MemberId => hasMember ? _memberId : null;
        public FamilyRole? Role => hasFamily && hasMember ? role : null;
        public bool IsAuthenticated => true;
        public Task EnsureLoadedAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<(Guid FamilyId, Guid MemberId, FamilyRole Role)> RequireFamilyAsync(CancellationToken ct = default)
            => Task.FromResult((FamilyId!.Value, MemberId!.Value, role));
    }

}
