using System.Security.Cryptography;
using System.Text;
using FamilyOS.Api.Controllers;

namespace FamilyOS.Api.Tests.Billing;

public sealed class GooglePlayBillingControllerTests
{
    [Fact]
    public void Obfuscated_account_id_is_stable_lowercase_sha256_of_guid_n_format()
    {
        var userId = Guid.Parse("01234567-89ab-cdef-0123-456789abcdef");
        var expected = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes("0123456789abcdef0123456789abcdef")))
            .ToLowerInvariant();

        var actual = GooglePlayBillingController.ComputeObfuscatedAccountId(userId);

        Assert.Equal(expected, actual);
        Assert.Equal(64, actual.Length);
        Assert.Equal(actual, actual.ToLowerInvariant());
    }

    [Fact]
    public void Obfuscated_account_id_rejects_empty_user_id()
    {
        Assert.Throws<ArgumentException>(
            () => GooglePlayBillingController.ComputeObfuscatedAccountId(Guid.Empty));
    }
}
