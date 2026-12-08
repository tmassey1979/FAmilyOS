using System.Security.Cryptography;
using System.Text;
using FamilyOS.Infrastructure.Billing;
using Microsoft.AspNetCore.DataProtection;

namespace FamilyOS.Infrastructure.Tests.Billing;

public sealed class DataProtectionGooglePlayPurchaseTokenProtectorTests : IDisposable
{
    private readonly string _keyDirectory = Path.Combine(
        Path.GetTempPath(),
        "familyos-dp-tests",
        Guid.NewGuid().ToString("N"));

    [Fact]
    public void Protect_and_unprotect_round_trip_purchase_token()
    {
        var protector = CreateProtector();
        const string token = "play-token-test-value";

        var encrypted = protector.Protect(token);

        Assert.NotEmpty(encrypted);
        Assert.DoesNotContain(token, Encoding.UTF8.GetString(encrypted), StringComparison.Ordinal);
        Assert.Equal(token, protector.Unprotect(encrypted));
    }

    [Fact]
    public void Protected_token_cannot_be_modified_without_detection()
    {
        var protector = CreateProtector();
        var encrypted = protector.Protect("play-token-test-value");
        encrypted[0] ^= 0x01;

        Assert.Throws<CryptographicException>(() => protector.Unprotect(encrypted));
    }

    [Fact]
    public void Token_hash_is_stable_and_does_not_contain_the_token()
    {
        var protector = CreateProtector();
        const string token = "play-token-test-value";

        var hash = protector.ComputeTokenHash(token);
        var expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

        Assert.Equal(expected, hash);
        Assert.Equal(hash, protector.ComputeTokenHash(token));
        Assert.DoesNotContain(token, hash, StringComparison.Ordinal);
        Assert.Equal(64, hash.Length);
    }

    [Fact]
    public void Empty_token_values_are_rejected()
    {
        var protector = CreateProtector();

        Assert.Throws<ArgumentException>(() => protector.Protect(" "));
        Assert.Throws<ArgumentException>(() => protector.ComputeTokenHash(""));
        Assert.Throws<ArgumentException>(() => protector.Unprotect([]));
    }

    private DataProtectionGooglePlayPurchaseTokenProtector CreateProtector()
    {
        Directory.CreateDirectory(_keyDirectory);
        var provider = DataProtectionProvider.Create(new DirectoryInfo(_keyDirectory));
        return new DataProtectionGooglePlayPurchaseTokenProtector(provider);
    }

    public void Dispose()
    {
        if (Directory.Exists(_keyDirectory))
            Directory.Delete(_keyDirectory, recursive: true);
    }
}
