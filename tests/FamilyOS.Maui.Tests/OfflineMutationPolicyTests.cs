using FamilyOS.Maui.Services.Offline;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class OfflineMutationPolicyTests
{
    private static readonly string Id = Guid.NewGuid().ToString("D");

    [Theory]
    [InlineData("PUT", "api/tasks/00000000-0000-0000-0000-000000000001")]
    [InlineData("PUT", "api/tasks/00000000-0000-0000-0000-000000000001/planned-times")]
    [InlineData("DELETE", "api/tasks/00000000-0000-0000-0000-000000000001")]
    [InlineData("PUT", "api/requests/00000000-0000-0000-0000-000000000001")]
    [InlineData("PUT", "api/family")]
    [InlineData("PUT", "api/family/members/00000000-0000-0000-0000-000000000001/role")]
    [InlineData("PUT", "api/me/profile")]
    [InlineData("PUT", "api/me/quiet-hours")]
    public void CanQueue_AllowsOnlyExplicitlyApprovedIdempotentMutations(string method, string path)
        => Assert.True(OfflineMutationPolicy.CanQueue(method, path));

    [Theory]
    [InlineData("POST", "api/tasks")]
    [InlineData("POST", "api/tasks/00000000-0000-0000-0000-000000000001/complete")]
    [InlineData("POST", "api/invites")]
    [InlineData("POST", "api/finance/transactions")]
    [InlineData("PUT", "api/me/google-calendar")]
    [InlineData("DELETE", "api/me/google-calendar")]
    [InlineData("PUT", "https://evil.example/api/family")]
    [InlineData("PUT", "//evil.example/api/family")]
    [InlineData("PUT", "api/tasks/%2f..%2fadmin")]
    [InlineData("PATCH", "api/tasks/00000000-0000-0000-0000-000000000001")]
    public void CanQueue_RejectsUnsafeOrUnrecognizedMutations(string method, string path)
        => Assert.False(OfflineMutationPolicy.CanQueue(method, path));
}
