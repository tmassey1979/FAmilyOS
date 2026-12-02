using FamilyOS.Application.Interfaces;
using FamilyOS.Infrastructure.Chat;
using FamilyOS.Infrastructure.Notifications;
using FamilyOS.Infrastructure.Google;
using FamilyOS.Infrastructure.Identity;
using FamilyOS.Infrastructure.Messaging;
using FamilyOS.Infrastructure.Persistence;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyOS.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<NotificationPushInterceptor>();
        services.AddSingleton<DomainEventDispatchInterceptor>();

        services.AddDbContext<FamilyOsDbContext>((sp, options) =>
        {
            options.UseNpgsql(
                configuration.GetConnectionString("DefaultConnection")
                ?? "Host=localhost;Port=5432;Database=familyos;Username=familyos;Password=familyos_dev_password",
                npgsql => npgsql.MigrationsAssembly(typeof(FamilyOsDbContext).Assembly.FullName));
            options.AddInterceptors(
                sp.GetRequiredService<NotificationPushInterceptor>(),
                sp.GetRequiredService<DomainEventDispatchInterceptor>());
        });

        services.AddScoped<IFamilyOsDbContext>(sp => sp.GetRequiredService<FamilyOsDbContext>());
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddHttpContextAccessor();
        services.AddFamilyAuthorization();

        // Default no-op; API host replaces with SignalRFamilyChatNotifier after AddSignalR.
        services.AddSingleton<IFamilyChatNotifier, NullFamilyChatNotifier>();

        // Native push delivery is intentionally a no-op until the MAUI FCM/APNs provider is configured.
        services.AddScoped<IPushNotificationSender, NullPushNotificationSender>();

        services.AddHttpClient<IGoogleCalendarClient, GoogleCalendarClient>();
        services.AddHostedService<GoogleCalendarSyncWorker>();

        // Domain events (#51): opt-in RabbitMQ — default in-memory so CI/local boot without broker
        var rabbitEnabled = string.Equals(
            configuration["RabbitMQ:Enabled"], "true", StringComparison.OrdinalIgnoreCase);

        services.AddMassTransit(x =>
        {
            x.AddConsumer<TaskCompletedConsumer>();

            if (rabbitEnabled)
            {
                x.UsingRabbitMq((context, cfg) =>
                {
                    var rabbitHost = configuration["RabbitMQ:Host"] ?? "localhost";
                    var rabbitUser = configuration["RabbitMQ:Username"] ?? "familyos";
                    var rabbitPass = configuration["RabbitMQ:Password"] ?? "familyos_dev_password";

                    cfg.Host(rabbitHost, "/", h =>
                    {
                        h.Username(rabbitUser);
                        h.Password(rabbitPass);
                    });

                    cfg.ConfigureEndpoints(context);
                });
            }
            else
            {
                x.UsingInMemory((context, cfg) =>
                {
                    cfg.ConfigureEndpoints(context);
                });
            }
        });

        services.AddScoped<IDomainEventBus, MassTransitDomainEventBus>();

        return services;
    }
}
