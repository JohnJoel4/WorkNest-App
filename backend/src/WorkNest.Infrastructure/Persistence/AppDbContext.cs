using Microsoft.EntityFrameworkCore;

namespace WorkNest.Infrastructure.Persistence;

/// <summary>
/// Application database context. Entity configurations are added per milestone
/// and applied from this assembly; migrations live in this project.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
