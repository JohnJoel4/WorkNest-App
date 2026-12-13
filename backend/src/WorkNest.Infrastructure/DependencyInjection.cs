using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WorkNest.Infrastructure.Persistence;

namespace WorkNest.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers persistence. The connection string comes only from configuration
    /// (<c>ConnectionStrings:Default</c>), so local PostgreSQL and Supabase PostgreSQL
    /// differ by environment settings alone.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:Default is not configured. See .env.example.");
        }

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsHistoryTable("__ef_migrations_history");
                npgsql.EnableRetryOnFailure(maxRetryCount: 3);
            }));

        return services;
    }
}
