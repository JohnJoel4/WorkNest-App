using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WorkNest.Application.Abstractions;
using WorkNest.Application.Billing;
using WorkNest.Infrastructure.Billing;
using WorkNest.Infrastructure.Email;
using WorkNest.Infrastructure.Identity;
using WorkNest.Infrastructure.Persistence;
using WorkNest.Infrastructure.Tenancy;

namespace WorkNest.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers persistence and identity. The connection string comes only from configuration
    /// (<c>ConnectionStrings:Default</c>), so local PostgreSQL and Supabase PostgreSQL
    /// differ by environment settings alone.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Default is not configured. See .env.example.");
        }

        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());

        services.AddDbContext<AppDbContext>(options => options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history"))
            .UseSnakeCaseNamingConvention());
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.AddIdentityCore<AppUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = true;
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
                options.Tokens.EmailConfirmationTokenProvider = TokenOptions.DefaultEmailProvider;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();
        services.Configure<PasswordHasherOptions>(o => o.IterationCount = 210_000); // OWASP guidance for PBKDF2-HMAC-SHA512; older hashes upgrade at next sign-in
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(2));

        services.AddScoped<IUserDirectory, UserDirectory>();
        // Development mailbox; replaced by a real provider through configuration later (ADR 0007).
        services.AddScoped<IEmailSender, DevMailboxEmailSender>();

        services.Configure<BillingOptions>(configuration.GetSection(BillingOptions.Section));
        services.AddHttpClient<StripeGateway>(c => c.BaseAddress = new Uri("https://api.stripe.com/v1/"));
        // With no test key configured billing is simply off; a live key is never accepted.
        services.AddScoped<IBillingGateway>(sp => StripeGateway.IsTestKey(configuration[$"{BillingOptions.Section}:SecretKey"])
            ? sp.GetRequiredService<StripeGateway>()
            : new UnconfiguredBillingGateway());
        return services;
    }
}
