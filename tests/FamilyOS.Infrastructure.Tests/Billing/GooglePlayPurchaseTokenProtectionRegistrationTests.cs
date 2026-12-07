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
}
