using FindBack.Application.Auth;
using FindBack.Application.Common;
using FindBack.Domain;
using FindBack.Infrastructure.Auth;
using FindBack.Infrastructure.Data;
using FindBack.Infrastructure.Email;
using FindBack.Infrastructure.Jobs;
using FindBack.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FindBack.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var connectionString = config.GetConnectionString("FindBack");
        // "SqlServer" (default, the only production provider) or "Sqlite" (local demos / end-to-end tests on machines
        // without SQL Server; Development only — enforced in Program.cs).
        var dbProvider = config["Database:Provider"] ?? "SqlServer";
        services.AddDbContext<FindBackDbContext>(o =>
        {
            if (string.IsNullOrWhiteSpace(connectionString)) return;
            if (dbProvider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase)) o.UseSqlite(connectionString);
            else o.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure(3));
        });
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<FindBackDbContext>());

        services.AddIdentityCore<ApplicationUser>(o =>
            {
                // NIST SP 800-63B style: length over composition rules; Identity hashes with PBKDF2 (salted, adaptive).
                o.Password.RequiredLength = 10;
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Password.RequiredUniqueChars = 4;
                o.User.RequireUniqueEmail = true;
                o.Lockout.AllowedForNewUsers = true;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<FindBackDbContext>()
            .AddDefaultTokenProviders();
        services.Configure<PasswordHasherOptions>(o => o.IterationCount = 210_000);

        services.Configure<EmailOptions>(config.GetSection(EmailOptions.Section));
        services.Configure<StorageOptions>(config.GetSection(StorageOptions.Section));
        services.Configure<JobOptions>(config.GetSection(JobOptions.Section));

        services.AddSingleton<IAccessTokenFactory, JwtAccessTokenFactory>();
        var provider = config[$"{EmailOptions.Section}:Provider"] ?? "File";
        if (provider.Equals("Smtp", StringComparison.OrdinalIgnoreCase)) services.AddScoped<IEmailSender, SmtpEmailSender>();
        else services.AddScoped<IEmailSender, FileOutboxEmailSender>();

        services.AddSingleton<IImageStorage, LocalFileImageStorage>();
        services.AddSingleton<IPushNotificationSender, DisabledPushNotificationSender>();

        services.AddSingleton<JobSignal>();
        services.AddSingleton<IJobSignal>(sp => sp.GetRequiredService<JobSignal>());
        services.AddSingleton<JobProcessor>();
        services.AddHostedService<JobWorker>();
        services.AddHostedService<RetentionWorker>();

        services.AddScoped<DataSeeder>();
        return services;
    }
}
