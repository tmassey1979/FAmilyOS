using FamilyOS.Infrastructure;
using FamilyOS.Infrastructure.Notifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyOS.Infrastructure.Tests.Notifications;

public sealed class NotificationPushInterceptorLifetimeTests
{
    [Fact]
    public void Notification_push_interceptor_is_scoped_per_request()
    {
        var services = new ServiceCollection();
        services.AddLogging();

        services.AddInfrastructure(new ConfigurationBuilder().Build());

        var registration = Assert.Single(
            services.Where(descriptor => descriptor.ServiceType == typeof(NotificationPushInterceptor)));

        Assert.Equal(ServiceLifetime.Scoped, registration.Lifetime);
    }
}
