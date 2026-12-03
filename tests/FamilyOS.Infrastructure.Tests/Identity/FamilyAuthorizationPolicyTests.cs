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
}
