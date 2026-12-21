using FamilyOS.Application.Interfaces;
using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using FamilyOS.Infrastructure.Billing;
using FamilyOS.Infrastructure.Chat;
using FamilyOS.Infrastructure.Notifications;
using FamilyOS.Infrastructure.Google;
using FamilyOS.Infrastructure.Identity;
using FamilyOS.Infrastructure.Messaging;
using FamilyOS.Infrastructure.Location;
using FamilyOS.Infrastructure.Kroger;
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
        services.AddScoped<NotificationPushInterceptor>();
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
        services.AddGooglePlayPurchaseTokenProtection(configuration);
        services.Configure<KrogerOptions>(configuration.GetSection(KrogerOptions.SectionName));
        services.AddHttpClient<IKrogerApiClient, KrogerApiClient>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddHttpContextAccessor();
        services.AddFamilyAuthorization();

        // Default no-op; API host replaces with SignalRFamilyChatNotifier after AddSignalR.
        services.AddSingleton<IFamilyChatNotifier, NullFamilyChatNotifier>();

        // Native MAUI clients register FCM tokens. The old Expo transport only
        // understands ExpoPushToken values and silently drops native FCM tokens.
        // Select Firebase when a valid server-side service account is configured;
        // otherwise fail visibly through the no-op sender and the test endpoint.
        var firebasePushOptions = FirebasePushOptions.FromConfiguration(configuration);
        if (firebasePushOptions is null)
        {
            services.AddScoped<IPushNotificationSender, NullPushNotificationSender>();
        }
        else
        {
            services.AddSingleton(_ => FirebaseApp.Create(new AppOptions
            {
                Credential = GoogleCredential.FromJson(firebasePushOptions.ServiceAccountJson),
                ProjectId = firebasePushOptions.ProjectId
            }, "familyos-api"));
            services.AddSingleton(sp =>
                FirebaseMessaging.GetMessaging(sp.GetRequiredService<FirebaseApp>()));
            services.AddScoped<IPushNotificationSender, FirebasePushNotificationSender>();
        }

        // Transactional email: Provider = Resend | Ses | Null
        services.Configure<Email.EmailOptions>(configuration.GetSection(Email.EmailOptions.SectionName));
        var emailProvider = configuration["Email:Provider"] ?? "Resend";
        if (string.Equals(emailProvider, "Ses", StringComparison.OrdinalIgnoreCase)
            || string.Equals(emailProvider, "SES", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IEmailSender, Email.SesEmailSender>();
        }
        else if (string.Equals(emailProvider, "Null", StringComparison.OrdinalIgnoreCase)
                 || string.Equals(emailProvider, "None", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IEmailSender, Email.NullEmailSender>();
        }
        else
        {
            // Default: Resend (free tier for launch)
            services.AddHttpClient<IEmailSender, Email.ResendEmailSender>((sp, client) =>
            {
                var opts = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<Email.EmailOptions>>().Value;
                var baseUrl = string.IsNullOrWhiteSpace(opts.Resend.BaseUrl)
                    ? "https://api.resend.com"
                    : opts.Resend.BaseUrl.TrimEnd('/');
                client.BaseAddress = new Uri(baseUrl + "/");
                client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
            });
        }

        services.AddHttpClient<IGoogleCalendarClient, GoogleCalendarClient>();
        services.AddHostedService<GoogleCalendarSyncWorker>();
        services.AddHostedService<LocationHistoryRetentionWorker>();
        services.AddHostedService<Persistence.OfflineIdempotencyRetentionWorker>();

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
