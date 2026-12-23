using FindBack.Application.Admin;
using FindBack.Application.Auth;
using FindBack.Application.Claims;
using FindBack.Application.Common;
using FindBack.Application.Matches;
using FindBack.Application.Reports;
using FindBack.Application.Security;
using FindBack.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FindBack.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<UserWriteLock>();
        services.AddSingleton<SecretHasher>();
        services.AddSingleton<IdentifierProtector>();
        services.AddSingleton<EmailTemplates>();

        services.AddScoped<OneTimeCodeService>();
        services.AddScoped<AuditService>();
        services.AddScoped<NotificationService>();
        services.AddScoped<JobQueue>();
        services.AddScoped<EmailOutbox>();
        services.AddScoped<EmailJobComposer>();
        services.AddScoped<ReportLifecycleService>();
        services.AddScoped<AccountDeletionService>();
        services.AddScoped<AuthService>();
        services.AddScoped<ReportService>();
        services.AddScoped<SearchService>();
        services.AddScoped<MatchingSettingsProvider>();
        services.AddScoped<MatchingService>();
        services.AddScoped<ClaimService>();
        services.AddScoped<FlagService>();
        services.AddScoped<CatalogService>();
        services.AddScoped<AdminService>();
        services.AddScoped<RetentionService>();
        return services;
    }
}
