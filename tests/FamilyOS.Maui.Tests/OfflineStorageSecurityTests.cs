using System.Security.Cryptography;
using FamilyOS.Maui.Services.Offline;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class OfflineStorageSecurityTests
{
    [Fact]
    public void Offline_data_is_authenticated_encrypted_and_round_trips()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var protector = new OfflineDataProtector(key);
        const string sensitiveJson = "{\"displayName\":\"Private household data\"}";

        var protectedValue = protector.Protect(sensitiveJson);

        Assert.NotEqual(sensitiveJson, protectedValue);
        Assert.DoesNotContain("Private household data", protectedValue);
        Assert.Equal(sensitiveJson, protector.Unprotect(protectedValue));
    }

    [Fact]
    public void Offline_data_cannot_be_decrypted_with_another_key()
    {
        var protector = new OfflineDataProtector(RandomNumberGenerator.GetBytes(32));
        var otherProtector = new OfflineDataProtector(RandomNumberGenerator.GetBytes(32));
        var protectedValue = protector.Protect("private");

        Assert.ThrowsAny<CryptographicException>(() => otherProtector.Unprotect(protectedValue));
    }

    [Fact]
    public void Offline_data_tampering_is_detected()
    {
        var protector = new OfflineDataProtector(RandomNumberGenerator.GetBytes(32));
        var protectedBytes = Convert.FromBase64String(protector.Protect("private"));
        protectedBytes[^1] ^= 0x01;

        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(Convert.ToBase64String(protectedBytes)));
    }

    [Fact]
    public void Offline_data_protector_requires_a_256_bit_key()
    {
        Assert.Throws<ArgumentException>(() => new OfflineDataProtector(new byte[16]));
    }

    [Fact]
    public void Offline_scope_requires_both_verified_user_and_household_ids()
    {
        Assert.Throws<ArgumentException>(() => OfflineScopePolicy.CreateKey(null, Guid.NewGuid()));
        Assert.Throws<ArgumentException>(() => OfflineScopePolicy.CreateKey(Guid.Empty, Guid.NewGuid()));
        Assert.Throws<ArgumentException>(() => OfflineScopePolicy.CreateKey(Guid.NewGuid(), null));
        Assert.Throws<ArgumentException>(() => OfflineScopePolicy.CreateKey(Guid.NewGuid(), Guid.Empty));
    }

    [Fact]
    public void Offline_scope_is_stable_and_unique_per_user_household_pair()
    {
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();
        var familyA = Guid.NewGuid();
        var familyB = Guid.NewGuid();

        var scope = OfflineScopePolicy.CreateKey(userA, familyA);

        Assert.Equal(scope, OfflineScopePolicy.CreateKey(userA, familyA));
        Assert.NotEqual(scope, OfflineScopePolicy.CreateKey(userB, familyA));
        Assert.NotEqual(scope, OfflineScopePolicy.CreateKey(userA, familyB));
        Assert.True(OfflineScopePolicy.IsValidKey(scope));
        Assert.False(OfflineScopePolicy.IsValidKey("not-a-scope"));
    }

    [Theory]
    [InlineData("PUT", "api/family")]
    [InlineData("PUT", "api/me/profile")]
    [InlineData("PUT", "api/me/quiet-hours")]
    [InlineData("PUT", "api/tasks/11111111-1111-1111-1111-111111111111")]
    [InlineData("DELETE", "api/tasks/11111111-1111-1111-1111-111111111111")]
    [InlineData("PUT", "api/tasks/11111111-1111-1111-1111-111111111111/planned-times")]
    [InlineData("PUT", "api/requests/11111111-1111-1111-1111-111111111111")]
    [InlineData("PUT", "api/family/members/11111111-1111-1111-1111-111111111111/role")]
    public void Offline_mutation_policy_allows_only_explicit_replacement_operations(string method, string path)
    {
        Assert.True(OfflineMutationPolicy.CanQueue(method, path));
    }

    [Theory]
    [InlineData("POST", "api/tasks")]
    [InlineData("POST", "api/requests")]
    [InlineData("POST", "api/invites")]
    [InlineData("PUT", "api/finance/envelopes/11111111-1111-1111-1111-111111111111")]
    [InlineData("POST", "api/location/current")]
    [InlineData("PUT", "api/location/consent")]
    [InlineData("POST", "api/chat/messages")]
    [InlineData("POST", "api/me/devices")]
    [InlineData("DELETE", "api/family/members/11111111-1111-1111-1111-111111111111")]
    [InlineData("PUT", "api/tasks/not-a-guid")]
    [InlineData("PUT", "api/tasks/11111111-1111-1111-1111-111111111111%2F..%2Ffinance")]
    [InlineData("PUT", "api\\tasks\\11111111-1111-1111-1111-111111111111")]
    [InlineData("PUT", "//api/tasks/11111111-1111-1111-1111-111111111111")]
    public void Offline_mutation_policy_rejects_unsafe_or_non_idempotent_operations(string method, string path)
    {
        Assert.False(OfflineMutationPolicy.CanQueue(method, path));
    }
}
