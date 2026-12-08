using FamilyOS.Application.Interfaces;
using FamilyOS.Infrastructure;
using FamilyOS.Infrastructure.Notifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyOS.Infrastructure.Tests.Notifications;

public sealed class FirebasePushDependencyInjectionTests
{
    [Fact]
    public void AddInfrastructure_UsesUnavailableSender_WhenFirebaseCredentialsAreMissing()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        services.AddInfrastructure(configuration);

        var registration = services.Last(descriptor =>
            descriptor.ServiceType == typeof(IPushNotificationSender));

        Assert.Equal(typeof(NullPushNotificationSender), registration.ImplementationType);
    }

    [Fact]
    public void AddInfrastructure_UsesFirebaseSender_WhenServiceAccountIsConfigured()
    {
        const string serviceAccountJson = """
            {
              "type": "service_account",
              "project_id": "familyos-65edf",
              "private_key": "not-a-real-private-key",
              "client_email": "firebase-adminsdk@example.iam.gserviceaccount.com"
            }
            """;
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Firebase:ServiceAccountJson"] = serviceAccountJson
            })
            .Build();

        services.AddInfrastructure(configuration);

        var registration = services.Last(descriptor =>
            descriptor.ServiceType == typeof(IPushNotificationSender));

        Assert.Equal(typeof(FirebasePushNotificationSender), registration.ImplementationType);
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(FirebaseAdmin.FirebaseApp));
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(FirebaseAdmin.Messaging.FirebaseMessaging));
    }
}
