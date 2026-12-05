using System.Security.Cryptography;
using FamilyOS.Maui.Services.Offline;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class OfflineDataProtectorTests
{
    [Fact]
    public void Protect_HidesPlaintext_AndRoundTrips()
    {
        var protector = new OfflineDataProtector(RandomNumberGenerator.GetBytes(32));
        const string secret = "{\"displayName\":\"Private family data\"}";

        var protectedValue = protector.Protect(secret);

        Assert.DoesNotContain("Private family data", protectedValue);
        Assert.Equal(secret, protector.Unprotect(protectedValue));
    }

    [Fact]
    public void Protect_UsesDifferentNonceForEachWrite()
    {
        var protector = new OfflineDataProtector(RandomNumberGenerator.GetBytes(32));

        var first = protector.Protect("same payload");
        var second = protector.Protect("same payload");

        Assert.NotEqual(first, second);
        Assert.Equal("same payload", protector.Unprotect(first));
        Assert.Equal("same payload", protector.Unprotect(second));
    }

    [Fact]
    public void Unprotect_RejectsTamperedCiphertext()
    {
        var protector = new OfflineDataProtector(RandomNumberGenerator.GetBytes(32));
        var protectedValue = protector.Protect("sensitive");

        var bytes = Convert.FromBase64String(protectedValue);
        bytes[^1] ^= 0x01;

        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(Convert.ToBase64String(bytes)));
    }

    [Fact]
    public void Constructor_RejectsKeysThatAreNot256Bits()
    {
        Assert.Throws<ArgumentException>(() => new OfflineDataProtector(new byte[16]));
    }

    [Fact]
    public void AnotherKeyCannotDecryptProtectedData()
    {
        var writer = new OfflineDataProtector(RandomNumberGenerator.GetBytes(32));
        var reader = new OfflineDataProtector(RandomNumberGenerator.GetBytes(32));

        Assert.ThrowsAny<CryptographicException>(() => reader.Unprotect(writer.Protect("private")));
    }
}
