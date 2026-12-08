using FamilyOS.Application.Interfaces;
using FamilyOS.Infrastructure.Billing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyOS.Infrastructure.Tests.Billing;

public sealed class GooglePlayPurchaseTokenProtectionRegistrationTests
{
    [Fact]
    public void Disabled_configuration_does_not_register_token_protector()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        services.AddGooglePlayPurchaseTokenProtection(configuration);

        Assert.DoesNotContain(services, descriptor =>
            descriptor.ServiceType == typeof(IGooglePlayPurchaseTokenProtector));
    }

    [Fact]
    public void Enabled_configuration_requires_absolute_persistent_key_ring_path()
    {
        var services = new ServiceCollection();
        var values = new Dictionary<string, string?>
        {
            ["Billing:DataProtection:Enabled"] = "true",
            ["Billing:DataProtection:KeyRingPath"] = "relative/key-ring",
            ["Billing:DataProtection:CertificatePath"] = "/secrets/billing.pfx"
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            services.AddGooglePlayPurchaseTokenProtection(configuration));

        Assert.Contains("KeyRingPath", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Enabled_configuration_requires_existing_persistent_mount()
    {
        var services = new ServiceCollection();
        var missingDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var values = new Dictionary<string, string?>
        {
            ["Billing:DataProtection:Enabled"] = "true",
            ["Billing:DataProtection:KeyRingPath"] = missingDirectory,
            ["Billing:DataProtection:CertificatePath"] = Path.Combine(Path.GetTempPath(), "billing.pfx")
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            services.AddGooglePlayPurchaseTokenProtection(configuration));

        Assert.Contains("mounted persistently", exception.Message, StringComparison.Ordinal);
    }
    [Fact]
    public void Enabled_configuration_requires_certificate_password_from_secret_store()
    {
        var services = new ServiceCollection();
        var keyRing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(keyRing);

        try
        {
            var values = new Dictionary<string, string?>
            {
                ["Billing:DataProtection:Enabled"] = "true",
                ["Billing:DataProtection:KeyRingPath"] = keyRing,
                ["Billing:DataProtection:CertificatePath"] = Path.Combine(keyRing, "billing.pfx")
            };
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

            var exception = Assert.Throws<InvalidOperationException>(() =>
                services.AddGooglePlayPurchaseTokenProtection(configuration));

            Assert.Contains("CertificatePassword", exception.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(keyRing, recursive: true);
        }
    }

    [Fact]
    public void Enabled_configuration_rejects_expired_encryption_certificate()
    {
        const string password = "test-only-pfx-password";
        var root = Path.Combine(Path.GetTempPath(), "familyos-billing-expired", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var keyRing = Path.Combine(root, "keys");
        Directory.CreateDirectory(keyRing);
        var certificatePath = Path.Combine(root, "expired.pfx");

        try
        {
            using var rsa = System.Security.Cryptography.RSA.Create(2048);
            var request = new System.Security.Cryptography.X509Certificates.CertificateRequest(
                "CN=Expired FamilyOS Billing Test",
                rsa,
                System.Security.Cryptography.HashAlgorithmName.SHA256,
                System.Security.Cryptography.RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(
                DateTimeOffset.UtcNow.AddDays(-10),
                DateTimeOffset.UtcNow.AddDays(-5));
            File.WriteAllBytes(certificatePath, certificate.Export(
                System.Security.Cryptography.X509Certificates.X509ContentType.Pfx,
                password));

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Billing:DataProtection:Enabled"] = "true",
                    ["Billing:DataProtection:KeyRingPath"] = keyRing,
                    ["Billing:DataProtection:CertificatePath"] = certificatePath,
                    ["Billing:DataProtection:CertificatePassword"] = password
                })
                .Build();

            var exception = Assert.Throws<InvalidOperationException>(() =>
                new ServiceCollection().AddGooglePlayPurchaseTokenProtection(configuration));

            Assert.Contains("currently valid", exception.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Protected_tokens_can_be_decrypted_by_a_new_provider_using_the_same_persistent_key_ring()
    {
        const string password = "test-only-pfx-password";
        var root = Path.Combine(Path.GetTempPath(), "familyos-billing-dp", Guid.NewGuid().ToString("N"));
        var keyRing = Path.Combine(root, "keys");
        var certificatePath = Path.Combine(root, "billing.pfx");
        Directory.CreateDirectory(keyRing);

        try
        {
            using var rsa = System.Security.Cryptography.RSA.Create(2048);
            var request = new System.Security.Cryptography.X509Certificates.CertificateRequest(
                "CN=FamilyOS Billing Test",
                rsa,
                System.Security.Cryptography.HashAlgorithmName.SHA256,
                System.Security.Cryptography.RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(
                DateTimeOffset.UtcNow.AddDays(-1),
                DateTimeOffset.UtcNow.AddDays(1));
            File.WriteAllBytes(certificatePath, certificate.Export(
                System.Security.Cryptography.X509Certificates.X509ContentType.Pfx,
                password));

            var firstProtector = CreateConfiguredProtector(keyRing, certificatePath, password);
            var protectedToken = firstProtector.Protect("play-purchase-token");

            var secondProtector = CreateConfiguredProtector(keyRing, certificatePath, password);

            Assert.Equal("play-purchase-token", secondProtector.Unprotect(protectedToken));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    private static IGooglePlayPurchaseTokenProtector CreateConfiguredProtector(
        string keyRingPath,
        string certificatePath,
        string password)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Billing:DataProtection:Enabled"] = "true",
                ["Billing:DataProtection:KeyRingPath"] = keyRingPath,
                ["Billing:DataProtection:CertificatePath"] = certificatePath,
                ["Billing:DataProtection:CertificatePassword"] = password
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGooglePlayPurchaseTokenProtection(configuration);
        var provider = services.BuildServiceProvider();
        return new DisposingPurchaseTokenProtector(
            provider.GetRequiredService<IGooglePlayPurchaseTokenProtector>(),
            provider);
    }

    private sealed class DisposingPurchaseTokenProtector(
        IGooglePlayPurchaseTokenProtector inner,
        ServiceProvider provider) : IGooglePlayPurchaseTokenProtector, IDisposable
    {
        public byte[] Protect(string purchaseToken) => inner.Protect(purchaseToken);
        public string Unprotect(byte[] protectedPurchaseToken) => inner.Unprotect(protectedPurchaseToken);
        public string ComputeTokenHash(string purchaseToken) => inner.ComputeTokenHash(purchaseToken);
        public void Dispose() => provider.Dispose();
    }

}
