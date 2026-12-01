using FiscalGuard.Application;
using FiscalGuard.Infrastructure.Jobs;
using FiscalGuard.Infrastructure.Notifications;
using FiscalGuard.Infrastructure.Providers;
using FiscalGuard.Infrastructure.Seed;
using FiscalGuard.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quartz;

namespace FiscalGuard.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddFiscalGuardInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<FiscalGuardDbContext>(options =>
            options.UseNpgsql(string.IsNullOrWhiteSpace(configuration["PGHOST"])
                ? configuration.GetConnectionString("DefaultConnection")
                : new Npgsql.NpgsqlConnectionStringBuilder
                {
                    Host = configuration["PGHOST"],
                    Port = int.Parse(configuration["PGPORT"] ?? "5432"),
                    Database = configuration["PGDATABASE"],
                    Username = configuration["PGUSER"],
                    Password = configuration["PGPASSWORD"]
                }.ConnectionString));

        services.AddScoped<PasswordHasher>();
        services.AddScoped<TokenFactory>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ICompanyService, CompanyService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IAuditReportService, AuditReportService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IFiscalMonitoringProcessor, FiscalMonitoringProcessor>();
        services.AddScoped<IFiscalMonitoringService, FiscalMonitoringService>();
        services.AddScoped<IIssueService, IssueService>();
        services.AddScoped<IAlertService, AlertService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IPlanService, PlanService>();
        services.AddScoped<IPlanLimitService, PlanLimitService>();
        services.AddScoped<IOrganizationService, OrganizationService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<ISubscriptionService, SubscriptionService>();
        services.AddScoped<HttpClient>(_ => new HttpClient { Timeout = TimeSpan.FromSeconds(20) });
        services.AddScoped<IBillingService>(provider => new AsaasBillingService(
            provider.GetRequiredService<FiscalGuardDbContext>(),
            provider.GetRequiredService<ICurrentUserContext>(),
            provider.GetRequiredService<HttpClient>(),
            provider.GetRequiredService<IConfiguration>(),
            provider.GetRequiredService<ILogger<AsaasBillingService>>()));
        services.AddScoped<IRegulatoryTaxonomyService, RegulatoryTaxonomyService>();
        services.AddScoped<IRegulatorySourceHealthService, RegulatorySourceHealthService>();
        services.AddScoped<IRegulatoryRadarService, RegulatoryRadarService>();
        var fiscalProvider = configuration["FiscalData:Provider"] ?? "BrasilApi";
        if (string.Equals(fiscalProvider, "Mock", StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<IFiscalDataProvider, MockFiscalDataProvider>();
        }
        else
        {
            services.AddScoped<IFiscalDataProvider>(provider =>
            {
                var client = new HttpClient
                {
                    BaseAddress = new Uri(configuration["FiscalData:BrasilApiBaseUrl"] ?? "https://brasilapi.com.br/api/"),
                    Timeout = TimeSpan.FromSeconds(12)
                };
                client.DefaultRequestHeaders.UserAgent.ParseAdd("FiscalGuardTech-MVP/1.0");
                return new BrasilApiFiscalDataProvider(
                    client,
                    provider.GetRequiredService<ILogger<BrasilApiFiscalDataProvider>>());
            });
        }
        if (string.IsNullOrWhiteSpace(configuration["Smtp:Host"]))
        {
            services.AddScoped<IEmailService, DevelopmentEmailService>();
        }
        else
        {
            services.AddScoped<IEmailService, SmtpEmailService>();
        }
        services.AddScoped<DevelopmentSeeder>();
        services.AddScoped<NotificationDeliveryJob>();

        var intervalMinutes = int.TryParse(configuration["Monitoring:SchedulerPollMinutes"], out var configuredInterval)
            ? configuredInterval
            : 5;
        if (intervalMinutes is < 1 or > 60)
        {
            throw new InvalidOperationException("Monitoring:SchedulerPollMinutes deve estar entre 1 e 60.");
        }

        services.AddQuartz(q =>
        {
            var jobKey = new JobKey(nameof(FiscalMonitoringJob));
            q.AddJob<FiscalMonitoringJob>(opts => opts.WithIdentity(jobKey));
                q.AddTrigger(opts => opts
                .ForJob(jobKey)
                .WithIdentity($"{nameof(FiscalMonitoringJob)}-trigger")
                .WithSimpleSchedule(x => x.WithIntervalInMinutes(intervalMinutes).RepeatForever()));

            if (!string.Equals(configuration["Demo:Enabled"], "true", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(configuration["Smtp:Host"]))
            {
                var notificationJobKey = new JobKey(nameof(NotificationDeliveryJob));
                q.AddJob<NotificationDeliveryJob>(opts => opts.WithIdentity(notificationJobKey));
                q.AddTrigger(opts => opts
                    .ForJob(notificationJobKey)
                    .WithIdentity($"{nameof(NotificationDeliveryJob)}-trigger")
                    .WithSimpleSchedule(x => x.WithIntervalInMinutes(1).RepeatForever()));
            }
        });
        services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);

        return services;
    }
}
