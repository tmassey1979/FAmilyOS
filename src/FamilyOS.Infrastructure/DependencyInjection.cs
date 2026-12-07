using FamilyOS.Application.Interfaces;
using FamilyOS.Infrastructure.Chat;
using FamilyOS.Infrastructure.Notifications;
using FamilyOS.Infrastructure.Google;
using FamilyOS.Infrastructure.Identity;
using FamilyOS.Infrastructure.Messaging;
using FamilyOS.Infrastructure.Location;
using FamilyOS.Infrastructure.Persistence;
using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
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

        var firebaseOptions = FirebasePushOptions.FromConfiguration(configuration);
        if (firebaseOptions is null)
        {
            // Keep local/test hosts bootable without production credentials.
            services.AddScoped<IPushNotificationSender, NullPushNotificationSender>();
        }
        else
        {
            var firebaseApp = FirebaseApp.Create(
                new AppOptions
                {
                    Credential = GoogleCredential.FromJson(firebaseOptions.ServiceAccountJson),
                    ProjectId = firebaseOptions.ProjectId
                },
                "familyos");
            services.AddSingleton(firebaseApp);
            services.AddSingleton(FirebaseMessaging.GetMessaging(firebaseApp));
            services.AddScoped<IPushNotificationSender, FirebasePushNotificationSender>();
        }

        services.AddHttpClient<IGoogleCalendarClient, GoogleCalendarClient>();
        services.AddHostedService<GoogleCalendarSyncWorker>();
        services.AddHostedService<LocationHistoryRetentionWorker>();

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
