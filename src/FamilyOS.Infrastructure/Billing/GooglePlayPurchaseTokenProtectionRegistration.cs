using System.Security.Cryptography.X509Certificates;
using FamilyOS.Application.Interfaces;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyOS.Infrastructure.Billing;

/// <summary>
/// Enables durable, encrypted purchase-token protection only when the host explicitly
/// supplies a mounted persistent key-ring directory and a key-encryption certificate.
/// </summary>
public static class GooglePlayPurchaseTokenProtectionRegistration
{
    private const string Section = "Billing:DataProtection";

    public static IServiceCollection AddGooglePlayPurchaseTokenProtection(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        if (!configuration.GetValue<bool>($"{Section}:Enabled"))
            return services;

        var keyRingPath = configuration[$"{Section}:KeyRingPath"];
        var certificatePath = configuration[$"{Section}:CertificatePath"];
        var certificatePassword = configuration[$"{Section}:CertificatePassword"];

        if (string.IsNullOrWhiteSpace(keyRingPath) || !Path.IsPathFullyQualified(keyRingPath))
            throw new InvalidOperationException($"{Section}:KeyRingPath must be an absolute mounted directory.");
        if (!Directory.Exists(keyRingPath))
            throw new InvalidOperationException($"{Section}:KeyRingPath must exist and be mounted persistently.");
        if (string.IsNullOrWhiteSpace(certificatePath) || !Path.IsPathFullyQualified(certificatePath))
            throw new InvalidOperationException($"{Section}:CertificatePath must be an absolute mounted file path.");
        if (!File.Exists(certificatePath))
            throw new InvalidOperationException($"{Section}:CertificatePath does not exist.");

        var certificate = new X509Certificate2(
            certificatePath,
            certificatePassword,
            X509KeyStorageFlags.EphemeralKeySet);

        if (!certificate.HasPrivateKey)
        {
            certificate.Dispose();
            throw new InvalidOperationException($"{Section}:CertificatePath must contain a certificate with a private key.");
        }

        services.AddSingleton(certificate);
        services.AddDataProtection()
            .SetApplicationName("FamilyOS")
            .PersistKeysToFileSystem(new DirectoryInfo(keyRingPath))
            .ProtectKeysWithCertificate(certificate);
        services.AddSingleton<IGooglePlayPurchaseTokenProtector, DataProtectionGooglePlayPurchaseTokenProtector>();

        return services;
    }
}
